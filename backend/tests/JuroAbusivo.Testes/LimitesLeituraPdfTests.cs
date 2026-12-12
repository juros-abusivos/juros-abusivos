using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using JuroAbusivo.Api;
using JuroAbusivo.Extracao;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace JuroAbusivo.Testes;

/// <summary>
/// Limites da leitura de PDF no modo llm: PDFs por IP, validação antes de gastar cota, páginas, escaneado com peso,
/// fila do PdfPig, erro do provedor fora da tela, entradas absurdas, IP do Cloudflare e consentimento.
/// Nenhuma chamada sai da máquina: o LLM aponta para uma porta local fechada ou para um handler falso.
/// </summary>
public class LimitesLeituraPdfTests
{
    private sealed class Fabrica(Dictionary<string, string>? config = null, Action<IServiceCollection>? servicos = null)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Mercado:UsarApisBcb", "false");
            builder.UseSetting("PastaSinteticos", Dados.PastaSinteticos());
            builder.UseSetting("Mercado:ArquivoSemente", Path.Combine(Dados.PastaSinteticos(), "referencias_mercado.json"));
            builder.UseSetting("Extracao:Modo", "llm");
            builder.UseSetting("Llm:Provedor", "openai");
            builder.UseSetting("Llm:BaseUrl", "http://127.0.0.1:9/"); // porta fechada: falha na hora, sem rede
            builder.UseSetting("Llm:TimeoutSegundos", "5");
            builder.UseSetting("LimiteLeitura:PorIpPorHora", "100");
            builder.UseSetting("LimiteLeitura:PorDia", "1000");
            builder.UseSetting("LimiteLeitura:ConfiarCabecalhosCloudflare", "true");
            foreach (var (k, v) in config ?? []) builder.UseSetting(k, v);
            if (servicos is not null) builder.ConfigureTestServices(servicos);
        }
    }

    private static readonly string Sinteticos = Dados.PastaSinteticos();
    private static readonly byte[] Contrato = File.ReadAllBytes(Path.Combine(Sinteticos, "pdf", "CTR-001.pdf")); // 4 páginas
    private static readonly byte[] Escaneado = File.ReadAllBytes(Path.Combine(Sinteticos, "pdf_escaneado", "CTR-017_escaneado.pdf")); // 3 páginas
    private static readonly byte[] Fatura = File.ReadAllBytes(Path.Combine(Sinteticos, "faturas", "pdf", "FAT-001", "FAT-001-2026-03.pdf"));
    private static readonly byte[] NaoEPdf = Encoding.UTF8.GetBytes("isto é um .txt renomeado para .pdf");

    private static async Task<(HttpStatusCode Status, JsonNode? Corpo)> Ler(HttpResponseMessage r)
    {
        var texto = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, texto.Length == 0 ? null : JsonNode.Parse(texto));
    }

    private static async Task<(HttpStatusCode Status, JsonNode? Corpo)> EnviarContrato(HttpClient http, byte[] pdf,
        string? ip = null, bool consentimento = true)
    {
        using var form = new MultipartFormDataContent();
        var parte = new ByteArrayContent(pdf);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(parte, "arquivo", "meu-contrato.pdf");
        if (consentimento) form.Add(new StringContent("true"), "consentimento");
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/extrair") { Content = form };
        if (ip is not null) req.Headers.Add("CF-Connecting-IP", ip);
        return await Ler(await http.SendAsync(req));
    }

    private static async Task<(HttpStatusCode Status, JsonNode? Corpo)> EnviarFaturas(HttpClient http, int quantas,
        string? ip = null, byte[]? pdf = null, bool consentimento = true)
    {
        using var form = new MultipartFormDataContent();
        for (var i = 0; i < quantas; i++)
        {
            var parte = new ByteArrayContent(pdf ?? Fatura);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(parte, "arquivos", $"fatura-{i:00}.pdf");
        }
        if (consentimento) form.Add(new StringContent("true"), "consentimento");
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/cartao/extrair") { Content = form };
        if (ip is not null) req.Headers.Add("CF-Connecting-IP", ip);
        return await Ler(await http.SendAsync(req));
    }

    private static string Erro(JsonNode? corpo) => corpo!["erro"]!.GetValue<string>();

    // ---------- 1. Limite por PDF, não por envio ----------

    [Fact]
    public async Task Tres_lotes_de_12_faturas_do_mesmo_ip_o_terceiro_e_429_e_outro_ip_nao_e_afetado()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PdfsPorIpPorHora"] = "30" });
        var http = f.CreateClient();

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await EnviarFaturas(http, 12, "200.1.1.1")).Status);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await EnviarFaturas(http, 12, "200.1.1.1")).Status);
        var (status, corpo) = await EnviarFaturas(http, 12, "200.1.1.1");
        Assert.Equal(HttpStatusCode.TooManyRequests, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemPorIp, Erro(corpo));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await EnviarFaturas(http, 12, "200.2.2.2")).Status);
    }

    [Fact]
    public async Task O_limite_por_envio_continua_valendo_como_segunda_barreira()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PorIpPorHora"] = "2" });
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato)).Status);
        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato)).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await EnviarContrato(http, Contrato)).Status);
    }

    [Fact]
    public void Limite_de_pdfs_nao_reserva_nada_quando_recusa()
    {
        using var limite = new LimitePdfsPorIp(new OpcoesLimiteLeitura { PdfsPorIpPorHora = 30 });
        Assert.True(limite.TentarConsumir("a", 24));
        Assert.False(limite.TentarConsumir("a", 7));
        Assert.True(limite.TentarConsumir("a", 6));
        Assert.False(limite.TentarConsumir("b", 31)); // acima do limite inteiro: recusa sem exceção
        Assert.True(limite.TentarConsumir("b", 30));
    }

    // ---------- 2. Validação antes de gastar ----------

    [Fact]
    public async Task Arquivo_que_nao_e_pdf_e_400_e_nao_gasta_a_cota()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PorDia"] = "1", ["LimiteLeitura:PdfsPorIpPorHora"] = "1" });
        var http = f.CreateClient();

        var (status, corpo) = await EnviarContrato(http, NaoEPdf);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(ValidadorPdf.MensagemInvalido("do contrato"), Erro(corpo));

        // A cota do dia e o limite por IP (1 cada) continuam livres para um PDF de verdade.
        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato)).Status);
    }

    [Fact]
    public async Task Pdf_corrompido_e_400_e_nao_500()
    {
        using var f = new Fabrica();
        var corrompido = Contrato[..2000]; // começa com %PDF-, mas não abre
        var (status, corpo) = await EnviarContrato(f.CreateClient(), corrompido);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(ValidadorPdf.MensagemInvalido("do contrato"), Erro(corpo));
    }

    [Fact]
    public async Task Pdf_com_paginas_acima_do_limite_e_400_com_o_numero_de_paginas()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PaginasContrato"] = "2" });
        var (status, corpo) = await EnviarContrato(f.CreateClient(), Contrato);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(ValidadorPdf.MensagemPaginasDemais(4, 2, "do contrato"), Erro(corpo));
    }

    [Fact]
    public async Task Lote_com_uma_fatura_invalida_e_recusado_inteiro_sem_gastar_a_cota()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PorDia"] = "2" });
        var http = f.CreateClient();

        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(Fatura), "arquivos", "boa.pdf");
            form.Add(new ByteArrayContent(NaoEPdf), "arquivos", "ruim.pdf");
            form.Add(new StringContent("true"), "consentimento");
            var (status, corpo) = await Ler(await http.PostAsync("/api/cartao/extrair", form));
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.StartsWith("ruim.pdf: ", Erro(corpo));
        }

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await EnviarFaturas(http, 2)).Status);
    }

    [Fact]
    public void Cabecalho_pdf_e_procurado_no_primeiro_kilobyte()
    {
        Assert.True(ValidadorPdf.PareceePdf("%PDF-1.7"u8));
        Assert.True(ValidadorPdf.PareceePdf([.. new byte[100], .. "%PDF-1.4"u8]));
        Assert.False(ValidadorPdf.PareceePdf([.. new byte[2000], .. "%PDF-1.4"u8]));
        Assert.False(ValidadorPdf.PareceePdf(NaoEPdf));
        Assert.False(ValidadorPdf.PareceePdf([]));
    }

    // ---------- 3. Fila do PdfPig ----------

    [Fact]
    public async Task Fila_ocupada_alem_do_tempo_lanca_e_libera_depois()
    {
        var fila = new FilaLeituraPdf();
        var leitor = new ExtratorTextoPdfPig(fila: fila);
        fila.Esperar(); // outra leitura em andamento

        await Assert.ThrowsAsync<FilaLeituraPdfCheiaException>(() =>
            leitor.LerComLimiteAsync(Contrato, 40, TimeSpan.FromMilliseconds(50)));

        fila.Liberar();
        var leitura = await leitor.LerComLimiteAsync(Contrato, 40, TimeSpan.FromSeconds(5));
        Assert.Equal(4, leitura.Paginas);
        Assert.False(string.IsNullOrWhiteSpace(leitura.Texto));
    }

    [Fact]
    public async Task Leitura_com_limite_nao_le_o_texto_quando_passa_das_paginas()
    {
        var leitura = await new ExtratorTextoPdfPig(fila: new FilaLeituraPdf()).LerComLimiteAsync(Contrato, 3, TimeSpan.FromSeconds(5));
        Assert.Equal(4, leitura.Paginas);
        Assert.Null(leitura.Texto);
    }

    private sealed class LeitorComFilaCheia : IExtratorTextoPdf
    {
        public string Extrair(Stream pdf) => throw new FilaLeituraPdfCheiaException();
        public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf) => throw new FilaLeituraPdfCheiaException();
        public Task<LeituraPdf> LerComLimiteAsync(byte[] pdf, int maxPaginas, TimeSpan espera, CancellationToken ct = default) =>
            throw new FilaLeituraPdfCheiaException();
    }

    [Fact]
    public async Task Fila_cheia_responde_503_com_mensagem()
    {
        using var f = new Fabrica(servicos: s => s.AddSingleton<IExtratorTextoPdf>(new LeitorComFilaCheia()));
        var (status, corpo) = await EnviarContrato(f.CreateClient(), Contrato);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemFilaCheia, Erro(corpo));
    }

    // ---------- 4. Escaneado ----------

    [Fact]
    public async Task Escaneado_com_paginas_demais_e_recusado_antes_do_envio()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PaginasEscaneado"] = "2" });
        var (status, corpo) = await EnviarContrato(f.CreateClient(), Escaneado);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(ValidadorPdf.MensagemEscaneadoPaginasDemais(3, 2, "do contrato"), Erro(corpo));
    }

    [Fact]
    public async Task Escaneado_gasta_da_cota_pelo_numero_de_paginas()
    {
        // 3 páginas, uma leitura por página: gasta 3. Com teto 2, não cabe; com teto 3, cabe uma vez só.
        using (var f = new Fabrica(new() { ["LimiteLeitura:PaginasPorLeituraEscaneada"] = "1", ["LimiteLeitura:PorDia"] = "2" }))
        {
            var (status, corpo) = await EnviarContrato(f.CreateClient(), Escaneado);
            Assert.Equal(HttpStatusCode.TooManyRequests, status);
            Assert.Equal(OpcoesLimiteLeitura.MensagemPorDia, Erro(corpo));
        }
        using (var f = new Fabrica(new() { ["LimiteLeitura:PaginasPorLeituraEscaneada"] = "1", ["LimiteLeitura:PorDia"] = "4" }))
        {
            var http = f.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Escaneado)).Status);
            Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato)).Status);   // 3 + 1 = 4
            Assert.Equal(HttpStatusCode.TooManyRequests, (await EnviarContrato(http, Contrato)).Status);
        }
    }

    [Fact]
    public async Task Peso_do_escaneado_arredonda_para_cima()
    {
        var limites = new LimitesPdf(40, 20, 5);
        var leitor = new ExtratorTextoPdfPig(fila: new FilaLeituraPdf());
        var escaneado = await ValidadorPdf.ValidarAsync(leitor, Escaneado, limites, "do contrato", TimeSpan.FromSeconds(5));
        var comTexto = await ValidadorPdf.ValidarAsync(leitor, Contrato, limites, "do contrato", TimeSpan.FromSeconds(5));

        Assert.True(escaneado.Escaneado);
        Assert.Equal(1, escaneado.Peso); // ceil(3 / 5)
        Assert.False(comTexto.Escaneado);
        Assert.Equal(1, comTexto.Peso);
    }

    // ---------- 5. Erro do provedor fora da tela ----------

    private sealed class ProvedorComErro(string corpo) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(corpo) });
    }

    [Fact]
    public async Task Erro_do_provedor_nao_chega_na_resposta_da_api()
    {
        var corpoInterno = "DETALHE-INTERNO-" + new string('x', 4000);
        using var f = new Fabrica(servicos: s => s.AddHttpClient("llm").ConfigurePrimaryHttpMessageHandler(() => new ProvedorComErro(corpoInterno)));
        var http = f.CreateClient();

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(Contrato), "arquivo", "c.pdf");
        form.Add(new StringContent("true"), "consentimento");
        var resposta = await http.PostAsync("/api/extrair", form);
        var texto = await resposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.DoesNotContain("DETALHE-INTERNO", texto);
        Assert.Contains(ExtratorContratoLlm.MensagemFalhaLeitura, texto);

        var faturas = await (await http.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/cartao/extrair")
        {
            Content = new MultipartFormDataContent { { new ByteArrayContent(Fatura), "arquivos", "f.pdf" }, { new StringContent("true"), "consentimento" } },
        })).Content.ReadAsStringAsync();
        Assert.DoesNotContain("DETALHE-INTERNO", faturas);
    }

    // ---------- 6. Entradas absurdas viram 400 ----------

    [Fact]
    public async Task Entradas_absurdas_sao_400_e_nao_500()
    {
        using var f = new Fabrica();
        var http = f.CreateClient();

        var contrato = JsonNode.Parse(await http.GetStringAsync("/api/exemplos/CTR-002"))!;
        contrato["numero_parcelas"] = 100000;
        var analise = await http.PostAsync("/api/analisar",
            new StringContent(new JsonObject { ["contrato"] = contrato }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, analise.StatusCode);
        Assert.Contains("no máximo 600", await analise.Content.ReadAsStringAsync());

        contrato = JsonNode.Parse(await http.GetStringAsync("/api/exemplos/CTR-002"))!;
        contrato["data_emissao"] = "1900-01-01";
        var datas = await http.PostAsync("/api/analisar",
            new StringContent(new JsonObject { ["contrato"] = contrato }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, datas.StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/mercado/media?modalidade=aquisicao_veiculos&ano=0&mes=1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/mercado/ranking?modalidade=aquisicao_veiculos&ano=2026&mes=13")).StatusCode);

        var faturas = new JsonArray([.. Enumerable.Range(0, 37).Select(i => (JsonNode)new JsonObject { ["mes"] = $"{2020 + i / 12}-{i % 12 + 1:00}" })]);
        var cartao = await http.PostAsync("/api/cartao/analisar",
            new StringContent(new JsonObject { ["emissor"] = "X", ["faturas"] = faturas }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, cartao.StatusCode);
        Assert.Contains("no máximo 36", await cartao.Content.ReadAsStringAsync());

        var dividas = new JsonArray([.. Enumerable.Range(0, 51).Select(i => (JsonNode)new JsonObject
            { ["credor"] = $"Credor {i}", ["modalidade"] = "credito_pessoal_nao_consignado", ["saldo"] = 1000, ["parcela_atual"] = 100 })]);
        var plano = await http.PostAsync("/api/superendividamento/plano",
            new StringContent(new JsonObject { ["renda_mensal"] = 5000, ["despesas_essenciais"] = 1000, ["dividas"] = dividas }.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, plano.StatusCode);
        Assert.Contains("no máximo 50", await plano.Content.ReadAsStringAsync());
    }

    // ---------- 7. Cabeçalho do Cloudflare só quando configurado ----------

    [Fact]
    public async Task Com_a_opcao_desligada_o_cf_connecting_ip_e_ignorado()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:ConfiarCabecalhosCloudflare"] = "false", ["LimiteLeitura:PdfsPorIpPorHora"] = "1" });
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato, ip: "200.1.1.1")).Status);
        // Inventar outro IP no cabeçalho não escapa do limite: vale o IP da conexão.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await EnviarContrato(http, Contrato, ip: "200.9.9.9")).Status);
    }

    [Fact]
    public async Task Com_a_opcao_ligada_o_cf_connecting_ip_separa_os_usuarios()
    {
        using var f = new Fabrica(new() { ["LimiteLeitura:PdfsPorIpPorHora"] = "1" });
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato, ip: "200.1.1.1")).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await EnviarContrato(http, Contrato, ip: "200.1.1.1")).Status);
        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http, Contrato, ip: "200.9.9.9")).Status);
    }

    // ---------- 8. Consentimento exigido pela API com IA externa ----------

    [Fact]
    public async Task Com_ia_externa_o_upload_sem_consentimento_e_400()
    {
        // 192.0.2.1 é endereço de documentação (não roteável): conta como IA externa, e nada chega a ser enviado.
        using var f = new Fabrica(new() { ["Llm:BaseUrl"] = "http://192.0.2.1/" });
        var http = f.CreateClient();

        var (status, corpo) = await EnviarContrato(http, NaoEPdf, consentimento: false);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemSemConsentimento, Erro(corpo));

        (status, corpo) = await EnviarFaturas(http, 1, pdf: NaoEPdf, consentimento: false);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemSemConsentimento, Erro(corpo));

        // Com o aceite, passa dessa etapa (e para na validação do arquivo, sem chamar a IA).
        (status, corpo) = await EnviarContrato(http, NaoEPdf, consentimento: true);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal(ValidadorPdf.MensagemInvalido("do contrato"), Erro(corpo));
    }

    [Fact]
    public async Task Com_ia_local_o_consentimento_nao_e_exigido()
    {
        using var f = new Fabrica(); // 127.0.0.1: IA local
        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(f.CreateClient(), Contrato, consentimento: false)).Status);
    }
}
