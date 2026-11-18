using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace JuroAbusivo.Extracao;

/// <summary>
/// Seção "Llm" do appsettings.
/// Provedor "openai" (padrão): qualquer endpoint compatível com a API de chat da OpenAI.
///  - Ollama local (o contrato não sai da máquina — LGPD): http://localhost:11434/v1/
///  - Gemini:                         https://generativelanguage.googleapis.com/v1beta/openai/
///  - Groq / OpenRouter / OpenAI:     a URL base de cada um
/// Provedor "anthropic": API de mensagens da Anthropic (https://api.anthropic.com/), modelo claude-haiku-5-5.
/// A chave vem da variável de ambiente indicada em VariavelChave (nunca commitar chave).
/// </summary>
public sealed class OpcoesLlm
{
    public const string UrlAnthropic = "https://api.anthropic.com/";
    public const string ModeloAnthropic = "claude-haiku-5-5";

    public string Provedor { get; set; } = "openai";
    public string BaseUrl { get; set; } = "http://localhost:11434/v1/";
    public string Modelo { get; set; } = "qwen2.5:7b";
    public string VariavelChave { get; set; } = "JURO_LLM_API_KEY";
    public bool ForcarJson { get; set; } = true;
    public int TimeoutSegundos { get; set; } = 120;
    /// <summary>Só Anthropic: low | medium | high. Vazio = padrão do modelo.</summary>
    public string? Esforco { get; set; }
    /// <summary>Só Anthropic: teto de tokens da resposta (inclui o raciocínio do modelo).</summary>
    public int MaxTokens { get; set; } = 8000;

    public bool EhAnthropic => string.Equals(Provedor, "anthropic", StringComparison.OrdinalIgnoreCase);
}

public static class ClienteLlm
{
    /// <summary>Cria o cliente certo para o provedor configurado.</summary>
    public static IClienteLlm Criar(HttpClient http, OpcoesLlm opcoes) =>
        opcoes.EhAnthropic ? new ClienteLlmAnthropic(http, opcoes) : new ClienteLlmOpenAiCompativel(http, opcoes);
}

/// <summary>
/// Cliente que aceita o PDF inteiro (lido pelo modelo como imagem de cada página). É o caminho dos PDFs
/// escaneados, sem camada de texto. Hoje só a Anthropic implementa.
/// </summary>
public interface IClienteLlmDocumento
{
    Task<string> CompletarComPdfAsync(string sistema, byte[] pdf, string usuario, CancellationToken ct = default);
}

/// <summary>Tokens gastos, somados entre chamadas (para estimar custo do lote).</summary>
public interface IContaTokens
{
    long TokensEntrada { get; }
    long TokensSaida { get; }
}

public interface IClienteLlm
{
    /// <summary>Devolve o conteúdo textual da resposta (espera-se um JSON).</summary>
    Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default);
}

public sealed class ClienteLlmOpenAiCompativel(HttpClient http, OpcoesLlm opcoes) : IClienteLlm
{
    public async Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default)
    {
        var corpo = new JsonObject
        {
            ["model"] = opcoes.Modelo,
            ["temperature"] = 0,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = sistema },
                new JsonObject { ["role"] = "user", ["content"] = usuario },
            },
        };
        if (opcoes.ForcarJson) corpo["response_format"] = new JsonObject { ["type"] = "json_object" };

        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(opcoes.BaseUrl), "chat/completions"))
        {
            Content = JsonContent.Create(corpo),
        };
        var chave = Environment.GetEnvironmentVariable(opcoes.VariavelChave);
        if (!string.IsNullOrWhiteSpace(chave)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chave);

        using var resp = await http.SendAsync(req, ct);
        var texto = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"LLM respondeu {(int)resp.StatusCode}: {texto[..Math.Min(texto.Length, 4000)]}");

        return JsonNode.Parse(texto)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
               ?? throw new InvalidOperationException("Resposta do LLM sem choices[0].message.content.");
    }
}

/// <summary>
/// API de mensagens da Anthropic: POST {BaseUrl}v1/messages com x-api-key e anthropic-version.
/// A chave vem de VariavelChave (JURO_LLM_API_KEY) ou, se vazia, de ANTHROPIC_API_KEY.
/// Re-tenta 429 (limite), 529 (sobrecarga) e 5xx com espera crescente, respeitando retry-after.
/// </summary>
public sealed class ClienteLlmAnthropic(HttpClient http, OpcoesLlm opcoes) : IClienteLlm, IClienteLlmDocumento, IContaTokens
{
    public const string Versao = "2023-06-01";
    public int MaximoTentativas { get; init; } = 4;
    public Func<TimeSpan, CancellationToken, Task> Esperar { get; init; } = Task.Delay;

    long entrada, saida;
    public long TokensEntrada => Interlocked.Read(ref entrada);
    public long TokensSaida => Interlocked.Read(ref saida);

    public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default) =>
        EnviarAsync(sistema, usuario, ct);

    /// <summary>
    /// O PDF vai em base64 num bloco "document", antes do texto (recomendação da documentação de PDF da Anthropic).
    /// A API converte cada página em imagem e também extrai o texto que houver.
    /// </summary>
    public Task<string> CompletarComPdfAsync(string sistema, byte[] pdf, string usuario, CancellationToken ct = default) =>
        EnviarAsync(sistema, new JsonArray
        {
            new JsonObject
            {
                ["type"] = "document",
                ["source"] = new JsonObject
                {
                    ["type"] = "base64",
                    ["media_type"] = "application/pdf",
                    ["data"] = Convert.ToBase64String(pdf),
                },
            },
            new JsonObject { ["type"] = "text", ["text"] = usuario },
        }, ct);

    async Task<string> EnviarAsync(string sistema, JsonNode conteudoUsuario, CancellationToken ct)
    {
        var chave = Environment.GetEnvironmentVariable(opcoes.VariavelChave);
        if (string.IsNullOrWhiteSpace(chave)) chave = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (string.IsNullOrWhiteSpace(chave))
            throw new InvalidOperationException($"Defina a chave da Anthropic na variável de ambiente {opcoes.VariavelChave}.");

        var corpo = new JsonObject
        {
            ["model"] = opcoes.Modelo,
            ["max_tokens"] = opcoes.MaxTokens,
            ["system"] = sistema,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = conteudoUsuario } },
        };
        if (!string.IsNullOrWhiteSpace(opcoes.Esforco))
            corpo["output_config"] = new JsonObject { ["effort"] = opcoes.Esforco };
        var json = corpo.ToJsonString();
        var url = new Uri(new Uri(string.IsNullOrWhiteSpace(opcoes.BaseUrl) ? OpcoesLlm.UrlAnthropic : opcoes.BaseUrl), "v1/messages");

        for (var tentativa = 1; ; tentativa++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("x-api-key", chave);
            req.Headers.Add("anthropic-version", Versao);

            using var resp = await http.SendAsync(req, ct);
            var texto = await resp.Content.ReadAsStringAsync(ct);
            var status = (int)resp.StatusCode;

            if ((status is 429 or 529 or >= 500) && tentativa < MaximoTentativas)
            {
                var espera = resp.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, tentativa) * 2);
                await Esperar(espera, ct);
                continue;
            }
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException($"Anthropic respondeu {status}: {texto[..Math.Min(texto.Length, 4000)]}");

            var raiz = JsonNode.Parse(texto)!;
            if (raiz["usage"] is JsonObject u)
            {
                Interlocked.Add(ref entrada, u["input_tokens"]?.GetValue<long>() ?? 0);
                Interlocked.Add(ref saida, u["output_tokens"]?.GetValue<long>() ?? 0);
            }

            // O conteúdo pode trazer blocos de raciocínio ("thinking"); só os de texto interessam.
            var partes = (raiz["content"] as JsonArray ?? [])
                .Where(b => b?["type"]?.GetValue<string>() == "text")
                .Select(b => b!["text"]?.GetValue<string>() ?? "");
            var resposta = string.Concat(partes);

            var parada = raiz["stop_reason"]?.GetValue<string>();
            if (parada == "max_tokens" && !resposta.Contains('}'))
                throw new InvalidOperationException($"A resposta passou de {opcoes.MaxTokens} tokens (max_tokens). Aumente Llm:MaxTokens ou reduza o esforço.");
            if (parada == "refusal")
                throw new InvalidOperationException("O modelo recusou a extração (stop_reason=refusal).");
            if (string.IsNullOrWhiteSpace(resposta))
                throw new InvalidOperationException("Resposta da Anthropic sem bloco de texto.");
            return resposta;
        }
    }
}
