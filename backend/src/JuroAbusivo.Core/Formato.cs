using System.Globalization;

namespace JuroAbusivo.Core;

/// <summary>Formatação pt-BR sem depender de ICU (o projeto roda com InvariantGlobalization).</summary>
public static class Formato
{
    public static string Brl(double v)
    {
        var s = Math.Abs(v).ToString("N2", CultureInfo.InvariantCulture); // 1,234.56
        s = s.Replace(",", "X").Replace(".", ",").Replace("X", ".");
        return (v < 0 ? "-R$ " : "R$ ") + s;
    }

    public static string Pct(double v, int casas = 2) =>
        v.ToString("F" + casas, CultureInfo.InvariantCulture).Replace(".", ",") + "%";

    public static string Vezes(double v) => v.ToString("F2", CultureInfo.InvariantCulture).Replace(".", ",") + "x";

    public static string Mes(int ano, int mes) => $"{mes:00}/{ano}";

    public static string Data(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
