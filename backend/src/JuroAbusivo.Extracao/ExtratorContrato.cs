using System.Diagnostics;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Extracao;

public sealed record ResultadoExtracao(
    ContratoExtraido? Contrato,
    IReadOnlyList<string> Avisos,
    string Metodo,
    int CaracteresLidos);

/// <summary>Resultado com o que é útil para depurar e medir: texto enviado, resposta crua, tentativas e tempo.</summary>
public sealed record ExtracaoDetalhada(
    ResultadoExtracao Resultado,
    string Texto,
    string? RespostaBruta,
    int Tentativas,
    TimeSpan Duracao);

public interface IExtratorContrato
{
    Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default);
}

/// <summary>
/// Caminho real: texto do PDF (montado por <see cref="MontadorTexto"/>) → LLM → <see cref="NormalizadorResposta"/> → conferências.
/// O resultado SEMPRE passa por confirmação do usuário na tela antes da análise.
/// </summary>
public sealed class ExtratorContratoLlm(IExtratorTextoPdf pdf, IClienteLlm llm) : IExtratorContrato
{
    private const int MaxCaracteres = 60_000;

    /// <summary>Uma nova tentativa quando a primeira resposta não vira contrato (modelos pequenos às vezes erram o formato).</summary>
    public int Tentativas { get; init; } = 2;

    public async Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default) =>
        (await ExtrairDetalhadoAsync(arquivo, ct)).Resultado;

    public async Task<ExtracaoDetalhada> ExtrairDetalhadoAsync(Stream arquivo, CancellationToken ct = default) =>
        await ExtrairDoTextoAsync(pdf.Extrair(arquivo), ct);

    public async Task<ExtracaoDetalhada> ExtrairDoTextoAsync(string texto, CancellationToken ct = default)
    {
        var relogio = Stopwatch.StartNew();
        var avisos = new List<string>();

        if (texto.Count(char.IsLetterOrDigit) < 200)
            return new(new(null, ["O PDF não tem camada de texto (parece escaneado). OCR ainda não implementado (BACKLOG, tarefa de OCR)."], "llm", texto.Length),
                texto, null, 0, relogio.Elapsed);

        if (texto.Length > MaxCaracteres)
        {
            avisos.Add($"Texto truncado em {MaxCaracteres} caracteres.");
            texto = texto[..MaxCaracteres];
        }

        string? resposta = null;
        RespostaNormalizada? r = null;
        var tentativa = 0;
        while (tentativa < Math.Max(1, Tentativas))
        {
            tentativa++;
            var usuario = tentativa == 1 || r?.Erro is null
                ? Prompt.Usuario(texto)
                : Prompt.Corrigir(texto, r.Erro);
            resposta = await llm.CompletarAsync(Prompt.Sistema, usuario, ct);
            r = NormalizadorResposta.Normalizar(resposta);
            if (r.Contrato is not null) break;
        }

        avisos.AddRange(r!.Avisos);
        if (r.Contrato is null)
            return new(new(null, [.. avisos, r.Erro ?? "Não foi possível ler o contrato."], "llm", texto.Length), texto, resposta, tentativa, relogio.Elapsed);

        avisos.AddRange(Conferir(r.Contrato));
        return new(new(r.Contrato, avisos, "llm", texto.Length), texto, resposta, tentativa, relogio.Elapsed);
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
        if (c.PrimeiroVencimento <= c.DataEmissao)
            yield return "O primeiro vencimento está antes da emissão. Confira as datas.";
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
