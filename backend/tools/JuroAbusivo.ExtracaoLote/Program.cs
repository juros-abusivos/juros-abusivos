// Extração em lote: PDF → texto → LLM → contrato, para todos os contratos sintéticos.
//
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --so-texto                # só o texto (sem LLM)
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote                              # Ollama local (padrão)
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --base-url https://generativelanguage.googleapis.com/v1beta/openai/ --modelo gemini-2.5-flash
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm anthropic --paralelo 4          # Claude (claude-haiku-5-5); chave em JURO_LLM_API_KEY
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm anthropic --modelo claude-sonnet-5-5 --esforco low
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --apenas CTR-002,CTR-006 --paralelo 2
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm anthropic --escaneados          # PDFs escaneados, lidos como imagem
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm gabarito             # testa o encanamento sem LLM
//   dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --textos ../dados/extracao/<execucao>/texto   # reaproveita textos
//
// Saída em dados/extracao/<data-hora>/: texto/ (lido do PDF), texto-enviado/ (o que vai ao LLM: higienizado e sem
// dados pessoais), resposta/ (crua do LLM), contrato/ (JSON normalizado), resumo.md e resumo.json.
// A pasta dados/extracao/ fica fora do git.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;

var a = Argumentos.Ler(args);
var dados = a.Valor("dados") ?? AcharPastaDados();
// --escaneados: lê dados/sinteticos/pdf_escaneado e grava CTR-001.json (sem o "_escaneado"), para casar com o gabarito
var escaneados = a.Tem("escaneados");
var pastaPdfs = a.Valor("pdfs") ?? Path.Combine(dados, "sinteticos", escaneados ? "pdf_escaneado" : "pdf");
var pastaTextos = a.Valor("textos");
var execucao = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
var saida = a.Valor("saida") ?? Path.Combine(dados, "extracao", execucao);
var soTexto = a.Tem("so-texto");
var modoLlm = a.Valor("llm") ?? "openai";
var paralelo = int.Parse(a.Valor("paralelo") ?? "1", CultureInfo.InvariantCulture);
var apenas = a.Valor("apenas")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

var anthropic = modoLlm == "anthropic";
string? Env(string nome) => Environment.GetEnvironmentVariable(nome) is { Length: > 0 } v ? v : null;
// Variáveis JURO_LLM_BASE_URL/MODELO valem para o provedor em uso: um modelo "claude-*" não vai para o Ollama e vice-versa.
var modeloEnv = Env("JURO_LLM_MODELO") is { } me && me.StartsWith("claude", StringComparison.OrdinalIgnoreCase) == anthropic ? me : null;
var urlEnv = Env("JURO_LLM_BASE_URL") is { } ue && ue.Contains("anthropic.com", StringComparison.OrdinalIgnoreCase) == anthropic ? ue : null;
var opLlm = new OpcoesLlm
{
    Provedor = anthropic ? "anthropic" : "openai",
    BaseUrl = a.Valor("base-url") ?? urlEnv ?? (anthropic ? OpcoesLlm.UrlAnthropic : new OpcoesLlm().BaseUrl),
    Modelo = a.Valor("modelo") ?? modeloEnv ?? (anthropic ? OpcoesLlm.ModeloAnthropic : new OpcoesLlm().Modelo),
    VariavelChave = a.Valor("chave-env") ?? new OpcoesLlm().VariavelChave,
    TimeoutSegundos = int.Parse(a.Valor("timeout") ?? "300", CultureInfo.InvariantCulture),
    ForcarJson = !a.Tem("sem-json-mode"),
    Esforco = a.Valor("esforco"),
};
if (modoLlm is not ("openai" or "anthropic" or "gabarito"))
{
    Console.Error.WriteLine($"--llm {modoLlm}: use openai, anthropic ou gabarito.");
    return 2;
}

// Entradas: PDFs (padrão) ou textos já extraídos (--textos)
var entradas = (pastaTextos is not null
        ? Directory.GetFiles(pastaTextos, "*.txt")
        : Directory.GetFiles(pastaPdfs, "*.pdf"))
    .Order()
    .Select(f => (Id: IdDoArquivo(f), Caminho: f))
    .Where(e => apenas is null || apenas.Contains(e.Id))
    .ToList();

if (entradas.Count == 0)
{
    Console.Error.WriteLine("Nenhum arquivo encontrado.");
    return 1;
}

foreach (var sub in new[] { "texto", "texto-enviado", "resposta", "contrato" }) Directory.CreateDirectory(Path.Combine(saida, sub));
Console.WriteLine($"{entradas.Count} contrato(s) → {Path.GetFullPath(saida)}");
if (!soTexto) Console.WriteLine(modoLlm == "gabarito" ? "LLM: simulado pelo gabarito (testa o encanamento)" : $"LLM: {opLlm.Modelo} em {opLlm.BaseUrl}");

var textoPdf = new ExtratorTextoPdfPig();
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(opLlm.TimeoutSegundos) };
var clienteReal = modoLlm == "gabarito" ? null : ClienteLlm.Criar(http, opLlm); // um só, para somar os tokens
var linhas = new List<LinhaResumo>();
var trava = new object();
var relogioTotal = Stopwatch.StartNew();

await Parallel.ForEachAsync(entradas, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, paralelo) }, async (e, ct) =>
{
    LinhaResumo linha;
    try
    {
        linha = await Processar(e.Id, e.Caminho, ct);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        linha = new(e.Id, "erro", 0, 0, 0, 0, 0, Detalhar(ex)); // um contrato com problema não derruba o lote
    }
    lock (trava)
    {
        linhas.Add(linha);
        var longa = linha.Mensagem.Length > 160;
        Console.WriteLine($"{linha.Id}  {linha.Status,-10} {linha.Segundos,6:F1}s  {linha.Caracteres,6} chars  ~{linha.TokensEstimados,5} tokens  {(longa ? "" : linha.Mensagem)}");
        if (longa) Console.WriteLine("    " + linha.Mensagem.Replace("\n", "\n    "));
    }
});

linhas = [.. linhas.OrderBy(l => l.Id)];
EscreverResumo(linhas, relogioTotal.Elapsed);
var falhas = linhas.Count(l => l.Status is "erro" or "sem_texto");
Console.WriteLine($"\n{linhas.Count - falhas}/{linhas.Count} ok em {relogioTotal.Elapsed.TotalSeconds:F0}s. Resumo: {Path.Combine(saida, "resumo.md")}");
return falhas == 0 ? 0 : 1;

async Task<LinhaResumo> Processar(string id, string caminho, CancellationToken ct)
{
    var relogio = Stopwatch.StartNew();
    string texto;
    byte[]? bytesPdf = null;
    try
    {
        if (pastaTextos is not null) texto = await File.ReadAllTextAsync(caminho, ct);
        else
        {
            bytesPdf = await File.ReadAllBytesAsync(caminho, ct);
            texto = textoPdf.Extrair(new MemoryStream(bytesPdf));
        }
    }
    catch (Exception ex)
    {
        return new(id, "erro", relogio.Elapsed.TotalSeconds, 0, 0, 0, 0, $"Falha ao ler o PDF: {ex.Message}");
    }

    await File.WriteAllTextAsync(Path.Combine(saida, "texto", id + ".txt"), texto, ct);
    // O que vai ao LLM: a mesma preparação de ExtratorContratoLlm.ExtrairDoTextoAsync (higienizar e anonimizar).
    TextoAnonimizado? enviado = null;
    if (!ExtratorContratoLlm.SemTexto(texto))
    {
        enviado = Anonimizador.Anonimizar(Seguranca.Higienizar(texto).Texto);
        await File.WriteAllTextAsync(Path.Combine(saida, "texto-enviado", id + ".txt"), enviado.Texto, ct);
    }
    var tokens = MontadorTexto.EstimarTokens(texto);
    if (soTexto)
        return new(id, ExtratorContratoLlm.SemTexto(texto) ? "sem_texto" : "texto", relogio.Elapsed.TotalSeconds, texto.Length, tokens, 0, 0, "",
            enviado?.Contagem);

    IClienteLlm cliente = modoLlm == "gabarito"
        ? new ClienteLlmGabarito(Path.Combine(dados, "sinteticos", "gabarito", id + ".json"))
        : clienteReal!;
    var extrator = new ExtratorContratoLlm(textoPdf, cliente);

    ExtracaoDetalhada d;
    try
    {
        // Do PDF: se não houver camada de texto e o cliente aceitar documento, vai o PDF como imagem.
        d = bytesPdf is not null
            ? await extrator.ExtrairDeBytesAsync(bytesPdf, texto, ct)
            : await extrator.ExtrairDoTextoAsync(texto, ct);
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
    {
        var detalhe = Detalhar(ex);
        await File.WriteAllTextAsync(Path.Combine(saida, "resposta", id + ".erro.txt"), detalhe, ct);
        return new(id, "erro", relogio.Elapsed.TotalSeconds, texto.Length, tokens, 0, 0, detalhe, enviado?.Contagem);
    }

    if (d.RespostaBruta is not null) await File.WriteAllTextAsync(Path.Combine(saida, "resposta", id + ".txt"), d.RespostaBruta, ct);
    var r = d.Resultado;
    if (r.Contrato is not null)
        await File.WriteAllTextAsync(Path.Combine(saida, "contrato", id + ".json"), JsonSerializer.Serialize(new { contrato = r.Contrato, avisos = r.Avisos }, Json.Opcoes), ct);

    var status = r.Contrato is not null
        ? r.Metodo == ExtratorContratoLlm.MetodoImagem ? "ok_imagem" : "ok"
        : d.Tentativas == 0 ? "sem_texto" : "erro";
    return new(id, status, relogio.Elapsed.TotalSeconds, texto.Length, tokens, d.Tentativas, r.Avisos.Count, string.Join(" / ", r.Avisos),
        enviado?.Contagem);
}

void EscreverResumo(List<LinhaResumo> ls, TimeSpan total)
{
    File.WriteAllText(Path.Combine(saida, "resumo.json"), JsonSerializer.Serialize(new
    {
        execucao,
        modelo = soTexto ? null : modoLlm == "gabarito" ? "gabarito" : opLlm.Modelo,
        base_url = soTexto || modoLlm == "gabarito" ? null : opLlm.BaseUrl,
        tokens_entrada = (clienteReal as IContaTokens)?.TokensEntrada,
        tokens_saida = (clienteReal as IContaTokens)?.TokensSaida,
        segundos = total.TotalSeconds,
        contratos = ls,
    }, Json.Opcoes));

    var sb = new StringBuilder();
    sb.AppendLine($"# Extração em lote — {execucao}");
    sb.AppendLine();
    sb.AppendLine(soTexto ? "- Modo: só texto (sem LLM)" : $"- LLM: {(modoLlm == "gabarito" ? "simulado pelo gabarito" : $"`{opLlm.Modelo}` em {opLlm.BaseUrl}")}");
    sb.AppendLine($"- Contratos: {ls.Count}; ok: {ls.Count(l => l.Status is "ok" or "ok_imagem" or "texto")} (lidos como imagem: {ls.Count(l => l.Status == "ok_imagem")}); com erro: {ls.Count(l => l.Status == "erro")}; sem texto e sem leitura por imagem: {ls.Count(l => l.Status == "sem_texto")}");
    sb.AppendLine($"- Tempo total: {total.TotalSeconds:F0} s; média por contrato: {ls.Average(l => l.Segundos):F1} s");
    if (clienteReal is IContaTokens conta)
        sb.AppendLine($"- Tokens cobrados: {conta.TokensEntrada:N0} de entrada e {conta.TokensSaida:N0} de saída (inclui re-tentativas; o preço por milhão está na página de preços da Anthropic)");
    sb.AppendLine($"- Texto: média de {ls.Average(l => l.Caracteres):F0} caracteres (~{ls.Average(l => l.TokensEstimados):F0} tokens; maior: ~{ls.Max(l => l.TokensEstimados)} tokens)");
    var mascarados = ls.SelectMany(l => l.Mascarados ?? new Dictionary<string, int>())
        .GroupBy(kv => kv.Key).OrderBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => $"{g.Key} {g.Sum(kv => kv.Value)}").ToList();
    if (mascarados.Count > 0)
        sb.AppendLine($"- Dados pessoais trocados por marcadores no texto enviado (texto-enviado/): {string.Join(", ", mascarados)}");
    sb.AppendLine();
    sb.AppendLine("| Contrato | Status | Tempo (s) | Tokens (est.) | Tentativas | Avisos | Mascarados | Mensagem |");
    sb.AppendLine("|---|---|---|---|---|---|---|---|");
    foreach (var l in ls)
        sb.AppendLine($"| {l.Id} | {l.Status} | {l.Segundos:F1} | {l.TokensEstimados} | {l.Tentativas} | {l.Avisos} | {l.Mascarados?.Values.Sum() ?? 0} | {Curto(l.Mensagem).Replace("|", "/").Replace("\n", " ")} |");
    File.WriteAllText(Path.Combine(saida, "resumo.md"), sb.ToString());
}

// CTR-001_escaneado.pdf → CTR-001 com --escaneados; nos outros modos, o nome do arquivo sem extensão.
string IdDoArquivo(string caminho)
{
    var nome = Path.GetFileNameWithoutExtension(caminho);
    if (!escaneados) return nome;
    var m = System.Text.RegularExpressions.Regex.Match(nome, @"CTR-\d{3}");
    return m.Success ? m.Value : nome;
}

static string Curto(string s) => s.Length <= 160 ? s : s[..157] + "...";

// Mensagem completa, com a cadeia de InnerException (ex.: HttpRequestException → IOException → SocketException).
static string Detalhar(Exception ex)
{
    var partes = new List<string>();
    for (var e = ex; e is not null; e = e.InnerException)
        partes.Add($"{e.GetType().Name}: {e.Message}");
    return string.Join("\n  ← ", partes);
}

static string AcharPastaDados()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        var c = Path.Combine(dir.FullName, "dados");
        if (Directory.Exists(Path.Combine(c, "sinteticos"))) return c;
        dir = dir.Parent;
    }
    throw new DirectoryNotFoundException("Pasta dados/ não encontrada. Use --dados <caminho>.");
}

internal sealed record LinhaResumo(string Id, string Status, double Segundos, int Caracteres, int TokensEstimados, int Tentativas, int Avisos, string Mensagem,
    IReadOnlyDictionary<string, int>? Mascarados = null);

/// <summary>LLM falso que responde o próprio gabarito em JSON. Serve para testar leitura, normalização e gravação sem modelo.</summary>
internal sealed class ClienteLlmGabarito(string arquivoGabarito) : IClienteLlm, IClienteLlmDocumento
{
    public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default) =>
        Task.FromResult(JsonSerializer.Serialize(Gabarito.Carregar(File.ReadAllText(arquivoGabarito)).Contrato, Json.Opcoes));

    public Task<string> CompletarComPdfAsync(string sistema, byte[] pdf, string usuario, CancellationToken ct = default) =>
        CompletarAsync(sistema, usuario, ct);
}

internal sealed class Argumentos
{
    private readonly Dictionary<string, string?> _v = new(StringComparer.OrdinalIgnoreCase);

    public static Argumentos Ler(string[] args)
    {
        var a = new Argumentos();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var chave = args[i][2..];
            var valor = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
            a._v[chave] = valor;
        }
        return a;
    }

    public string? Valor(string chave) => _v.TryGetValue(chave, out var v) ? v : null;
    public bool Tem(string chave) => _v.ContainsKey(chave);
}
