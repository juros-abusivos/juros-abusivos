using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Mercado;

/// <summary>Taxa média da modalidade num mês (SGS ou média da Olinda mensal).</summary>
public sealed record TaxaMediaMercado(Modalidade Modalidade, int Ano, int Mes, double TaxaAm, string Fonte);

/// <summary>Taxa de uma instituição no ranking do BC (Olinda taxaJuros).</summary>
public sealed record TaxaInstituicao(string Instituicao, string? Cnpj8, double TaxaAm, double TaxaAa, int Posicao, string Periodo);

/// <summary>
/// Abstração para os dados do Banco Central. Implementações em JuroAbusivo.Mercado
/// (Olinda, SGS, arquivo-semente e composição com fallback). Testes usam uma fonte em memória.
/// </summary>
public interface IFonteTaxasMercado
{
    Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default);

    Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default);
}
