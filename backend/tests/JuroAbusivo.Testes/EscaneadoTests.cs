using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

/// <summary>Tarefa 1-4: PDF sem camada de texto vai para o LLM como documento (imagem de cada página).</summary>
public class EscaneadoTests
{
    static readonly byte[] PdfFalso = "%PDF-1.4 escaneado"u8.ToArray();

    static string GabaritoJson(string id = "CTR-002") =>
        JsonSerializer.Serialize(Gabarito.Carregar(File.ReadAllText(Path.Combine(Dados.PastaSinteticos(), "gabarito", id + ".json"))).Contrato, Json.Opcoes);

    sealed class TextoFixo(string texto) : IExtratorTextoPdf
    {
        public string Extrair(Stream pdf) => texto;
        public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf) => [];
    }

    /// <summary>Cliente que lê texto e documento, e grava o que recebeu.</summary>
    sealed class ClienteFalso(params string[] respostas) : IClienteLlm, IClienteLlmDocumento
    {
        public List<string> PedidosTexto { get; } = [];
        public List<(byte[] Pdf, string Usuario)> PedidosPdf { get; } = [];
        int i;
        string Proxima() => respostas[Math.Min(i++, respostas.Length - 1)];

        public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default)
        {
            PedidosTexto.Add(usuario);
            return Task.FromResult(Proxima());
        }

        public Task<string> CompletarComPdfAsync(string sistema, byte[] pdf, string usuario, CancellationToken ct = default)
        {
            PedidosPdf.Add((pdf, usuario));
            return Task.FromResult(Proxima());
        }
    }

    /// <summary>Cliente só de texto (Ollama, Gemini).</summary>
    sealed class ClienteSoTexto : IClienteLlm
    {
        public int Chamadas;
        public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default)
        {
            Chamadas++;
            return Task.FromResult("{}");
        }
    }

    [Fact]
    public async Task Pdf_sem_texto_vai_como_documento_e_vira_contrato()
    {
        var llm = new ClienteFalso(GabaritoJson());
        var d = await new ExtratorContratoLlm(new TextoFixo(""), llm).ExtrairDetalhadoAsync(new MemoryStream(PdfFalso));

        Assert.NotNull(d.Resultado.Contrato);
        Assert.Equal(ExtratorContratoLlm.MetodoImagem, d.Resultado.Metodo);
        Assert.Equal(1, d.Tentativas);
        Assert.Empty(llm.PedidosTexto);
        var (pdf, usuario) = Assert.Single(llm.PedidosPdf);
        Assert.Equal(PdfFalso, pdf);
        Assert.Contains("PDF anexo", usuario);
        Assert.Contains(d.Resultado.Avisos, a => a.Contains("lido como imagem"));
    }

    [Fact]
    public async Task Pdf_com_texto_continua_indo_como_texto()
    {
        var texto = string.Concat(Enumerable.Repeat("Valor liberado | R$ 46.900,00\n", 20));
        var llm = new ClienteFalso(GabaritoJson());
        var d = await new ExtratorContratoLlm(new TextoFixo(texto), llm).ExtrairDetalhadoAsync(new MemoryStream(PdfFalso));

        Assert.Equal(ExtratorContratoLlm.MetodoTexto, d.Resultado.Metodo);
        Assert.Single(llm.PedidosTexto);
        Assert.Empty(llm.PedidosPdf);
    }

    [Fact]
    public async Task Sem_texto_e_cliente_so_de_texto_explica_como_resolver()
    {
        var llm = new ClienteSoTexto();
        var d = await new ExtratorContratoLlm(new TextoFixo(""), llm).ExtrairDetalhadoAsync(new MemoryStream(PdfFalso));

        Assert.Null(d.Resultado.Contrato);
        Assert.Equal(0, d.Tentativas);
        Assert.Equal(0, llm.Chamadas);
        Assert.Contains(d.Resultado.Avisos, a => a.Contains("anthropic"));
    }

    [Fact]
    public async Task Documento_tenta_de_novo_mostrando_o_erro()
    {
        var llm = new ClienteFalso("não consegui ler", GabaritoJson());
        var d = await new ExtratorContratoLlm(new TextoFixo(""), llm).ExtrairDetalhadoAsync(new MemoryStream(PdfFalso));

        Assert.NotNull(d.Resultado.Contrato);
        Assert.Equal(2, d.Tentativas);
        Assert.Equal(2, llm.PedidosPdf.Count);
        Assert.Contains("resposta anterior", llm.PedidosPdf[1].Usuario);
    }

    [Fact]
    public async Task Cliente_anthropic_manda_o_pdf_em_base64_antes_do_texto()
    {
        const string var = "JURO_TESTE_CHAVE_ANTHROPIC_PDF";
        Environment.SetEnvironmentVariable(var, "chave");
        var resposta = new JsonObject
        {
            ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = "{}" } },
            ["stop_reason"] = "end_turn",
            ["usage"] = new JsonObject { ["input_tokens"] = 3500, ["output_tokens"] = 400 },
        }.ToJsonString();
        var servidor = new Servidor(resposta);
        var cliente = new ClienteLlmAnthropic(new HttpClient(servidor),
            new OpcoesLlm { Provedor = "anthropic", BaseUrl = OpcoesLlm.UrlAnthropic, Modelo = OpcoesLlm.ModeloAnthropic, VariavelChave = var });

        await cliente.CompletarComPdfAsync("sistema", PdfFalso, "extraia");

        var conteudo = JsonNode.Parse(servidor.Corpo!)!["messages"]![0]!["content"]!.AsArray();
        Assert.Equal(2, conteudo.Count);
        Assert.Equal("document", conteudo[0]!["type"]!.GetValue<string>());
        Assert.Equal("base64", conteudo[0]!["source"]!["type"]!.GetValue<string>());
        Assert.Equal("application/pdf", conteudo[0]!["source"]!["media_type"]!.GetValue<string>());
        Assert.Equal(Convert.ToBase64String(PdfFalso), conteudo[0]!["source"]!["data"]!.GetValue<string>());
        Assert.Equal("text", conteudo[1]!["type"]!.GetValue<string>());
        Assert.Equal("extraia", conteudo[1]!["text"]!.GetValue<string>());
        Assert.Equal(3500, cliente.TokensEntrada);
    }

    sealed class Servidor(string resposta) : HttpMessageHandler
    {
        public string? Corpo;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Corpo = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(resposta) };
        }
    }
}
