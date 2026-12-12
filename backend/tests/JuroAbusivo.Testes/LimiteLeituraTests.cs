using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using JuroAbusivo.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JuroAbusivo.Testes;

/// <summary>
/// No modo llm a URL pública gasta da chave da Anthropic: limite por IP por hora e teto diário global.
/// A API de teste aponta o LLM para uma porta local fechada: nenhuma chamada sai da máquina, com ou sem chave no ambiente.
/// </summary>
public class LimiteLeituraTests
{
    private sealed class FabricaLlm(int porIpPorHora, int porDia, string modo = "llm") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Mercado:UsarApisBcb", "false");
            builder.UseSetting("PastaSinteticos", Dados.PastaSinteticos());
            builder.UseSetting("Mercado:ArquivoSemente", Path.Combine(Dados.PastaSinteticos(), "referencias_mercado.json"));
            builder.UseSetting("Extracao:Modo", modo);
            builder.UseSetting("Llm:Provedor", "openai");
            builder.UseSetting("Llm:BaseUrl", "http://127.0.0.1:9/"); // porta fechada: falha na hora, sem rede
            builder.UseSetting("Llm:TimeoutSegundos", "5");
            builder.UseSetting("LimiteLeitura:PorIpPorHora", porIpPorHora.ToString());
            builder.UseSetting("LimiteLeitura:PorDia", porDia.ToString());
            builder.UseSetting("LimiteLeitura:PdfsPorIpPorHora", "1000"); // os testes deste grupo medem o limite por envio
            builder.UseSetting("LimiteLeitura:ConfiarCabecalhosCloudflare", "true"); // como no Render
        }
    }

    private static readonly byte[] Pdf = File.ReadAllBytes(Path.Combine(Dados.PastaSinteticos(), "pdf", "CTR-001.pdf"));

    private static async Task<(HttpStatusCode Status, JsonNode? Corpo)> EnviarContrato(HttpClient http)
    {
        using var form = new MultipartFormDataContent();
        var parte = new ByteArrayContent(Pdf);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(parte, "arquivo", "meu-contrato.pdf");
        var r = await http.PostAsync("/api/extrair", form);
        var texto = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, texto.Length == 0 ? null : JsonNode.Parse(texto));
    }

    [Fact]
    public async Task Passou_do_limite_por_ip_responde_429_com_mensagem_para_a_tela()
    {
        using var f = new FabricaLlm(porIpPorHora: 2, porDia: 100);
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http)).Status);
        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http)).Status);
        var (status, corpo) = await EnviarContrato(http);

        Assert.Equal(HttpStatusCode.TooManyRequests, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemPorIp, corpo!["erro"]!.GetValue<string>());
    }

    private static async Task<HttpStatusCode> EnviarComo(HttpClient http, string? cfIp, string xff)
    {
        http.DefaultRequestHeaders.Remove("CF-Connecting-IP");
        http.DefaultRequestHeaders.Remove("X-Forwarded-For");
        if (cfIp is not null) http.DefaultRequestHeaders.Add("CF-Connecting-IP", cfIp);
        http.DefaultRequestHeaders.Add("X-Forwarded-For", xff);
        return (await EnviarContrato(http)).Status;
    }

    [Fact]
    public async Task No_render_o_limite_usa_o_ip_do_cloudflare_e_nao_o_ultimo_proxy()
    {
        // Como no Render: a última entrada do X-Forwarded-For muda a cada requisição; o CF-Connecting-IP é o do usuário.
        using var f = new FabricaLlm(porIpPorHora: 2, porDia: 100);
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await EnviarComo(http, "200.1.1.1", "200.1.1.1, 10.0.0.1"));
        Assert.Equal(HttpStatusCode.OK, await EnviarComo(http, "200.1.1.1", "200.1.1.1, 10.0.0.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await EnviarComo(http, "200.1.1.1", "200.1.1.1, 10.0.0.3"));
        // Outro usuário tem a própria cota
        Assert.Equal(HttpStatusCode.OK, await EnviarComo(http, "200.2.2.2", "200.2.2.2, 10.0.0.4"));
    }

    [Fact]
    public async Task Sem_cloudflare_vale_o_ip_da_conexao()
    {
        using var f = new FabricaLlm(porIpPorHora: 1, porDia: 100);
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await EnviarComo(http, null, "10.0.0.9"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await EnviarComo(http, "nao-e-ip", "10.0.0.9"));
    }

    [Fact]
    public async Task Passou_do_teto_diario_responde_429_com_a_mensagem_do_dia()
    {
        using var f = new FabricaLlm(porIpPorHora: 100, porDia: 1);
        var http = f.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await EnviarContrato(http)).Status);
        var (status, corpo) = await EnviarContrato(http);

        Assert.Equal(HttpStatusCode.TooManyRequests, status);
        Assert.Equal(OpcoesLimiteLeitura.MensagemPorDia, corpo!["erro"]!.GetValue<string>());
    }

    [Fact]
    public async Task Falha_do_llm_vira_aviso_e_nao_500()
    {
        using var f = new FabricaLlm(porIpPorHora: 10, porDia: 10);
        var (status, corpo) = await EnviarContrato(f.CreateClient());

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Null(corpo!["contrato"]);
        Assert.Contains(corpo["avisos"]!.AsArray(), a => a!.GetValue<string>().Contains("Não foi possível ler o contrato agora"));
    }

    [Fact]
    public async Task Modo_gabarito_nao_tem_limite()
    {
        using var f = new FabricaLlm(porIpPorHora: 1, porDia: 1, modo: "gabarito");
        var http = f.CreateClient();

        for (var i = 0; i < 5; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await EnviarContrato(http)).Status);
    }

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = agora;
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    [Fact]
    public void Cota_diaria_conta_cada_pdf_e_zera_na_virada_do_dia()
    {
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 11, 29, 23, 0, 0, TimeSpan.Zero));
        var cota = new CotaDiariaLeitura(new OpcoesLimiteLeitura { PorDia = 5 }, relogio);

        Assert.True(cota.TentarConsumir(3));
        Assert.False(cota.TentarConsumir(3)); // 6 > 5: nada é reservado
        Assert.True(cota.TentarConsumir(2));
        Assert.False(cota.TentarConsumir(1));

        relogio.Agora = relogio.Agora.AddHours(2); // dia seguinte (UTC)
        Assert.True(cota.TentarConsumir(5));
    }
}
