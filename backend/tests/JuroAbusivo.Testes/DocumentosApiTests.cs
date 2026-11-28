using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Testes;

/// <summary>
/// POST /api/documentos, encadeado como o front faz: exemplo → analisar → documentos.
/// Confere o formato de tipos.ts e as regras de redação de docs/API-FRONT.md.
/// </summary>
public class DocumentosApiTests(FabricaApi fabrica) : IClassFixture<FabricaApi>
{
    private readonly HttpClient _http = fabrica.CreateClient();
    private static readonly string Sinteticos = Dados.PastaSinteticos();

    private async Task<(HttpStatusCode Status, JsonNode? Corpo)> Post(string rota, JsonNode corpo)
    {
        var r = await _http.PostAsync(rota, new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json"));
        var texto = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, texto.Length == 0 ? null : JsonNode.Parse(texto));
    }

    private async Task<(JsonNode Contrato, JsonNode Analise)> ContratoAnalisado(string id)
    {
        var contrato = JsonNode.Parse(await _http.GetStringAsync($"/api/exemplos/{id}"))!;
        var caso = Gabarito.Carregar(File.ReadAllText(Path.Combine(Sinteticos, "gabarito", id + ".json")));
        var (status, analise) = await Post("/api/analisar",
            new JsonObject { ["contrato"] = contrato.DeepClone(), ["data_referencia"] = caso.DataReferencia.ToString("yyyy-MM-dd") });
        Assert.Equal(HttpStatusCode.OK, status);
        return (contrato, analise!);
    }

    private static string TextoTodo(JsonNode d) => string.Join("\n",
        new[] { d["titulo"]!.GetValue<string>() }
            .Concat(d["paragrafos"]!.AsArray().Select(p => p!.GetValue<string>()))
            .Concat(d["orientacoes"]!.AsArray().Select(p => p!.GetValue<string>())));

    private static void RegrasDeRedacao(JsonNode d)
    {
        var texto = TextoTodo(d).ToLowerInvariant();
        Assert.DoesNotContain("abusiv", texto);
        Assert.DoesNotContain("ilegal", texto);
        Assert.DoesNotContain("pare de pagar", texto);
        Assert.Contains("continue pagando", texto);
        // Campos pessoais ficam entre colchetes para o usuário preencher. No Consumidor.gov.br
        // a pessoa já está identificada pelo login, então lá só os protocolos ficam em aberto.
        Assert.Contains(d["tipo"]!.GetValue<string>() == "reclamacao_consumidor_gov" ? "[protocolo do sac]" : "[seu cpf]", texto);
    }

    [Theory]
    [InlineData("cancelamento_seguro", "seguro prestamista", "Tema 972")]
    [InlineData("estorno_tarifa", "estorno", "avaliação do bem")]
    [InlineData("reclamacao_sac", "cálculo", "Custo Efetivo Total")]
    [InlineData("reclamacao_consumidor_gov", "Consumidor.gov.br", "[protocolo do SAC]")]
    public async Task Ctr002_gera_cada_documento_do_contrato(string tipo, string noTitulo, string noTexto)
    {
        var (contrato, analise) = await ContratoAnalisado("CTR-002");

        var (status, d) = await Post("/api/documentos",
            new JsonObject { ["tipo"] = tipo, ["contrato"] = contrato.DeepClone(), ["analise"] = analise.DeepClone() });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(tipo, d!["tipo"]!.GetValue<string>());
        Assert.Contains(noTitulo, d["titulo"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(noTexto, TextoTodo(d));
        Assert.Contains(contrato["instituicao"]!["nome"]!.GetValue<string>(), d["destinatario"]!.GetValue<string>());
        Assert.Null(d["simulado"]);
        RegrasDeRedacao(d);

        // Memória de cálculo: pares [rótulo, valor], com o CET recalculado.
        var linhas = d["anexo"]!["linhas"]!.AsArray();
        Assert.All(linhas, l => Assert.Equal(2, l!.AsArray().Count));
        Assert.Contains(linhas, l => l![0]!.GetValue<string>().StartsWith("CET recalculado"));
    }

    [Fact]
    public async Task Cancelamento_do_seguro_pede_de_volta_o_premio_do_contrato()
    {
        var (contrato, analise) = await ContratoAnalisado("CTR-002");
        var premio = contrato["seguro"]!["premio"]!.GetValue<double>();

        var (_, d) = await Post("/api/documentos",
            new JsonObject { ["tipo"] = "cancelamento_seguro", ["contrato"] = contrato.DeepClone(), ["analise"] = analise.DeepClone() });

        var valor = Core.Formato.Brl(premio);
        Assert.Contains($"devolução de {valor}", TextoTodo(d!));
    }

    [Fact]
    public async Task Contestacao_do_cartao_cita_o_teto_e_o_excedente()
    {
        var g = JsonNode.Parse(File.ReadAllText(Path.Combine(Sinteticos, "faturas", "gabarito", "FAT-001.json")))!["conjunto"]!;
        var (_, cartao) = await Post("/api/cartao/analisar", new JsonObject { ["emissor"] = g["emissor"]!.DeepClone(), ["faturas"] = g["faturas"]!.DeepClone() });
        Assert.True(cartao!["teto"]!["ultrapassou"]!.GetValue<bool>());

        var (status, d) = await Post("/api/documentos", new JsonObject { ["tipo"] = "contestacao_cartao", ["cartao"] = cartao.DeepClone() });

        Assert.Equal(HttpStatusCode.OK, status);
        var texto = TextoTodo(d!);
        Assert.Contains("Lei 14.690/2023", texto);
        Assert.Contains(Core.Formato.Brl(cartao["teto"]!["excedente"]!.GetValue<double>()), texto);
        RegrasDeRedacao(d!);
    }

    [Fact]
    public async Task Plano_de_superendividamento_lista_credores_e_o_que_fica_fora()
    {
        var pedidoPlano = JsonNode.Parse("""
            { "renda_mensal": 3800, "despesas_essenciais": 2350, "dividas": [
                { "credor": "Banco Fictício Alfa", "modalidade": "cartao_rotativo", "saldo": 6800, "parcela_atual": 1020 },
                { "credor": "Financeira V", "modalidade": "aquisicao_veiculos", "saldo": 30000, "parcela_atual": 400 } ] }
            """)!;
        var (_, plano) = await Post("/api/superendividamento/plano", pedidoPlano);

        var (status, d) = await Post("/api/documentos", new JsonObject { ["tipo"] = "plano_superendividamento", ["plano"] = plano!.DeepClone() });

        Assert.Equal(HttpStatusCode.OK, status);
        var texto = TextoTodo(d!);
        Assert.Contains("Lei 14.181/2021", texto);
        Assert.Contains("art. 104-A", texto); // o veículo fica fora da repactuação
        var linhas = d!["anexo"]!["linhas"]!.AsArray();
        Assert.Equal(2, linhas.Count);
        Assert.Contains(linhas, l => l![1]!.GetValue<string>().StartsWith("fora do plano"));
        RegrasDeRedacao(d);
    }

    [Theory]
    [InlineData("""{ "tipo": "cancelamento_seguro" }""", "contrato com seguro")]
    [InlineData("""{ "tipo": "contestacao_cartao" }""", "análise de cartão")]
    [InlineData("""{ "tipo": "plano_superendividamento" }""", "plano montado")]
    public async Task Sem_os_dados_necessarios_e_400(string pedido, string mensagem)
    {
        var (status, r) = await Post("/api/documentos", JsonNode.Parse(pedido)!);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(r!["erros"]!.AsArray(), e => e!.GetValue<string>().Contains(mensagem));
    }

    [Fact]
    public async Task Estorno_sem_sinal_de_tarifa_e_400()
    {
        var (contrato, analise) = await ContratoAnalisado("CTR-002");
        var semSinais = analise.DeepClone();
        semSinais["sinais"] = new JsonArray();

        var (status, _) = await Post("/api/documentos",
            new JsonObject { ["tipo"] = "estorno_tarifa", ["contrato"] = contrato.DeepClone(), ["analise"] = semSinais });

        Assert.Equal(HttpStatusCode.BadRequest, status);
    }
}
