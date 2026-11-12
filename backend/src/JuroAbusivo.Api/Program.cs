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

// ---------- Mercado: cache → SGS/Olinda → semente ----------
builder.Services.AddHttpClient("bcb", c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IFonteTaxasMercado>(sp =>
{
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("bcb");
    var fontes = new List<IFonteTaxasMercado>();
    if (opMercado.UsarApisBcb)
    {
        fontes.Add(new FonteSgs(http, opMercado));
        fontes.Add(new FonteOlinda(http, opMercado));
    }
    fontes.Add(new FonteSemente(Caminho(opMercado.ArquivoSemente),
        opMercado.ArquivoRankingSemente is null ? null : Caminho(opMercado.ArquivoRankingSemente)));
    return new FonteComFallback(fontes, Caminho(opMercado.PastaCache));
});
builder.Services.AddSingleton(sp => new AnalisadorContrato(sp.GetRequiredService<IFonteTaxasMercado>(), regras));

// ---------- Extração ----------
builder.Services.AddHttpClient("llm", c => c.Timeout = TimeSpan.FromSeconds(opLlm.TimeoutSegundos));
builder.Services.AddSingleton<IExtratorContrato>(sp => modoExtracao == "llm"
    ? new ExtratorContratoLlm(new ExtratorTextoPdfPig(),
        new ClienteLlmOpenAiCompativel(sp.GetRequiredService<IHttpClientFactory>().CreateClient("llm"), opLlm))
    : new ExtratorGabarito(Path.Combine(pastaSinteticos, "gabarito")));

var app = builder.Build();
app.UseCors();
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

api.MapGet("/saude", () => new { ok = true, modo_extracao = modoExtracao, usar_apis_bcb = opMercado.UsarApisBcb });

// E1 — upload → campos extraídos (o front mostra para o usuário confirmar)
api.MapPost("/extrair", async (IFormFile arquivo, IExtratorContrato extrator, CancellationToken ct) =>
{
    if (arquivo.Length is 0 or > 15 * 1024 * 1024) return Results.BadRequest(new { erro = "Envie um PDF de até 15 MB." });
    await using var s = arquivo.OpenReadStream();
    // LGPD: o arquivo não é gravado em disco; só vive nesta requisição.
    return Results.Ok(await extrator.ExtrairAsync(s, arquivo.FileName, ct));
}).DisableAntiforgery();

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

api.MapPost("/saidas/desenrola", (PedidoDesenrola p) =>
    Results.Ok(Desenrola.Verificar(p.Divida, p.RendaMensal, p.Hoje ?? DateOnly.FromDateTime(DateTime.Today), regrasDesenrola)));

// Mercado
api.MapGet("/mercado/media", async (Modalidade modalidade, int ano, int mes, IFonteTaxasMercado m, CancellationToken ct) =>
    await m.MediaDaModalidadeAsync(modalidade, ano, mes, ct) is { } r ? Results.Ok(r) : Results.NotFound());

api.MapGet("/mercado/ranking", async (Modalidade modalidade, int ano, int mes, IFonteTaxasMercado m, CancellationToken ct) =>
    Results.Ok(await m.TaxasPorInstituicaoAsync(modalidade, ano, mes, ct)));

// Demo — contratos sintéticos prontos para a tela de "experimente"
api.MapGet("/exemplos", () => Directory.GetFiles(Path.Combine(pastaSinteticos, "gabarito"), "CTR-*.json")
    .Select(Path.GetFileNameWithoutExtension).Order());

api.MapGet("/exemplos/{id}", (string id) =>
{
    var arq = Path.Combine(pastaSinteticos, "gabarito", Path.GetFileName(id) + ".json");
    return File.Exists(arq) ? Results.Ok(Gabarito.Carregar(File.ReadAllText(arq)).Contrato) : Results.NotFound();
});

app.Run();

public sealed record PedidoAnalise(ContratoExtraido Contrato, DateOnly? DataReferencia);
public sealed record PedidoDesenrola(DividaParaDesenrola Divida, double RendaMensal, DateOnly? Hoje);

public partial class Program; // para testes de integração (WebApplicationFactory)
