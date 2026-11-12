namespace JuroAbusivo.Core.Modelos;

public enum Gravidade { Baixa, Media, Alta }

/// <summary>Um ponto de atenção. Nunca "é abusivo": é um fato verificável com a base que o sustenta.</summary>
public sealed record Sinal(string Codigo, Gravidade Gravidade, string Explicacao, string Base);

public sealed record CalculoReal(
    double TaxaEfetivaAm,
    double TaxaEfetivaAa,
    double CetRealAm,
    double CetRealAa,
    double IofCorreto,
    double IofCobrado,
    double TotalPagoPrevisto,
    int ParcelasVencidasAteRef,
    double? ComprometimentoRendaPct);

public sealed record PosicaoNoMercado(int InstituicoesComparadas, double PercentilMaisCaras, string Periodo);

public sealed record ReferenciaMercado(
    string Mes,
    double MediaAm,
    double MediaAa,
    double MultiploDaMedia,
    double ParcelaSeFosseMedia,
    double PagoAcimaDaMediaTotalPrevisto,
    double PagoAcimaDaMediaAteRef,
    string Fonte,
    PosicaoNoMercado? Posicao);

public sealed record ResultadoAnalise(
    CalculoReal Calculo,
    ReferenciaMercado? Mercado,
    IReadOnlyList<Sinal> Sinais,
    DateOnly DataReferencia)
{
    public string Aviso { get; init; } =
        "Informação e cálculo, não orientação jurídica. A taxa média do Banco Central é referência, não teto " +
        "(REsp 1.061.530/STJ), e o Tema 1.378 do STJ ainda está pendente.";
}
