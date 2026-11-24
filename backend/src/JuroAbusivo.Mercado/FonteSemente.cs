using JuroAbusivo.Core;
using System.Text.Json;
using System.Text.Json.Nodes;
using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Mercado;

/// <summary>
/// Fonte offline. Lê:
///  - referencias_mercado.json (médias por modalidade e mês, com a fonte de cada número), e
///  - opcionalmente ranking_instituicoes.json (lista de TaxaInstituicao por modalidade e mês).
/// É o que garante a demo sem internet e o que a avaliação usa para bater com o gabarito.
/// </summary>
public sealed class FonteSemente : IFonteTaxasMercado
{
    private readonly Dictionary<(Modalidade, string), TaxaMediaMercado> _medias = new();
    private readonly Dictionary<(Modalidade, string), List<TaxaInstituicao>> _ranking = new();

    public FonteSemente(string arquivoMedias, string? arquivoRanking = null)
    {
        if (File.Exists(arquivoMedias))
            CarregarMedias(JsonNode.Parse(File.ReadAllText(arquivoMedias))!);
        if (arquivoRanking is not null && File.Exists(arquivoRanking))
            CarregarRanking(File.ReadAllText(arquivoRanking));
    }

    private void CarregarMedias(JsonNode raiz)
    {
        var medias = raiz["medias_por_modalidade_e_mes"]?.AsObject();
        if (medias is null) return;
        foreach (var (nomeMod, porMes) in medias)
        {
            if (!TentarModalidade(nomeMod, out var mod) || porMes is null) continue;
            foreach (var (mes, v) in porMes.AsObject())
            {
                var am = v?["am"]?.GetValue<double>();
                if (am is null) continue;
                var fonte = v?["nota"]?.GetValue<string>() ?? "semente local";
                var url = v?["fonte"]?.GetValue<string>();
                var (a, m) = (int.Parse(mes[..4]), int.Parse(mes[5..7]));
                _medias[(mod, mes)] = new TaxaMediaMercado(mod, a, m, am.Value, url is null ? fonte : $"{fonte} — {url}");
            }
        }
    }

    private void CarregarRanking(string json)
    {
        // Formato: { "credito_pessoal_nao_consignado": { "2026-09": [ {instituicao, cnpj8, taxa_am, taxa_aa, posicao, periodo}, ... ] } }
        // Chaves que não são modalidade (ex.: "_aviso") são ignoradas.
        var raiz = JsonNode.Parse(json)?.AsObject();
        if (raiz is null) return;
        foreach (var (nomeMod, porMes) in raiz)
        {
            if (porMes is not JsonObject meses || !TentarModalidade(nomeMod, out var mod)) continue;
            foreach (var (mes, lista) in meses)
                if (lista is JsonArray arr)
                    _ranking[(mod, mes)] = arr.Deserialize<List<TaxaInstituicao>>(Json.Opcoes) ?? [];
        }
    }

    public Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
    {
        var chave = $"{ano:0000}-{mes:00}";
        if (_medias.TryGetValue((modalidade, chave), out var exata))
            return Task.FromResult<TaxaMediaMercado?>(exata);

        // Sem o mês exato: usa o mês anterior mais próximo e deixa isso explícito na fonte.
        var anterior = _medias
            .Where(kv => kv.Key.Item1 == modalidade && string.CompareOrdinal(kv.Key.Item2, chave) < 0)
            .OrderByDescending(kv => kv.Key.Item2)
            .Select(kv => kv.Value)
            .FirstOrDefault();
        return Task.FromResult(anterior is null ? null : anterior with { Fonte = $"[aproximação: média de {anterior.Mes:00}/{anterior.Ano}] {anterior.Fonte}" });
    }

    public Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TaxaInstituicao>>(
            _ranking.TryGetValue((modalidade, $"{ano:0000}-{mes:00}"), out var l) ? l : []);

    internal DateOnly? UltimoMesComRanking(Modalidade modalidade, DateOnly ate)
    {
        var limite = $"{ate:yyyy-MM}";
        var mes = _ranking
            .Where(kv => kv.Key.Item1 == modalidade && kv.Value.Count > 0 && string.CompareOrdinal(kv.Key.Item2, limite) <= 0)
            .Select(kv => kv.Key.Item2)
            .OrderDescending(StringComparer.Ordinal)
            .FirstOrDefault();
        return mes is null ? null : DateOnly.ParseExact(mes + "-01", "yyyy-MM-dd");
    }

    internal static bool TentarModalidade(string snake, out Modalidade m)
    {
        var pascal = string.Concat(snake.Split('_').Select(p => p.Length == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
        return Enum.TryParse(pascal, out m);
    }
}
