using System.Net;
using System.Text.Json.Nodes;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

public class ClienteLlmAnthropicTests
{
    const string VarChave = "JURO_TESTE_CHAVE_ANTHROPIC";

    sealed class ServidorFalso(params (HttpStatusCode Status, string Corpo)[] respostas) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Req, string Corpo)> Pedidos { get; } = [];
        int i;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Pedidos.Add((req, await req.Content!.ReadAsStringAsync(ct)));
            var (status, corpo) = respostas[Math.Min(i++, respostas.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(corpo) };
        }
    }

    static string Resposta(string texto, string parada = "end_turn") => new JsonObject
    {
        ["type"] = "message",
        ["content"] = new JsonArray
        {
            new JsonObject { ["type"] = "thinking", ["thinking"] = "conferindo o quadro-resumo" },
            new JsonObject { ["type"] = "text", ["text"] = texto },
        },
        ["stop_reason"] = parada,
        ["usage"] = new JsonObject { ["input_tokens"] = 3000, ["output_tokens"] = 500 },
    }.ToJsonString();

    static (ClienteLlmAnthropic Cliente, ServidorFalso Servidor) Criar(OpcoesLlm? op, params (HttpStatusCode, string)[] respostas)
    {
        Environment.SetEnvironmentVariable(VarChave, "chave-de-teste");
        var servidor = new ServidorFalso(respostas);
        op ??= new OpcoesLlm { Provedor = "anthropic", BaseUrl = OpcoesLlm.UrlAnthropic, Modelo = OpcoesLlm.ModeloAnthropic };
        op.VariavelChave = VarChave;
        return (new ClienteLlmAnthropic(new HttpClient(servidor), op) { Esperar = (_, _) => Task.CompletedTask }, servidor);
    }

    [Fact]
    public async Task Envia_cabecalhos_e_corpo_da_api_de_mensagens()
    {
        var (cliente, servidor) = Criar(new OpcoesLlm { Provedor = "anthropic", BaseUrl = OpcoesLlm.UrlAnthropic, Modelo = "claude-haiku-5-5", Esforco = "low" },
            (HttpStatusCode.OK, Resposta("{\"ok\":true}")));

        var r = await cliente.CompletarAsync("sistema", "texto do contrato");

        Assert.Equal("{\"ok\":true}", r);
        var (req, corpo) = Assert.Single(servidor.Pedidos);
        Assert.Equal("https://api.anthropic.com/v1/messages", req.RequestUri!.ToString());
        Assert.Equal("chave-de-teste", req.Headers.GetValues("x-api-key").Single());
        Assert.Equal(ClienteLlmAnthropic.Versao, req.Headers.GetValues("anthropic-version").Single());
        Assert.Null(req.Headers.Authorization);
        var j = JsonNode.Parse(corpo)!;
        Assert.Equal("claude-haiku-5-5", j["model"]!.GetValue<string>());
        Assert.Equal("sistema", j["system"]!.GetValue<string>());
        Assert.Equal("user", j["messages"]![0]!["role"]!.GetValue<string>());
        Assert.Equal("texto do contrato", j["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Equal("low", j["output_config"]!["effort"]!.GetValue<string>());
        Assert.True(j["max_tokens"]!.GetValue<int>() > 0);
    }

    [Fact]
    public async Task Ignora_blocos_de_raciocinio_e_soma_tokens()
    {
        var (cliente, _) = Criar(null, (HttpStatusCode.OK, Resposta("{\"a\":1}")), (HttpStatusCode.OK, Resposta("{\"b\":2}")));

        Assert.Equal("{\"a\":1}", await cliente.CompletarAsync("s", "u"));
        Assert.Equal("{\"b\":2}", await cliente.CompletarAsync("s", "u"));
        Assert.Equal(6000, cliente.TokensEntrada);
        Assert.Equal(1000, cliente.TokensSaida);
    }

    [Fact]
    public async Task Sem_esforco_nao_envia_output_config()
    {
        var (cliente, servidor) = Criar(null, (HttpStatusCode.OK, Resposta("{}")));
        await cliente.CompletarAsync("s", "u");
        Assert.Null(JsonNode.Parse(servidor.Pedidos[0].Corpo)!["output_config"]);
    }

    [Fact]
    public async Task Tenta_de_novo_em_limite_e_sobrecarga()
    {
        var (cliente, servidor) = Criar(null,
            ((HttpStatusCode)429, "{\"type\":\"error\",\"error\":{\"type\":\"rate_limit_error\"}}"),
            ((HttpStatusCode)529, "{\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\"}}"),
            (HttpStatusCode.OK, Resposta("{\"ok\":1}")));

        Assert.Equal("{\"ok\":1}", await cliente.CompletarAsync("s", "u"));
        Assert.Equal(3, servidor.Pedidos.Count);
    }

    [Fact]
    public async Task Erro_de_requisicao_nao_tenta_de_novo()
    {
        var (cliente, servidor) = Criar(null, (HttpStatusCode.BadRequest, "{\"type\":\"error\",\"error\":{\"message\":\"model: not found\"}}"));
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => cliente.CompletarAsync("s", "u"));
        Assert.Contains("400", ex.Message);
        Assert.Single(servidor.Pedidos);
    }

    [Fact]
    public async Task Resposta_cortada_por_max_tokens_vira_erro_claro()
    {
        var (cliente, _) = Criar(null, (HttpStatusCode.OK, Resposta("{\"instituicao\": {\"nome\": \"Ban", "max_tokens")));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => cliente.CompletarAsync("s", "u"));
        Assert.Contains("max_tokens", ex.Message);
    }

    [Fact]
    public async Task Sem_chave_avisa_qual_variavel_definir()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"))) return; // a máquina tem a chave de fallback
        var op = new OpcoesLlm { Provedor = "anthropic", VariavelChave = "JURO_TESTE_VARIAVEL_INEXISTENTE" };
        var cliente = new ClienteLlmAnthropic(new HttpClient(new ServidorFalso((HttpStatusCode.OK, Resposta("{}")))), op);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => cliente.CompletarAsync("s", "u"));
        Assert.Contains("JURO_TESTE_VARIAVEL_INEXISTENTE", ex.Message);
    }

    [Fact]
    public void Fabrica_escolhe_o_cliente_pelo_provedor()
    {
        using var http = new HttpClient();
        Assert.IsType<ClienteLlmAnthropic>(ClienteLlm.Criar(http, new OpcoesLlm { Provedor = "Anthropic" }));
        Assert.IsType<ClienteLlmOpenAiCompativel>(ClienteLlm.Criar(http, new OpcoesLlm()));
    }
}
