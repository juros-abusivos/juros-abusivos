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
builder.Services.AddSingleton(new LimitePdfsPorIp(opLimite));
var confiarCloudflare = opLimite.ConfiaNoCloudflare();
var esperaLeitura = TimeSpan.FromSeconds(opLimite.EsperaLeituraSegundos);
var limitesContrato = new LimitesPdf(opLimite.PaginasContrato, opLimite.PaginasEscaneado, opLimite.PaginasPorLeituraEscaneada);
var limitesFatura = new LimitesPdf(opLimite.PaginasFatura, Math.Min(opLimite.PaginasFatura, opLimite.PaginasEscaneado), opLimite.PaginasPorLeituraEscaneada);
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
        IpDoCliente.Chave(http, confiarCloudflare),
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
builder.Services.AddSingleton<IExtratorTextoPdf>(new ExtratorTextoPdfPig());
// A falha do provedor (status e corpo da resposta) vai para o log; a tela só recebe uma mensagem genérica.
static Action<Exception> RegistrarFalhaLlm(IServiceProvider sp, string oQue)
{
    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("JuroAbusivo.Extracao");
    return e => log.LogWarning(e, "Falha ao ler {OQue} com o LLM", oQue);
}
builder.Services.AddSingleton<IExtratorContrato>(sp => modoExtracao == "llm"
    ? new ExtratorContratoLlm(sp.GetRequiredService<IExtratorTextoPdf>(),
        ClienteLlm.Criar(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), opLlm))
    { RegistrarFalha = RegistrarFalhaLlm(sp, "contrato") }
    : new ExtratorGabarito(Path.Combine(pastaSinteticos, "gabarito")));
builder.Services.AddSingleton<IExtratorFaturas>(sp => modoExtracao == "llm"
    ? new ExtratorFaturasLlm(sp.GetRequiredService<IExtratorTextoPdf>(),
        ClienteLlm.Criar(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), opLlm))
    { RegistrarFalha = RegistrarFalhaLlm(sp, "fatura") }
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

// ContratoInvalidoException → 400 com a lista de erros; fila de leitura de PDF cheia → 503
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (ContratoInvalidoException e)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsJsonAsync(new { titulo = "Contrato inválido", erros = e.Erros });
    }
    catch (FilaLeituraPdfCheiaException)
    {
        ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await ctx.Response.WriteAsJsonAsync(new { erro = OpcoesLimiteLeitura.MensagemFilaCheia });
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

// Upload com IA externa: o texto sai do servidor, então a API exige o aceite marcado na tela (LGPD), não só o front.
bool SemConsentimento(HttpRequest req) =>
    llmExterno && !string.Equals(req.Form["consentimento"].ToString(), "true", StringComparison.OrdinalIgnoreCase);

IResult Limite(string erro) => Results.Json(new { erro }, statusCode: StatusCodes.Status429TooManyRequests);

// E1 — upload → campos extraídos (o front mostra para o usuário confirmar)
var extrairContrato = api.MapPost("/extrair", async (IFormFile arquivo, HttpContext http, IExtratorContrato extrator, IExtratorTextoPdf leitor,
    LimitePdfsPorIp limitePdfs, CotaDiariaLeitura cota, CancellationToken ct) =>
{
    if (arquivo.Length is 0 or > 15 * 1024 * 1024) return Results.BadRequest(new { erro = "Envie um PDF de até 15 MB." });
    // LGPD: o arquivo não é gravado em disco; só vive nesta requisição.
    if (!lerComIa)
    {
        await using var s = arquivo.OpenReadStream();
        return Results.Ok(await extrator.ExtrairAsync(s, arquivo.FileName, ct));
    }

    if (SemConsentimento(http.Request)) return Results.BadRequest(new { erro = OpcoesLimiteLeitura.MensagemSemConsentimento });
    using var ms = new MemoryStream();
    await arquivo.CopyToAsync(ms, ct);
    var bytes = ms.ToArray();

    // Valida antes de gastar: arquivo que não é PDF, ou com páginas demais, não consome limite nem cota.
    var pdf = await ValidadorPdf.ValidarAsync(leitor, bytes, limitesContrato, "do contrato", esperaLeitura, ct);
    if (!pdf.Valido) return Results.BadRequest(new { erro = pdf.Erro });
    if (!limitePdfs.TentarConsumir(IpDoCliente.Chave(http, confiarCloudflare), 1)) return Limite(OpcoesLimiteLeitura.MensagemPorIp);
    if (!cota.TentarConsumir(pdf.Peso)) return Limite(OpcoesLimiteLeitura.MensagemPorDia);

    // O texto já lido na validação vai direto para a extração: o PDF não é lido duas vezes.
    return Results.Ok(extrator is ExtratorContratoLlm llm
        ? (await llm.ExtrairDeBytesAsync(bytes, pdf.Texto, ct)).Resultado
        : await extrator.ExtrairAsync(new MemoryStream(bytes), arquivo.FileName, ct));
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
    : !AnoMesValidos(ano, mes) ? AnoMesInvalidos()
    : await m.MediaDaModalidadeAsync(mod, ano, mes, ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/mercado/ranking", async (string modalidade, int ano, int mes, IFonteTaxasMercado m, CancellationToken ct) =>
    LerModalidade(modalidade) is not { } mod ? ModalidadeInvalida(modalidade)
    : !AnoMesValidos(ano, mes) ? AnoMesInvalidos()
    : Results.Ok(await m.TaxasPorInstituicaoAsync(mod, ano, mes, ct)));

api.MapGet("/mapa", async (string modalidade, int ano, int mes, MapaDoJuro mapa, CancellationToken ct) =>
{
    if (LerModalidade(modalidade) is not { } mod) return ModalidadeInvalida(modalidade);
    if (!AnoMesValidos(ano, mes)) return AnoMesInvalidos();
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
var extrairFaturas = api.MapPost("/cartao/extrair", async (HttpRequest req, IExtratorFaturas extrator, IExtratorTextoPdf leitor,
    LimitePdfsPorIp limitePdfs, CotaDiariaLeitura cota, CancellationToken ct) =>
{
    const int MaxArquivos = 24;
    const long MaxBytes = 15 * 1024 * 1024;
    if (!req.HasFormContentType) return Results.BadRequest(new { erro = "Envie as faturas em PDF como multipart/form-data, no campo \"arquivos\"." });
    var arquivos = (await req.ReadFormAsync(ct)).Files;
    if (arquivos.Count == 0) return Results.BadRequest(new { erro = "Envie pelo menos uma fatura em PDF, no campo \"arquivos\"." });
    if (arquivos.Count > MaxArquivos) return Results.BadRequest(new { erro = $"Envie no máximo {MaxArquivos} faturas por vez." });
    if (arquivos.FirstOrDefault(a => a.Length is 0 or > MaxBytes) is { } ruim)
        return Results.BadRequest(new { erro = $"{ruim.FileName}: cada fatura precisa ser um PDF de até 15 MB." });
    if (lerComIa && SemConsentimento(req)) return Results.BadRequest(new { erro = OpcoesLimiteLeitura.MensagemSemConsentimento });

    // LGPD: os arquivos não são gravados em disco; só vivem nesta requisição.
    var lidos = new List<ArquivoFatura>();
    var peso = 0;
    foreach (var a in arquivos)
    {
        using var ms = new MemoryStream();
        await a.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (!lerComIa)
        {
            lidos.Add(new ArquivoFatura(a.FileName, bytes));
            continue;
        }
        // Valida todas antes de gastar: um arquivo ruim recusa o lote sem consumir limite nem cota.
        var pdf = await ValidadorPdf.ValidarAsync(leitor, bytes, limitesFatura, "da fatura", esperaLeitura, ct);
        if (!pdf.Valido) return Results.BadRequest(new { erro = $"{a.FileName}: {pdf.Erro}" });
        peso += pdf.Peso;
        lidos.Add(new ArquivoFatura(a.FileName, bytes, pdf.Texto));
    }
    if (lerComIa && !limitePdfs.TentarConsumir(IpDoCliente.Chave(req.HttpContext, confiarCloudflare), arquivos.Count))
        return Limite(OpcoesLimiteLeitura.MensagemPorIp);
    if (lerComIa && !cota.TentarConsumir(peso)) return Limite(OpcoesLimiteLeitura.MensagemPorDia);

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
    const int MaxFaturas = 36;
    var erros = new List<string>();
    if (p.Faturas is not { Count: > 0 }) return ["Envie pelo menos uma fatura."];
    if (p.Faturas.Count > MaxFaturas) return [$"Envie no máximo {MaxFaturas} faturas."];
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

// De 1990 até dois anos à frente, como as datas do contrato (AnalisadorContrato). Fora disso, new DateOnly dava 500.
static bool AnoMesValidos(int ano, int mes) =>
    mes is >= 1 and <= 12 && ano >= AnalisadorContrato.DataMinima.Year && ano <= DateTime.Today.Year + AnalisadorContrato.AnosAFrente;

static IResult AnoMesInvalidos() => Results.BadRequest(new { erro = "Informe ano e mês válidos." });

static IResult ModalidadeInvalida(string valor) =>
    Results.BadRequest(new { erro = $"Modalidade desconhecida: {valor}. Use, por exemplo, aquisicao_veiculos." });

public sealed record PedidoAnalise(ContratoExtraido Contrato, DateOnly? DataReferencia);
public sealed record PedidoDesenrola(DividaParaDesenrola Divida, double RendaMensal, DateOnly? Hoje);
public sealed record PedidoAnaliseGolpe(string? Mensagem);

public partial class Program; // para testes de integração (WebApplicationFactory)
