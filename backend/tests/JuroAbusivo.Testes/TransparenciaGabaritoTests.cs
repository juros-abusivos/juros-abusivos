using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

/// <summary>
/// No modo gabarito (demo pública) o PDF não é lido: os valores vêm do exemplo com o mesmo código no nome do arquivo.
/// A resposta tem de dizer isso, para a tela nunca parecer leitura.
/// </summary>
public class TransparenciaGabaritoTests(FabricaApi fabrica) : IClassFixture<FabricaApi>
{
    private readonly HttpClient _http = fabrica.CreateClient();

    private async Task<(HttpStatusCode Status, JsonNode Corpo)> Enviar(string rota, string campo, string nome)
    {
        using var form = new MultipartFormDataContent();
        var parte = new ByteArrayContent("%PDF-1.4 qualquer coisa"u8.ToArray());
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(parte, campo, nome);
        var r = await _http.PostAsync(rota, form);
        return (r.StatusCode, JsonNode.Parse(await r.Content.ReadAsStringAsync())!);
    }

    [Fact]
    public async Task Contrato_com_codigo_no_nome_vem_do_exemplo_e_diz_que_o_pdf_nao_foi_lido()
    {
        // O conteúdo nem é o da CTR-002: o modo gabarito só olha o nome.
        var (status, r) = await Enviar("/api/extrair", "arquivo", "meu-arquivo-CTR-002.pdf");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("gabarito", r["metodo"]!.GetValue<string>());
        var aviso = Assert.Single(r["avisos"]!.AsArray())!.GetValue<string>();
        Assert.Contains("Versão de demonstração", aviso);
        Assert.Contains("CTR-002", aviso);
        Assert.Contains("O PDF não foi lido", aviso);
    }

    [Fact]
    public async Task Contrato_sem_codigo_explica_que_a_leitura_esta_desligada()
    {
        var (_, r) = await Enviar("/api/extrair", "arquivo", "contrato-do-jurado.pdf");

        Assert.Null(r["contrato"]);
        Assert.Equal(ExtratorGabarito.MensagemSemLeitura, Assert.Single(r["avisos"]!.AsArray())!.GetValue<string>());
        Assert.DoesNotContain("Modo gabarito", ExtratorGabarito.MensagemSemLeitura); // sem jargão interno
    }

    [Fact]
    public async Task Fatura_sem_codigo_explica_que_a_leitura_esta_desligada()
    {
        var (status, r) = await Enviar("/api/cartao/extrair", "arquivos", "fatura-novembro.pdf");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Contains(r["erros"]!.AsArray(), e => e!.GetValue<string>().Contains("leitura automática de PDF está desligada"));
    }
}
