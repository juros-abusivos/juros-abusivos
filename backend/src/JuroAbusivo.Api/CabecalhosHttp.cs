using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace JuroAbusivo.Api;

/// <summary>
/// Cabeçalhos de segurança em todas as respostas e cache dos arquivos do front.
/// </summary>
public static class CabecalhosHttp
{
    /// <summary>
    /// O front compilado não tem script inline: só &lt;script src="/assets/..."&gt;. O React usa style={{...}},
    /// que vira atributo style, por isso o 'unsafe-inline' só em style-src. JSON-LD (&lt;script type="application/ld+json"&gt;)
    /// não é executado e não precisa de exceção. Links para planalto.gov.br, bcb.gov.br etc. são navegação: a CSP não os afeta.
    /// </summary>
    public const string Csp =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

    /// <summary>Arquivos em /assets/ têm hash no nome: um deploy novo gera nomes novos.</summary>
    public const string CacheAssets = "public, max-age=31536000, immutable";

    /// <summary>O index.html aponta para os /assets/ do deploy atual: revalida sempre para o deploy novo aparecer na hora.</summary>
    public const string CacheIndex = "no-cache";

    /// <summary>favicon.svg, robots.txt e outros de public/: nomes fixos, cache curto.</summary>
    public const string CacheOutros = "public, max-age=3600";

    /// <summary>Registra os cabeçalhos de segurança. Chamar antes de qualquer middleware que responda.</summary>
    public static IApplicationBuilder UseCabecalhosSeguranca(this IApplicationBuilder app, bool hsts) =>
        app.Use(async (ctx, next) =>
        {
            // OnStarting: vale também para respostas montadas depois (arquivos, fallback, erros tratados).
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h[HeaderNames.XContentTypeOptions] = "nosniff";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h[HeaderNames.XFrameOptions] = "DENY";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
                h[HeaderNames.ContentSecurityPolicy] = Csp;
                // O TLS termina no Cloudflare; o navegador só vê HTTPS. Sem preload: é difícil de desfazer.
                if (hsts) h[HeaderNames.StrictTransportSecurity] = "max-age=31536000";
                return Task.CompletedTask;
            });
            await next(ctx);
        });

    /// <summary>Opções do UseStaticFiles e do MapFallbackToFile, para o index.html do fallback ter o mesmo cache.</summary>
    public static StaticFileOptions OpcoesArquivos() => new()
    {
        OnPrepareResponse = ctx =>
        {
            var caminho = ctx.Context.Request.Path;
            ctx.Context.Response.Headers[HeaderNames.CacheControl] =
                caminho.StartsWithSegments("/assets") ? CacheAssets
                : ctx.File.Name.Equals("index.html", StringComparison.OrdinalIgnoreCase) ? CacheIndex
                : CacheOutros;
        },
    };
}
