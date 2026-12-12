using JuroAbusivo.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JuroAbusivo.Testes;

/// <summary>
/// Sobe a API servindo um front falso (wwwroot temporário), como em produção, onde o Dockerfile copia o frontend/dist.
/// </summary>
public sealed class FabricaApiComFront : WebApplicationFactory<Program>
{
    public string Raiz { get; } = Path.Combine(Path.GetTempPath(), "juro-abusivo-front-" + Guid.NewGuid().ToString("N"));

    public FabricaApiComFront()
    {
        var www = Path.Combine(Raiz, "wwwroot");
        Directory.CreateDirectory(Path.Combine(www, "assets"));
        Directory.CreateDirectory(Path.Combine(www, "contrato"));
        foreach (var pagina in new[] { "index", "mapa", "contrato/resultado", "404" })
            File.WriteAllText(Path.Combine(www, pagina + ".html"), $"<!doctype html><div id=\"root\">{pagina}</div>");
        File.WriteAllText(Path.Combine(www, "assets", "index-abc123.js"), "console.log(1)");
        File.WriteAllText(Path.Combine(www, "favicon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(Raiz);
        builder.UseSetting("Mercado:UsarApisBcb", "false");
        builder.UseSetting("Mercado:PastaCache", Path.Combine(Raiz, "cache"));
        builder.UseSetting("Extracao:Modo", "gabarito");
        builder.UseSetting("PastaSinteticos", Dados.PastaSinteticos());
        builder.UseSetting("Mercado:ArquivoSemente", Path.Combine(Dados.PastaSinteticos(), "referencias_mercado.json"));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(Raiz, recursive: true); } catch (IOException) { }
    }
}

public class CabecalhosTests(FabricaApiComFront fabrica) : IClassFixture<FabricaApiComFront>
{
    private readonly HttpClient _http = fabrica.CreateClient();

    private static string? Cabecalho(HttpResponseMessage r, string nome) =>
        r.Headers.TryGetValues(nome, out var v) ? string.Join(", ", v)
        : r.Content.Headers.TryGetValues(nome, out var c) ? string.Join(", ", c)
        : null;

    [Theory]
    [InlineData("/")]
    [InlineData("/mapa")]
    [InlineData("/api/saude")]
    [InlineData("/assets/index-abc123.js")]
    [InlineData("/api/nao-existe")]
    public async Task Toda_resposta_traz_os_cabecalhos_de_seguranca(string rota)
    {
        var r = await _http.GetAsync(rota);

        Assert.Equal("nosniff", Cabecalho(r, "X-Content-Type-Options"));
        Assert.Equal("strict-origin-when-cross-origin", Cabecalho(r, "Referrer-Policy"));
        Assert.Equal("DENY", Cabecalho(r, "X-Frame-Options"));
        Assert.Equal("camera=(), microphone=(), geolocation=()", Cabecalho(r, "Permissions-Policy"));
        Assert.Equal(CabecalhosHttp.Csp, Cabecalho(r, "Content-Security-Policy"));
    }

    [Fact]
    public async Task Csp_nao_libera_script_inline_nem_moldura()
    {
        Assert.Contains("script-src 'self';", CabecalhosHttp.Csp);
        Assert.Contains("frame-ancestors 'none'", CabecalhosHttp.Csp);
        var r = await _http.GetAsync("/api/saude");
        Assert.Contains("\"ok\":true", await r.Content.ReadAsStringAsync()); // o JSON continua igual
    }

    [Fact]
    public async Task Hsts_so_fora_de_desenvolvimento()
    {
        var dev = await _http.GetAsync("/api/saude");
        Assert.Null(Cabecalho(dev, "Strict-Transport-Security"));

        using var producao = fabrica.WithWebHostBuilder(b => b.UseEnvironment("Production")).CreateClient();
        var r = await producao.GetAsync("/api/saude");
        Assert.Equal("max-age=31536000", Cabecalho(r, "Strict-Transport-Security"));
    }

    [Fact]
    public async Task Arquivo_com_hash_fica_em_cache_por_um_ano()
    {
        var r = await _http.GetAsync("/assets/index-abc123.js");
        Assert.Equal(CabecalhosHttp.CacheAssets, Cabecalho(r, "Cache-Control"));
    }

    [Theory]
    [InlineData("/", "index")]
    [InlineData("/index.html", "index")]
    [InlineData("/mapa", "mapa")]
    [InlineData("/contrato/resultado", "contrato/resultado")]
    public async Task Html_da_rota_sempre_revalida(string rota, string pagina)
    {
        var r = await _http.GetAsync(rota);
        r.EnsureSuccessStatusCode();
        Assert.Contains($"id=\"root\">{pagina}</div>", await r.Content.ReadAsStringAsync());
        Assert.Equal(CabecalhosHttp.CacheIndex, Cabecalho(r, "Cache-Control"));
    }

    [Fact]
    public async Task Rota_inexistente_revalida_e_retorna_404()
    {
        var r = await _http.GetAsync("/nao-existe");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, r.StatusCode);
        Assert.Contains("id=\"root\">404</div>", await r.Content.ReadAsStringAsync());
        Assert.Equal(CabecalhosHttp.CacheIndex, Cabecalho(r, "Cache-Control"));
    }

    [Fact]
    public async Task Outros_arquivos_do_front_tem_cache_curto()
    {
        var r = await _http.GetAsync("/favicon.svg");
        Assert.Equal(CabecalhosHttp.CacheOutros, Cabecalho(r, "Cache-Control"));
    }
}
