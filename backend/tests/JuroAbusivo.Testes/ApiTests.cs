using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using JuroAbusivo.Core.Sinteticos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JuroAbusivo.Testes;

/// <summary>
/// Sobe a API em memória (sem porta) com configuração estável: sem chamar o Banco Central,
/// cache numa pasta temporária e extração pelo gabarito (sem LLM).
/// </summary>
public sealed class FabricaApi : WebApplicationFactory<Program>
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "juro-abusivo-testes-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting entra antes do código de Program.cs ler a configuração.
        builder.UseSetting("Mercado:UsarApisBcb", "false");
        builder.UseSetting("Mercado:PastaCache", _cache);
        builder.UseSetting("Extracao:Modo", "gabarito");
        builder.UseSetting("PastaSinteticos", Dados.PastaSinteticos());
        builder.UseSetting("Mercado:ArquivoSemente", Path.Combine(Dados.PastaSinteticos(), "referencias_mercado.json"));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { if (Directory.Exists(_cache)) Directory.Delete(_cache, recursive: true); } catch (IOException) { }
    }
}

/// <summary>
/// Testes de integração: cada endpoint via HTTP, como o front chama.
/// Pegam o que os testes de unidade não pegam: rota, nome no JSON, configuração, caminho de arquivo e validação.
/// </summary>
public class ApiTests(FabricaApi fabrica) : IClassFixture<FabricaApi>
{
    private readonly HttpClient _http = fabrica.CreateClient();
    private static readonly string Sinteticos = Dados.PastaSinteticos();

    private async Task<(HttpStatusCode Status, JsonNode? Corpo)> Get(string rota)
    {
        var r = await _http.GetAsync(rota);
        return (r.StatusCode, await Ler(r));
    }

    private async Task<(HttpStatusCode Status, JsonNode? Corpo)> Post(string rota, string json)
    {
        var r = await _http.PostAsync(rota, new StringContent(json, Encoding.UTF8, "application/json"));
        return (r.StatusCode, await Ler(r));
    }

    private static async Task<JsonNode?> Ler(HttpResponseMessage r)
    {
        var texto = await r.Content.ReadAsStringAsync();
        return texto.Length == 0 ? null : JsonNode.Parse(texto);
    }

    private async Task<JsonNode> ContratoCtr002()
    {
        var (status, contrato) = await Get("/api/exemplos/CTR-002");
        Assert.Equal(HttpStatusCode.OK, status);
        return contrato!;
    }

    // ---------- geral ----------

    [Fact]
    public async Task Saude_responde_com_a_configuracao_do_teste()
    {
        var (status, r) = await Get("/api/saude");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(r!["ok"]!.GetValue<bool>());
        Assert.Equal("gabarito", r["modo_extracao"]!.GetValue<string>());
        Assert.False(r["usar_apis_bcb"]!.GetValue<bool>());
    }

    // ---------- contratos ----------

    [Fact]
    public async Task Exemplos_lista_os_30_contratos()
    {
        var (status, r) = await Get("/api/exemplos");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(30, r!.AsArray().Count);
        Assert.Equal("CTR-001", r[0]!.GetValue<string>());
    }

    [Fact]
    public async Task Exemplo_existente_vem_em_snake_case()
    {
        var c = await ContratoCtr002();
        Assert.Equal("aquisicao_veiculos", c["modalidade"]!.GetValue<string>());
        Assert.NotNull(c["valor_parcela"]);
    }

    [Fact]
    public async Task Exemplo_inexistente_e_404() =>
        Assert.Equal(HttpStatusCode.NotFound, (await Get("/api/exemplos/CTR-999")).Status);

    [Fact]
    public async Task Analisar_ctr002_da_os_sinais_do_gabarito()
    {
        var caso = Gabarito.Carregar(File.ReadAllText(Path.Combine(Sinteticos, "gabarito", "CTR-002.json")));
        var pedido = new JsonObject { ["contrato"] = await ContratoCtr002(), ["data_referencia"] = caso.DataReferencia.ToString("yyyy-MM-dd") };

        var (status, r) = await Post("/api/analisar", pedido.ToJsonString());

        Assert.Equal(HttpStatusCode.OK, status);
        var sinais = r!["sinais"]!.AsArray().Select(s => s!["codigo"]!.GetValue<string>()).Order();
        Assert.Equal(caso.SinaisEsperados.Order(), sinais);
        Assert.True(Math.Abs(caso.CetRealAa - r["calculo"]!["cet_real_aa"]!.GetValue<double>()) < 0.2);
    }

    [Fact]
    public async Task Portabilidade_responde_para_o_ctr002()
    {
        var pedido = new JsonObject { ["contrato"] = await ContratoCtr002(), ["data_referencia"] = "2026-11-10" };
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/saidas/portabilidade", pedido.ToJsonString())).Status);
    }

    [Fact]
    public async Task Desenrola_depois_do_prazo_nao_e_elegivel()
    {
        const string pedido = """
            { "divida": { "modalidade": "cartao_rotativo", "data_contratacao": "2025-06-01", "dias_em_atraso": 120 },
              "renda_mensal": 3000, "hoje": "2026-11-18" }
            """;
        var (status, r) = await Post("/api/saidas/desenrola", pedido);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(r!["elegivel"]!.GetValue<bool>());
        Assert.Contains(r["motivos"]!.AsArray(), m => m!.GetValue<string>().Contains("prazo de adesão"));
    }

    [Theory]
    [InlineData("2026-08-31", true)]
    [InlineData("2026-09-01", false)]
    public async Task Situacao_do_desenrola_segue_o_prazo_de_adesao(string hoje, bool aberto)
    {
        var (status, r) = await Get($"/api/saidas/desenrola?hoje={hoje}");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(aberto, r!["aberto"]!.GetValue<bool>());
        Assert.Equal("2026-08-31", r["prazo_adesao"]!.GetValue<string>());
        Assert.NotNull(r["verificado_em"]);
    }

    // ---------- mercado (semente local; o BC fica desligado no teste) ----------

    [Fact]
    public async Task Media_de_mercado_vem_da_semente()
    {
        var (status, r) = await Get("/api/mercado/media?modalidade=aquisicao_veiculos&ano=2026&mes=8");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("aquisicao_veiculos", r!["modalidade"]!.GetValue<string>());
        Assert.InRange(r["taxa_am"]!.GetValue<double>(), 1.0, 3.0);
    }

    [Fact]
    public async Task Ranking_offline_devolve_as_taxas_da_olinda_para_o_mes_da_CTR002()
    {
        var (status, corpo) = await Get("/api/mercado/ranking?modalidade=aquisicao_veiculos&ano=2026&mes=8");

        Assert.Equal(HttpStatusCode.OK, status);
        var ranking = corpo!.AsArray();
        Assert.Equal(38, ranking.Count);
        Assert.Equal("02992446", ranking[0]!["cnpj8"]!.GetValue<string>());
        Assert.Equal(0.22, ranking[0]!["taxa_am"]!.GetValue<double>());
        Assert.All(ranking, linha => Assert.Equal("2026-08-03 a 2026-08-07", linha!["periodo"]!.GetValue<string>()));
        Assert.Equal(Enumerable.Range(1, ranking.Count), ranking.Select(linha => linha!["posicao"]!.GetValue<int>()));
    }

    [Theory]
    [InlineData(8, "2026-08-03 a 2026-08-07", 38)]
    [InlineData(11, "2026-10-01 a 2026-10-07", 40)]
    public async Task Mapa_offline_cruza_taxas_e_reclamacoes_por_cnpj8(int mes, string periodo, int total)
    {
        var (status, corpo) = await Get($"/api/mapa?modalidade=aquisicao_veiculos&ano=2026&mes={mes}");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(periodo, corpo!["periodo"]!.GetValue<string>());
        Assert.Equal("3º trimestre de 2026", corpo["periodo_reclamacoes"]!.GetValue<string>());
        var linhas = corpo["linhas"]!.AsArray();
        Assert.Equal(total, linhas.Count);
        var bb = Assert.Single(linhas, linha => linha!["instituicao"]!.GetValue<string>() == "BCO DO BRASIL S.A.");
        Assert.Equal(29.94, bb!["indice_reclamacoes"]!.GetValue<double>());
        Assert.Equal("BB", bb["conglomerado_reclamacoes"]!.GetValue<string>());
        var cnh = Assert.Single(linhas, linha => linha!["instituicao"]!.GetValue<string>() == "BANCO CNH INDUSTRIAL CAPITAL S.A");
        Assert.Null(cnh!["indice_reclamacoes"]);
    }

    [Fact]
    public async Task Mapa_sem_taxas_no_periodo_devolve_lista_vazia() =>
        Assert.Empty((await Get("/api/mapa?modalidade=aquisicao_veiculos&ano=2025&mes=10")).Corpo!["linhas"]!.AsArray());

    [Theory]
    [InlineData("/api/mapa?modalidade=aquisicao_veiculos&ano=2026&mes=13")]
    [InlineData("/api/mapa?modalidade=aquisicao_veiculos&ano=0&mes=8")]
    [InlineData("/api/mapa?modalidade=xyz&ano=2026&mes=8")]
    [InlineData("/api/mercado/media?modalidade=xyz&ano=2026&mes=8")]
    [InlineData("/api/mercado/ranking?modalidade=xyz&ano=2026&mes=10")]
    public async Task Modalidade_desconhecida_e_400(string rota) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(rota)).Status);

    // ---------- extração (modo gabarito) ----------

    [Fact]
    public async Task Extrair_pdf_do_ctr002_devolve_o_contrato()
    {
        using var form = new MultipartFormDataContent();
        var pdf = new ByteArrayContent(File.ReadAllBytes(Path.Combine(Sinteticos, "pdf", "CTR-002.pdf")));
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "arquivo", "CTR-002.pdf");

        var r = await _http.PostAsync("/api/extrair", form);

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var corpo = await Ler(r);
        Assert.Equal("aquisicao_veiculos", corpo!["contrato"]!["modalidade"]!.GetValue<string>());
    }

    [Fact]
    public async Task Extrair_arquivo_vazio_e_400()
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent([]), "arquivo", "vazio.pdf");
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsync("/api/extrair", form)).StatusCode);
    }

    // ---------- superendividamento (E4) ----------

    [Fact]
    public async Task Plano_de_superendividamento_responde_no_formato_do_front()
    {
        const string pedido = """
            { "renda_mensal": 3800, "despesas_essenciais": 2350, "dividas": [
                { "credor": "Banco Fictício Alfa", "modalidade": "cartao_rotativo", "saldo": 6800, "parcela_atual": 1020 },
                { "credor": "Financeira V", "modalidade": "aquisicao_veiculos", "saldo": 30000, "parcela_atual": 400 } ] }
            """;
        var (status, r) = await Post("/api/superendividamento/plano", pedido);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(1050, r!["disponivel_mensal"]!.GetValue<double>()); // 3800 − 2350 − 400 do veículo
        Assert.Equal(7, r["prazo_meses"]!.GetValue<int>());             // ceil(6800 / 1050)
        Assert.True(r["viavel"]!.GetValue<bool>());
        Assert.Equal(600, r["minimo_existencial"]!.GetValue<double>());
        var propostas = r["propostas"]!.AsArray();
        Assert.Equal("cartao_rotativo", propostas[0]!["modalidade"]!.GetValue<string>());
        Assert.Equal(971.42, propostas[0]!["parcela_proposta"]!.GetValue<double>()); // 6800 / 7, para baixo
        Assert.True(propostas[1]!["fora_do_plano"]!.GetValue<bool>());
        Assert.NotEmpty(r["observacoes"]!.AsArray());
    }

    [Fact]
    public async Task Plano_com_dados_invalidos_e_400_com_os_erros()
    {
        var (status, r) = await Post("/api/superendividamento/plano",
            """{ "renda_mensal": 3000, "despesas_essenciais": 1000, "dividas": [], "prazo_max_meses": 72 }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        var erros = r!["erros"]!.AsArray().Select(e => e!.GetValue<string>()).ToList();
        Assert.Contains(erros, e => e.Contains("pelo menos uma dívida"));
        Assert.Contains(erros, e => e.Contains("entre 1 e 60"));
    }

    // ---------- cartão (E3) ----------

    [Fact]
    public async Task Cartao_exemplos_devolve_os_tres_conjuntos()
    {
        var (status, r) = await Get("/api/cartao/exemplos");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["rotativo-longo", "tres-em-seis", "parcelou"], r!.AsArray().Select(c => c!["id"]!.GetValue<string>()));
        Assert.NotNull(r[0]!["faturas"]![0]!["saldo_rotativo"]);
    }

    public static IEnumerable<object[]> ConjuntosCartao() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "faturas", "gabarito"), "FAT-*.json")
            .Order(StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

    [Theory]
    [MemberData(nameof(ConjuntosCartao))]
    public async Task Cartao_analisar_bate_com_o_gabarito(string arquivo)
    {
        var g = JsonNode.Parse(File.ReadAllText(Path.Combine(Sinteticos, "faturas", "gabarito", arquivo)))!;
        var conjunto = g["conjunto"]!;
        var pedido = new JsonObject { ["emissor"] = conjunto["emissor"]!.DeepClone(), ["faturas"] = conjunto["faturas"]!.DeepClone() };

        var (status, r) = await Post("/api/cartao/analisar", pedido.ToJsonString());

        Assert.Equal(HttpStatusCode.OK, status);
        var e = g["gabarito"]!["analise"]!;
        Assert.True(Math.Abs(e["saldo_atual"]!.GetValue<double>() - r!["saldo_atual"]!.GetValue<double>()) < 0.011);
        Assert.Equal(e["teto"]!["ultrapassou"]!.GetValue<bool>(), r["teto"]!["ultrapassou"]!.GetValue<bool>());
        Assert.Equal(e["vulnerabilidade"]!["padrao"]!.GetValue<bool>(), r["vulnerabilidade"]!["padrao"]!.GetValue<bool>());
        Assert.Equal(e["sinais"]!.AsArray().Select(s => s!["codigo"]!.GetValue<string>()),
                     r["sinais"]!.AsArray().Select(s => s!["codigo"]!.GetValue<string>()));
        Assert.Equal(e["saidas"]!.AsArray().Select(s => s!["codigo"]!.GetValue<string>()),
                     r["saidas"]!.AsArray().Select(s => s!["codigo"]!.GetValue<string>()));
    }

    private static MultipartFormDataContent FormFaturas(IEnumerable<(string Nome, byte[] Conteudo)> arquivos)
    {
        var form = new MultipartFormDataContent();
        foreach (var (nome, conteudo) in arquivos)
        {
            var parte = new ByteArrayContent(conteudo);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(parte, "arquivos", nome);
        }
        return form;
    }

    [Fact]
    public async Task Cartao_extrair_le_as_faturas_enviadas_e_o_resultado_vai_direto_para_analisar()
    {
        var pasta = Path.Combine(Sinteticos, "faturas");
        var caso = GabaritoCartao.Carregar(File.ReadAllText(Path.Combine(pasta, "gabarito", "FAT-001.json")));
        using var form = FormFaturas(caso.Pdfs.Select(p => (Path.GetFileName(p), File.ReadAllBytes(Path.Combine(pasta, "pdf", p)))));

        var resp = await _http.PostAsync("/api/cartao/extrair", form);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var r = (await Ler(resp))!;
        Assert.Equal("Banco Fictício Alfa", r["emissor"]!.GetValue<string>());
        Assert.Equal(8, r["faturas"]!.AsArray().Count);
        Assert.Equal("gabarito", r["metodo"]!.GetValue<string>());
        Assert.NotNull(r["avisos"]);

        // O front manda o que foi extraído (depois da conferência) para a análise.
        var pedido = new JsonObject { ["emissor"] = r["emissor"]!.DeepClone(), ["faturas"] = r["faturas"]!.DeepClone() };
        var (status, analise) = await Post("/api/cartao/analisar", pedido.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(analise!["teto"]!["ultrapassou"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Cartao_extrair_sem_arquivos_e_400()
    {
        using var form = new MultipartFormDataContent { { new StringContent("x"), "outro_campo" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsync("/api/cartao/extrair", form)).StatusCode);
    }

    [Fact]
    public async Task Cartao_extrair_arquivo_vazio_e_400()
    {
        using var form = FormFaturas([("FAT-001-2026-03.pdf", [])]);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsync("/api/cartao/extrair", form)).StatusCode);
    }

    [Fact]
    public async Task Cartao_extrair_sem_nenhuma_fatura_lida_e_422_com_os_motivos()
    {
        using var form = FormFaturas([("extrato.pdf", [1, 2, 3])]);
        var resp = await _http.PostAsync("/api/cartao/extrair", form);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        Assert.Contains((await Ler(resp))!["erros"]!.AsArray(), e => e!.GetValue<string>().Contains("extrato.pdf"));
    }

    [Theory]
    [InlineData("""{ "emissor": "X", "faturas": [] }""", "Envie pelo menos uma fatura.")]
    [InlineData("""{ "emissor": "X", "faturas": [{ "mes": "2026-13" }] }""", "Mês inválido")]
    [InlineData("""{ "emissor": "X", "faturas": [{ "mes": "2026-10" }, { "mes": "2026-10" }] }""", "2 faturas para o mês 2026-10")]
    public async Task Cartao_analisar_com_faturas_invalidas_e_400(string pedido, string trechoDoErro)
    {
        var (status, r) = await Post("/api/cartao/analisar", pedido);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(r!["erros"]!.AsArray(), m => m!.GetValue<string>().Contains(trechoDoErro));
    }

    // ---------- documentos (E4) ----------

    [Fact]
    public async Task Documento_da_ctr002_sai_com_o_que_a_tela_da_resultado_manda()
    {
        // Como o front faz: exemplo → analisar → documentos, reenviando contrato e análise como vieram.
        var contrato = await ContratoCtr002();
        var (_, analise) = await Post("/api/analisar", new JsonObject { ["contrato"] = contrato.DeepClone() }.ToJsonString());
        var pedido = new JsonObject { ["tipo"] = "cancelamento_seguro", ["contrato"] = contrato.DeepClone(), ["analise"] = analise!.DeepClone(), ["cartao"] = null, ["plano"] = null };

        var (status, r) = await Post("/api/documentos", pedido.ToJsonString());

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("cancelamento_seguro", r!["tipo"]!.GetValue<string>());
        Assert.StartsWith("Eu, [seu nome completo], CPF [seu CPF]", r["paragrafos"]![0]!.GetValue<string>());
        Assert.All(r["anexo"]!["linhas"]!.AsArray(), l => Assert.Equal(2, l!.AsArray().Count));
        Assert.Contains(r["orientacoes"]!.AsArray(), o => o!.GetValue<string>().StartsWith("Continue pagando"));
        Assert.Null(r["simulado"]);
    }

    [Fact]
    public async Task Documento_sem_os_dados_necessarios_e_400_com_o_motivo()
    {
        var (status, r) = await Post("/api/documentos", """{ "tipo": "contestacao_cartao" }""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(r!["erros"]!.AsArray(), m => m!.GetValue<string>().Contains("uma análise de cartão"));
    }
}
