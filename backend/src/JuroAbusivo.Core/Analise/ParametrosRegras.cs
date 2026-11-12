namespace JuroAbusivo.Core.Analise;

/// <summary>
/// Limites e tolerâncias das regras. Ficam em appsettings ("Regras") para ajustar sem recompilar
/// quando o CNPS mudar o teto do INSS, por exemplo.
/// </summary>
public sealed record ParametrosRegras
{
    /// <summary>Teto do empréstimo consignado INSS (% a.m.), CNPS, vigente em out/2026.</summary>
    public double TetoConsignadoInssAm { get; init; } = 1.85;

    /// <summary>Margem consignável do empréstimo (% da renda).</summary>
    public double MargemConsignavelPct { get; init; } = 35;

    /// <summary>Diferença mínima (p.p. a.m.) entre taxa declarada e taxa implícita da parcela para acusar divergência.</summary>
    public double ToleranciaTaxaDivergentePp { get; init; } = 0.02;

    /// <summary>Diferença mínima (p.p. a.m.) entre CET declarado e real. Absorve o arredondamento de 2 casas do contrato.</summary>
    public double ToleranciaCetPp { get; init; } = 0.01;

    /// <summary>Folga acima do teto do INSS antes de acusar (arredondamento).</summary>
    public double ToleranciaTetoInssPp { get; init; } = 0.005;

    /// <summary>IOF cobrado acima do recalculado por mais que isso (R$ e %) vira sinal.</summary>
    public double ToleranciaIofReais { get; init; } = 1.00;
    public double ToleranciaIofRelativa { get; init; } = 0.02;

    /// <summary>Múltiplos da média que viram sinal informativo (o STJ não fixa nenhum, ver REsp 1.061.530).</summary>
    public double Multiplo1 { get; init; } = 1.5;
    public double Multiplo2 { get; init; } = 2.0;
    public double Multiplo3 { get; init; } = 3.0;
}
