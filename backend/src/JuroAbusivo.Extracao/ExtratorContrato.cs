using System.Text.Json;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Extracao;

public sealed record ResultadoExtracao(
    ContratoExtraido? Contrato,
    IReadOnlyList<string> Avisos,
    string Metodo,
    int CaracteresLidos);

public interface IExtratorContrato
{
    Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default);
}

/// <summary>
/// Caminho real: texto do PDF → LLM com instrução e exemplo de JSON → desserializa → valida.
/// O resultado SEMPRE passa por confirmação do usuário na tela antes da análise.
/// </summary>
public sealed class ExtratorContratoLlm(IExtratorTextoPdf pdf, IClienteLlm llm) : IExtratorContrato
{
    private const int MaxCaracteres = 60_000;

    public async Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        var texto = pdf.Extrair(arquivo);
        if (texto.Count(char.IsLetterOrDigit) < 200)
            return new ResultadoExtracao(null, ["O PDF não tem camada de texto (parece escaneado). OCR ainda não implementado — ver BACKLOG, item P1-4."], "llm", texto.Length);

        if (texto.Length > MaxCaracteres)
        {
            avisos.Add($"Texto truncado em {MaxCaracteres} caracteres; a planilha de evolução no fim foi ignorada.");
            texto = texto[..MaxCaracteres];
        }

        var resposta = await llm.CompletarAsync(Prompt.Sistema, Prompt.Usuario(texto), ct);
        var json = LimparCercas(resposta);

        ContratoExtraido? contrato;
        try
        {
            contrato = JsonSerializer.Deserialize<ContratoExtraido>(json, Json.Opcoes);
        }
        catch (JsonException e)
        {
            return new ResultadoExtracao(null, [$"O LLM devolveu um JSON inválido: {e.Message}"], "llm", texto.Length);
        }

        if (contrato is not null) avisos.AddRange(Conferir(contrato));
        return new ResultadoExtracao(contrato, avisos, "llm", texto.Length);
    }

    /// <summary>Checagens baratas que pegam alucinação antes do usuário confirmar.</summary>
    public static IEnumerable<string> Conferir(ContratoExtraido c)
    {
        var soma = c.ValorLiberado + c.Tarifas.Values.Sum() + (c.Seguro is { Optou: true } s ? s.Premio : 0) + c.Iof;
        if (Math.Abs(soma - c.ValorTotalFinanciado) > 1)
            yield return $"Liberado + tarifas + seguro + IOF = {Formato.Brl(soma)}, mas o total financiado lido foi {Formato.Brl(c.ValorTotalFinanciado)}. Confira os valores.";
        if (c.ValorParcela * c.NumeroParcelas <= c.ValorTotalFinanciado)
            yield return "A soma das parcelas não cobre o valor financiado. Confira parcela e prazo.";
        if (c.TaxaJurosAmDeclarada is > 30)
            yield return "Taxa mensal acima de 30%: confira se não foi lida a taxa anual no lugar da mensal.";
    }

    private static string LimparCercas(string s)
    {
        s = s.Trim();
        if (s.StartsWith("```"))
        {
            s = s[(s.IndexOf('\n') + 1)..];
            if (s.EndsWith("```")) s = s[..^3];
        }
        return s.Trim();
    }
}

/// <summary>
/// Modo de desenvolvimento/demo: se o nome do arquivo contém "CTR-xxx", devolve o contrato do gabarito.
/// Permite construir frontend e análise sem LLM rodando. Nunca usar como métrica de extração.
/// </summary>
public sealed class ExtratorGabarito(string pastaGabarito) : IExtratorContrato
{
    public Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default)
    {
        var m = System.Text.RegularExpressions.Regex.Match(nomeArquivo, @"CTR-\d{3}");
        var caminho = Path.Combine(pastaGabarito, m.Value + ".json");
        if (!m.Success || !File.Exists(caminho))
            return Task.FromResult(new ResultadoExtracao(null, ["Modo gabarito: o nome do arquivo precisa conter CTR-001 a CTR-030."], "gabarito", 0));
        var caso = Gabarito.Carregar(File.ReadAllText(caminho));
        return Task.FromResult(new ResultadoExtracao(caso.Contrato, ["Extração simulada a partir do gabarito (modo de desenvolvimento)."], "gabarito", 0));
    }
}
