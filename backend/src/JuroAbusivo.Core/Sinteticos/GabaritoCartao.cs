using System.Text.Json;
using System.Text.Json.Nodes;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Sinteticos;

/// <summary>
/// Um conjunto de faturas sintéticas: as faturas (entrada da análise e alvo da extração) e a análise esperada.
/// A análise esperada fica como JSON porque o gabarito traz só os números e códigos, não os textos.
/// </summary>
public sealed record CasoGabaritoCartao(string Codigo, IReadOnlyList<string> Pdfs, ConjuntoFaturas Conjunto, JsonNode AnaliseEsperada);

/// <summary>Lê dados/sinteticos/faturas/gabarito/FAT-xxx.json (formato de gerador/faturas.py).</summary>
public static class GabaritoCartao
{
    public static IReadOnlyList<CasoGabaritoCartao> CarregarPasta(string pasta) =>
        Directory.GetFiles(pasta, "FAT-*.json").Order(StringComparer.Ordinal).Select(f => Carregar(File.ReadAllText(f))).ToList();

    public static CasoGabaritoCartao Carregar(string json)
    {
        var raiz = JsonNode.Parse(json)!;
        return new CasoGabaritoCartao(
            raiz["codigo"]!.GetValue<string>(),
            raiz["pdfs"]!.AsArray().Select(p => p!.GetValue<string>()).ToList(),
            raiz["conjunto"].Deserialize<ConjuntoFaturas>(Json.Opcoes)!,
            raiz["gabarito"]!["analise"]!);
    }
}
