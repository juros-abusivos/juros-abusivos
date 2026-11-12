using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace JuroAbusivo.Extracao;

/// <summary>
/// Seção "Llm" do appsettings. Qualquer endpoint compatível com a API de chat da OpenAI:
///  - Ollama local (padrão, o contrato não sai da máquina — LGPD): http://localhost:11434/v1/
///  - Gemini (camada gratuita):       https://generativelanguage.googleapis.com/v1beta/openai/
///  - Groq / OpenRouter / OpenAI:     a URL base de cada um
/// A chave vem da variável de ambiente indicada em VariavelChave (nunca commitar chave).
/// </summary>
public sealed class OpcoesLlm
{
    public string BaseUrl { get; set; } = "http://localhost:11434/v1/";
    public string Modelo { get; set; } = "qwen2.5:7b";
    public string VariavelChave { get; set; } = "JURO_LLM_API_KEY";
    public bool ForcarJson { get; set; } = true;
    public int TimeoutSegundos { get; set; } = 120;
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
            throw new HttpRequestException($"LLM respondeu {(int)resp.StatusCode}: {texto[..Math.Min(texto.Length, 500)]}");

        return JsonNode.Parse(texto)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
               ?? throw new InvalidOperationException("Resposta do LLM sem choices[0].message.content.");
    }
}
