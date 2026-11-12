namespace JuroAbusivo.Financeiro;

public readonly record struct ResultadoCet(double Am, double Aa);

/// <summary>
/// Custo Efetivo Total conforme Res. CMN 3.517/2007:
///   FC0 = Σ FCj / (1 + CET)^((dj − d0) / 365)
/// FC0 é o valor EFETIVAMENTE liberado ao cliente (ou ao vendedor do bem), sem tarifas, seguro e IOF.
/// É por isso que encargos embutidos aumentam o CET mesmo com a taxa de juros igual.
/// </summary>
public static class Cet
{
    public static ResultadoCet Calcular(double valorLiberado, IReadOnlyList<double> parcelas, IReadOnlyList<int> diasDesdeLiberacao)
    {
        if (parcelas.Count != diasDesdeLiberacao.Count)
            throw new ArgumentException("Parcelas e dias precisam ter o mesmo tamanho.");

        double F(double c) => parcelas.Select((p, k) => p / Math.Pow(1 + c, diasDesdeLiberacao[k] / 365.0)).Sum() - valorLiberado;

        var c = Raiz.Bissecao(F, 0.0, 1000.0);
        var aa = c * 100;
        var am = (Math.Pow(1 + c, 1.0 / 12) - 1) * 100;
        return new ResultadoCet(am, aa);
    }
}
