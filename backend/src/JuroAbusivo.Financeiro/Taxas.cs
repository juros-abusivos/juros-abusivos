namespace JuroAbusivo.Financeiro;

/// <summary>
/// Conversões de taxa. Convenção do projeto: taxas em PERCENTUAL (5,79 = 5,79% a.m.),
/// valores em reais como double. Arredondar só na apresentação.
/// </summary>
public static class Taxas
{
    /// <summary>Taxa anual equivalente com capitalização mensal composta.</summary>
    public static double MensalParaAnual(double taxaAmPct) => (Math.Pow(1 + taxaAmPct / 100, 12) - 1) * 100;

    public static double AnualParaMensal(double taxaAaPct) => (Math.Pow(1 + taxaAaPct / 100, 1.0 / 12) - 1) * 100;

    /// <summary>Arredondamento comercial em 2 casas (igual ao r2 do gerador Python).</summary>
    public static double R2(double x) => Math.Round(x, 2, MidpointRounding.AwayFromZero);
}
