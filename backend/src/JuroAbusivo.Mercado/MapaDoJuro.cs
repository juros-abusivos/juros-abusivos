using System.Text.Json;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Mercado;

public sealed record LinhaMapa(string Instituicao, double TaxaAm, int PosicaoTaxa,
    double? IndiceReclamacoes, string? ConglomeradoReclamacoes);

public sealed record MapaJuro(Modalidade Modalidade, string? Periodo, double? MediaAm, string? PeriodoMedia,
    string? PeriodoReclamacoes, string? FonteReclamacoes, IReadOnlyList<LinhaMapa> Linhas);

public sealed class MapaDoJuro(IFonteTaxasMercado mercado, FonteSemente semente, string arquivoReclamacoes)
{
    private readonly Reclamacoes? _reclamacoes = File.Exists(arquivoReclamacoes)
        ? JsonSerializer.Deserialize<Reclamacoes>(File.ReadAllText(arquivoReclamacoes), Json.Opcoes)
        : null;

    public async Task<MapaJuro> ConsultarAsync(Modalidade modalidade, DateOnly mes, CancellationToken ct)
    {
        var ranking = await mercado.TaxasPorInstituicaoAsync(modalidade, mes.Year, mes.Month, ct);
        if (ranking.Count == 0 && mes > DateOnly.MinValue)
        {
            mes = mes.AddMonths(-1);
            ranking = await mercado.TaxasPorInstituicaoAsync(modalidade, mes.Year, mes.Month, ct);
            if (ranking.Count == 0 && semente.UltimoMesComRanking(modalidade, mes) is { } publicado)
            {
                mes = publicado;
                ranking = await semente.TaxasPorInstituicaoAsync(modalidade, mes.Year, mes.Month, ct);
            }
        }

        var media = ranking.Count > 0
            ? await mercado.MediaDaModalidadeAsync(modalidade, mes.Year, mes.Month, ct)
            : null;
        var linhas = ranking.Select(taxa =>
        {
            var reclamacao = taxa.Cnpj8 is { } cnpj8 ? _reclamacoes?.Indices.GetValueOrDefault(cnpj8) : null;
            return new LinhaMapa(taxa.Instituicao, taxa.TaxaAm, taxa.Posicao, reclamacao?.Indice, reclamacao?.Conglomerado);
        }).ToArray();

        return new MapaJuro(modalidade, ranking.FirstOrDefault()?.Periodo, media?.TaxaAm,
            media is null ? null : $"{media.Ano:0000}-{media.Mes:00}",
            _reclamacoes?.Periodo, _reclamacoes?.Fonte, linhas);
    }

    private sealed record Reclamacoes(string Periodo, string Fonte, Dictionary<string, IndiceReclamacao> Indices);
    private sealed record IndiceReclamacao(double Indice, string? Conglomerado);
}
