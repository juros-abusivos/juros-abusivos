namespace JuroAbusivo.Financeiro;

/// <summary>
/// Busca de raiz por bisseção. Mais lenta que Newton, mas nunca diverge, e é isso que
/// importa num número que vai para o palco. 200 iterações dão precisão de máquina.
/// </summary>
public static class Raiz
{
    public static double Bissecao(Func<double, double> f, double lo, double hi, int iteracoes = 200)
    {
        double flo = f(lo), fhi = f(hi);
        if (double.IsNaN(flo) || double.IsNaN(fhi) || Math.Sign(flo) == Math.Sign(fhi))
            throw new ArgumentException($"Intervalo [{lo}; {hi}] não isola uma raiz (f(lo)={flo}, f(hi)={fhi}).");

        for (var k = 0; k < iteracoes; k++)
        {
            var meio = (lo + hi) / 2;
            var fm = f(meio);
            if (Math.Sign(fm) == Math.Sign(flo)) { lo = meio; flo = fm; }
            else hi = meio;
        }
        return (lo + hi) / 2;
    }
}
