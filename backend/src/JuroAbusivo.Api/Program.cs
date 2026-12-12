using System.Threading.RateLimiting;
using JuroAbusivo.Api;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Analise;
using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Saidas;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;
using JuroAbusivo.Mercado;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var raiz = builder.Environment.ContentRootPath;
string Caminho(string? relativo) => Path.GetFullPath(Path.Combine(raiz, relativo ?? "."));

// ---------- Configuração ----------
var opMercado = cfg.GetSection("Mercado").Get<OpcoesMercado>() ?? new OpcoesMercado();
var opLlm = cfg.GetSection("Llm").Get<OpcoesLlm>() ?? new OpcoesLlm();
var regras = cfg.GetSection("Regras").Get<ParametrosRegras>() ?? new ParametrosRegras();
var regrasDesenrola = cfg.GetSection("Desenrola").Get<RegrasDesenrola>() ?? new RegrasDesenrola();
var parametrosCartao = cfg.GetSection("Cartao").Get<ParametrosCartao>() ?? new ParametrosCartao();
var regrasSuperendividamento = cfg.GetSection("Superendividamento").Get<RegrasSuperendividamento>() ?? new RegrasSuperendividamento();
var pastaSinteticos = Caminho(cfg["PastaSinteticos"] ?? "../../../dados/sinteticos");
var modoExtracao = cfg["Extracao:Modo"] ?? "gabarito"; // "gabarito" (dev) | "llm"

builder.Services.ConfigureHttpJsonOptions(o =>
{
    var padrao = Json.Opcoes;
    o.SerializerOptions.PropertyNamingPolicy = padrao.PropertyNamingPolicy;
    foreach (var c in padrao.Converters) o.SerializerOptions.Converters.Add(c);
});
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(cfg.GetSection("Cors:Origens").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddProblemDetails();

// ---------- Limite de leitura com IA (só no modo llm: cada PDF gasta da chave e a URL é pública) ----------
var lerComIa = modoExtracao == "llm";
var opLimite = cfg.GetSection("LimiteLeitura").Get<OpcoesLimiteLeitura>() ?? new OpcoesLimiteLeitura();
builder.Services.AddSingleton(new CotaDiariaLeitura(opLimite));
// O Render (e qualquer proxy) fica na frente: o IP do usuário vem no X-Forwarded-For. ForwardLimit = 1 (padrão) usa só
// a entrada que o proxy acrescentou, então o cliente não escapa do limite inventando o cabeçalho.
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, ct) => new ValueTask(ctx.HttpContext.Response.WriteAsJsonAsync(new { erro = OpcoesLimiteLeitura.MensagemPorIp }, ct));
    o.AddPolicy(OpcoesLimiteLeitura.Politica, http => RateLimitPartition.GetFixedWindowLimiter(
        IpDoCliente.Chave(http),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = opLimite.PorIpPorHora, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
});

// ---------- Mercado: cache → SGS/Olinda → semente ----------
builder.Services.AddHttpClient("bcb", c => c.Timeout = TimeSpan.FromSeconds(opMercado.TimeoutSegundos));
builder.Services.AddSingleton(_ => new FonteSemente(Caminho(opMercado.ArquivoSemente),
    opMercado.ArquivoRankingSemente is null ? null : Caminho(opMercado.ArquivoRankingSemente)));
builder.Services.AddSingleton<IFonteTaxasMercado>(sp =>
{
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("bcb");
    var fontes = new List<IFonteTaxasMercado>();
    if (opMercado.UsarApisBcb)
    {
        fontes.Add(new FonteSgs(http, opMercado));
        fontes.Add(new FonteOlinda(http, opMercado));
    }
    fontes.Add(sp.GetRequiredService<FonteSemente>());
    return new FonteComFallback(fontes, Caminho(opMercado.PastaCache),
        TimeSpan.FromMinutes(opMercado.MinutosSemReconsultarVazio), TimeSpan.FromMinutes(opMercado.MinutosSemReconsultarFalha));
});
builder.Services.AddSingleton(sp => new MapaDoJuro(sp.GetRequiredService<IFonteTaxasMercado>(),
    sp.GetRequiredService<FonteSemente>(), Caminho(opMercado.ArquivoReclamacoes)));
if (opMercado.UsarApisBcb && opMercado.AquecerAoIniciar) builder.Services.AddHostedService<AquecimentoMercado>();
builder.Services.AddSingleton(sp => new AnalisadorContrato(sp.GetRequiredService<IFonteTaxasMercado>(), regras));
builder.Services.AddSingleton(new AnalisadorCartao(parametrosCartao));

// ---------- Extração ----------
builder.Services.AddHttpClient("llm", c => c.Timeout = TimeSpan.FromSeconds(opLlm.TimeoutSegundos));
builder.Services.AddSingleton<IExtratorContrato>(sp => modoExtracao == "llm"
    ? new ExtratorContratoLlm(new ExtratorTextoPdfPig(),
        ClienteLlm.Criar(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), opLlm))
    : new ExtratorGabarito(Path.Combine(pastaSinteticos, "gabarito")));
builder.Services.AddSingleton<IExtratorFaturas>(sp => modoExtracao == "llm"
    ? new ExtratorFaturasLlm(new ExtratorTextoPdfPig(),
        ClienteLlm.Criar(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), opLlm))
    : new ExtratorFaturasGabarito(Path.Combine(pastaSinteticos, "faturas", "gabarito")));

var app = builder.Build();
app.UseCabecalhosSeguranca(hsts: !app.Environment.IsDevelopment());
app.UseForwardedHeaders();
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
        ctx.Response.Headers["X-Robots-Tag"] = "noindex";
    await next(ctx);
});
app.UseCors();
app.UseRateLimiter();

// Produção: o front compilado (frontend/dist) vai para wwwroot e é servido pela própria API,
// na mesma origem; assim não há CORS nem segunda hospedagem. Em dev, wwwroot não existe e o Vite serve o front.
var servirFront = Directory.Exists(Path.Combine(raiz, "wwwroot"));
var opcoesArquivos = CabecalhosHttp.OpcoesArquivos();
if (servirFront)
{
    app.UseStaticFiles(opcoesArquivos);
}
app.UseExceptionHandler();

// ContratoInvalidoException → 400 com a lista de erros
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (ContratoInvalidoException e)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsJsonAsync(new { titulo = "Contrato inválido", erros = e.Erros });
    }
});

var api = app.MapGroup("/api");

// llm_externo: o texto do PDF sai do servidor para um provedor de IA (a tela avisa e pede consentimento, LGPD).
// Ollama local (localhost) não conta como externo.
var llmExterno = modoExtracao == "llm" && !(Uri.TryCreate(opLlm.BaseUrl, UriKind.Absolute, out var urlLlm) && urlLlm.IsLoopback);
var provedorLlm = modoExtracao != "llm" ? null : opLlm.EhAnthropic ? "Anthropic" : Uri.TryCreate(opLlm.BaseUrl, UriKind.Absolute, out var u) ? u.Host : opLlm.Provedor;
api.MapGet("/saude", () => new
{
    ok = true,
    modo_extracao = modoExtracao,
    usar_apis_bcb = opMercado.UsarApisBcb,
    llm_externo = llmExterno,
    provedor_llm = llmExterno ? provedorLlm : null,
});

// E1 — upload → campos extraídos (o front mostra para o usuário confirmar)
var extrairContrato = api.MapPost("/extrair", async (IFormFile arquivo, IExtratorContrato extrator, CotaDiariaLeitura cota, CancellationToken ct) =>
{
    if (arquivo.Length is 0 or > 15 * 1024 * 1024) return Results.BadRequest(new { erro = "Envie um PDF de até 15 MB." });
    if (lerComIa && !cota.TentarConsumir(1))
        return Results.Json(new { erro = OpcoesLimiteLeitura.MensagemPorDia }, statusCode: StatusCodes.Status429TooManyRequests);
    await using var s = arquivo.OpenReadStream();
    // LGPD: o arquivo não é gravado em disco; só vive nesta requisição.
    return Results.Ok(await extrator.ExtrairAsync(s, arquivo.FileName, ct));
}).DisableAntiforgery();
if (lerComIa) extrairContrato.RequireRateLimiting(OpcoesLimiteLeitura.Politica);

// E1/E2 — contrato confirmado → raio-x
api.MapPost("/analisar", async (PedidoAnalise p, AnalisadorContrato analisador, CancellationToken ct) =>
    Results.Ok(await analisador.AnalisarAsync(p.Contrato, p.DataReferencia ?? DateOnly.FromDateTime(DateTime.Today), ct)));

// E4 — saídas
api.MapPost("/saidas/portabilidade", async (PedidoAnalise p, AnalisadorContrato analisador, IFonteTaxasMercado mercado, CancellationToken ct) =>
{
    var hoje = p.DataReferencia ?? DateOnly.FromDateTime(DateTime.Today);
    var analise = await analisador.AnalisarAsync(p.Contrato, hoje, ct);
    var ranking = await mercado.TaxasPorInstituicaoAsync(p.Contrato.Modalidade, hoje.Year, hoje.Month, ct);
    return Results.Ok(Portabilidade.Simular(p.Contrato, analise.Calculo.TaxaEfetivaAm, ranking, hoje));
});

api.MapGet("/saidas/desenrola", (DateOnly? hoje) =>
    Desenrola.Situacao(hoje ?? DateOnly.FromDateTime(DateTime.Today), regrasDesenrola));

api.MapPost("/saidas/desenrola", (PedidoDesenrola p) =>
    Results.Ok(Desenrola.Verificar(p.Divida, p.RendaMensal, p.Hoje ?? DateOnly.FromDateTime(DateTime.Today), regrasDesenrola)));

// Mercado. A modalidade chega na query em snake_case ("aquisicao_veiculos"); o binder de query string
// não usa o conversor JSON, por isso o parse é manual.
api.MapGet("/mercado/media", async (string modalidade, int ano, int mes, IFonteTaxasMercado m, CancellationToken ct) =>
    LerModalidade(modalidade) is not { } mod ? ModalidadeInvalida(modalidade)
    : await m.MediaDaModalidadeAsync(mod, ano, mes, ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/mercado/ranking", async (string modalidade, int ano, int mes, IFonteTaxasMercado m, CancellationToken ct) =>
    LerModalidade(modalidade) is not { } mod ? ModalidadeInvalida(modalidade)
    : Results.Ok(await m.TaxasPorInstituicaoAsync(mod, ano, mes, ct)));

api.MapGet("/mapa", async (string modalidade, int ano, int mes, MapaDoJuro mapa, CancellationToken ct) =>
{
    if (LerModalidade(modalidade) is not { } mod) return ModalidadeInvalida(modalidade);
    if (ano is < 1 or > 9998 || mes is < 1 or > 12)
        return Results.BadRequest(new { erro = "Informe ano e mês válidos." });
    return Results.Ok(await mapa.ConsultarAsync(mod, new DateOnly(ano, mes, 1), ct));
});

// Demo — contratos sintéticos prontos para a tela de "experimente"
api.MapGet("/exemplos", () => Directory.GetFiles(Path.Combine(pastaSinteticos, "gabarito"), "CTR-*.json")
    .Select(Path.GetFileNameWithoutExtension).Order());

api.MapGet("/exemplos/{id}", (string id) =>
{
    var arq = Path.Combine(pastaSinteticos, "gabarito", Path.GetFileName(id) + ".json");
    return File.Exists(arq) ? Results.Ok(Gabarito.Carregar(File.ReadAllText(arq)).Contrato) : Results.NotFound();
});

// E4 — plano de pagamento da Lei 14.181 (superendividamento)
api.MapPost("/superendividamento/plano", (PedidoPlano p) =>
    Superendividamento.Validar(p, regrasSuperendividamento) is { Count: > 0 } erros
        ? Results.BadRequest(new { titulo = "Dados do plano inválidos", erros })
        : Results.Ok(Superendividamento.Montar(p, regrasSuperendividamento)));

// E4 — documento pronto (SAC, Ouvidoria, Consumidor.gov.br, Procon). O PDF sai do navegador (window.print).
api.MapPost("/documentos", (PedidoDocumento p) =>
    Documentos.Validar(p) is { Count: > 0 } erros
        ? Results.BadRequest(new { titulo = "Não foi possível gerar o documento", erros })
        : Results.Ok(Documentos.Gerar(p)));

// E3 — cartão de crédito
api.MapGet("/cartao/exemplos", () =>
{
    var pasta = Path.Combine(pastaSinteticos, "faturas", "gabarito");
    return Directory.Exists(pasta) ? Results.Ok(GabaritoCartao.CarregarPasta(pasta).Select(c => c.Conjunto)) : Results.Ok(Array.Empty<ConjuntoFaturas>());
});

// Upload de faturas (campo "arquivos", um PDF por fatura) → faturas extraídas para o usuário conferir.
var extrairFaturas = api.MapPost("/cartao/extrair", async (HttpRequest req, IExtratorFaturas extrator, CotaDiariaLeitura cota, CancellationToken ct) =>
{
    const int MaxArquivos = 24;
    const long MaxBytes = 15 * 1024 * 1024;
    if (!req.HasFormContentType) return Results.BadRequest(new { erro = "Envie as faturas em PDF como multipart/form-data, no campo \"arquivos\"." });
    var arquivos = (await req.ReadFormAsync(ct)).Files;
    if (arquivos.Count == 0) return Results.BadRequest(new { erro = "Envie pelo menos uma fatura em PDF, no campo \"arquivos\"." });
    if (arquivos.Count > MaxArquivos) return Results.BadRequest(new { erro = $"Envie no máximo {MaxArquivos} faturas por vez." });
    if (arquivos.FirstOrDefault(a => a.Length is 0 or > MaxBytes) is { } ruim)
        return Results.BadRequest(new { erro = $"{ruim.FileName}: cada fatura precisa ser um PDF de até 15 MB." });
    if (lerComIa && !cota.TentarConsumir(arquivos.Count))
        return Results.Json(new { erro = OpcoesLimiteLeitura.MensagemPorDia }, statusCode: StatusCodes.Status429TooManyRequests);

    // LGPD: os arquivos não são gravados em disco; só vivem nesta requisição.
    var lidos = new List<ArquivoFatura>();
    foreach (var a in arquivos)
    {
        using var ms = new MemoryStream();
        await a.CopyToAsync(ms, ct);
        lidos.Add(new ArquivoFatura(a.FileName, ms.ToArray()));
    }

    var r = await extrator.ExtrairAsync(lidos, ct);
    return r.Faturas.Count == 0
        ? Results.UnprocessableEntity(new { titulo = "Nenhuma fatura lida", erros = r.Avisos })
        : Results.Ok(r);
}).DisableAntiforgery();
if (lerComIa) extrairFaturas.RequireRateLimiting(OpcoesLimiteLeitura.Politica);

api.MapPost("/cartao/analisar", (PedidoAnaliseCartao p, AnalisadorCartao analisador) =>
    ErrosFaturas(p) is { Count: > 0 } erros
        ? Results.BadRequest(new { titulo = "Faturas inválidas", erros })
        : Results.Ok(analisador.Analisar(p.Emissor, p.Faturas)));

// E5 — detector de golpe
// Só regras determinísticas (sem LLM): a mensagem não sai do servidor.
api.MapPost("/golpe/analisar", (PedidoAnaliseGolpe p) =>
    string.IsNullOrWhiteSpace(p.Mensagem)
        ? Results.BadRequest(new { erro = "Informe a mensagem que você recebeu." })
        : p.Mensagem.Length > 10_000
            ? Results.BadRequest(new { erro = "A mensagem é longa demais. Cole só o trecho recebido, até 10 mil caracteres." })
            : Results.Ok(AnalisadorGolpe.Analisar(p.Mensagem, regrasDesenrola.PrazoAdesao)));

api.MapFallback(() => Results.NotFound(new { erro = "Rota da API não encontrada." }));
if (servirFront)
{
    // Cada rota do BrowserRouter tem seu próprio HTML gerado pelo build do front.
    var pasta = app.Environment.WebRootPath;
    string[] metodos = ["GET", "HEAD"];
    foreach (var arquivo in Directory.EnumerateFiles(pasta, "*.html", SearchOption.AllDirectories))
    {
        var caminho = "/" + Path.GetRelativePath(pasta, arquivo).Replace('\\', '/');
        if (caminho == "/404.html") continue;
        var rota = caminho == "/index.html" ? "/" : caminho[..^5];
        app.MapMethods(rota, metodos, (HttpResponse resposta) =>
        {
            resposta.Headers.CacheControl = CabecalhosHttp.CacheIndex;
            return Results.File(arquivo, "text/html; charset=utf-8");
        });
        app.MapMethods(caminho, metodos, (HttpRequest req) =>
            Results.Redirect(rota + req.QueryString, permanent: true));
    }

    app.MapFallback(async ctx =>
    {
        ctx.Response.Headers.CacheControl = CabecalhosHttp.CacheIndex;
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.SendFileAsync(Path.Combine(pasta, "404.html"));
    });
}

app.Run();

static List<string> ErrosFaturas(PedidoAnaliseCartao p)
{
    var erros = new List<string>();
    if (p.Faturas is not { Count: > 0 }) return ["Envie pelo menos uma fatura."];
    foreach (var f in p.Faturas)
        if (f.Mes is not { Length: 7 } m || m[4] != '-' || !int.TryParse(m[..4], out _) || !int.TryParse(m[5..], out var mes) || mes is < 1 or > 12)
            erros.Add($"Mês inválido: \"{f.Mes}\". Use AAAA-MM.");
    foreach (var g in p.Faturas.GroupBy(f => f.Mes).Where(g => g.Count() > 1))
        erros.Add($"Há {g.Count()} faturas para o mês {g.Key}.");
    return erros;
}

static Modalidade? LerModalidade(string valor)
{
    var pascal = string.Concat(valor.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    return Enum.TryParse<Modalidade>(pascal, ignoreCase: true, out var m) && Enum.IsDefined(m) ? m : null;
}

static IResult ModalidadeInvalida(string valor) =>
    Results.BadRequest(new { erro = $"Modalidade desconhecida: {valor}. Use, por exemplo, aquisicao_veiculos." });

public sealed record PedidoAnalise(ContratoExtraido Contrato, DateOnly? DataReferencia);
public sealed record PedidoDesenrola(DividaParaDesenrola Divida, double RendaMensal, DateOnly? Hoje);
public sealed record PedidoAnaliseGolpe(string? Mensagem);

public partial class Program; // para testes de integração (WebApplicationFactory)
