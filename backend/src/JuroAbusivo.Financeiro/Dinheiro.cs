namespace JuroAbusivo.Financeiro;

/// <summary>
/// Somas, diferenças e multiplicações de valores EM REAIS feitas em <see cref="decimal"/> e arredondadas em centavos.
/// Em double, 0,1 + 0,2 dá 0,30000000000000004, e somar muitas parcelas acumula esse erro; em decimal a conta é exata.
///
/// Escopo de propósito: só as contas de dinheiro com dinheiro (totais, encargos, saldos, economia).
/// Taxas, TIR, CET, Price e IOF continuam em double, porque usam potência e busca de raiz, que o decimal não tem,
/// e porque o gabarito do gerador Python é calculado em ponto flutuante. Os modelos continuam double.
/// </summary>
public static class Dinheiro
{
    /// <summary>Soma em decimal e arredonda em centavos (comercial: 0,005 sobe).</summary>
    public static double Somar(params IEnumerable<double> valores) => Centavos(valores.Sum(v => (decimal)v));

    /// <summary>a − b em decimal, arredondado em centavos.</summary>
    public static double Subtrair(double a, double b) => Centavos((decimal)a - (decimal)b);

    /// <summary>Valor × quantidade (ex.: parcela × número de parcelas) em decimal, arredondado em centavos.</summary>
    public static double Multiplicar(double valor, int quantidade) => Centavos((decimal)valor * quantidade);

    /// <summary>
    /// Arredonda em centavos. Em decimal, 2,675 é exatamente 2,675 e vira 2,68, como o r2 do gerador Python;
    /// em double, 2,675 é 2,67499999… e <see cref="Taxas.R2"/> devolve 2,67.
    /// </summary>
    public static double Centavos(decimal valor) => (double)Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
