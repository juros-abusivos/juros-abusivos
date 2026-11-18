namespace JuroAbusivo.Financeiro;

public sealed record LinhaPrice(int Numero, DateOnly Vencimento, int DiasPeriodo, double Parcela, double Juros, double Amortizacao, double Saldo);

/// <summary>
/// Tabela Price com juros compostos por DIAS CORRIDOS (base 30), como na planilha de evolução
/// de uma CCB real: fevereiro rende menos juros que março.
/// Desconto de cada parcela: (1 + i)^(-dias/30), com dias contados da emissão.
/// </summary>
public static class Price
{
    /// <summary>Vencimentos mensais a partir do primeiro (AddMonths corta no fim do mês, igual ao relativedelta).</summary>
    public static DateOnly[] Vencimentos(DateOnly primeiro, int n) =>
        Enumerable.Range(0, n).Select(primeiro.AddMonths).ToArray();

    public static int[] DiasDesde(DateOnly emissao, IReadOnlyList<DateOnly> vencimentos) =>
        vencimentos.Select(v => v.DayNumber - emissao.DayNumber).ToArray();

    /// <summary>Parcela fixa com meses iguais (sem dias corridos): PMT = PV·i / (1 − (1+i)^(−n)). Usada nas saídas do cartão.</summary>
    public static double Parcela(double pv, double taxaAmPct, int n)
    {
        var i = taxaAmPct / 100;
        return i == 0 ? pv / n : pv * i / (1 - Math.Pow(1 + i, -n));
    }

    /// <summary>Valor presente de n parcelas mensais iguais: o que quita a dívida hoje, não a soma das parcelas.</summary>
    public static double ValorPresente(double parcela, double taxaAmPct, int n)
    {
        var i = taxaAmPct / 100;
        return n <= 0 ? 0 : i == 0 ? parcela * n : parcela * (1 - Math.Pow(1 + i, -n)) / i;
    }

    /// <summary>Parcela fixa tal que PV = Σ PMT·(1+i)^(-d/30).</summary>
    public static double ParcelaPorDias(double pv, double taxaAmPct, IReadOnlyList<int> dias)
    {
        var i = taxaAmPct / 100;
        var fator = dias.Sum(d => Math.Pow(1 + i, -d / 30.0));
        return pv / fator;
    }

    public static IReadOnlyList<LinhaPrice> Tabela(double pv, double taxaAmPct, DateOnly emissao, IReadOnlyList<DateOnly> vencimentos, double parcela)
    {
        var i = taxaAmPct / 100;
        var saldo = pv;
        var anterior = emissao;
        var linhas = new List<LinhaPrice>(vencimentos.Count);
        for (var k = 0; k < vencimentos.Count; k++)
        {
            var v = vencimentos[k];
            var d = v.DayNumber - anterior.DayNumber;
            var juros = saldo * (Math.Pow(1 + i, d / 30.0) - 1);
            var ultima = k == vencimentos.Count - 1;
            var amort = ultima ? saldo : parcela - juros;
            var valorParcela = ultima ? amort + juros : parcela;
            saldo -= amort;
            linhas.Add(new LinhaPrice(k + 1, v, d, Taxas.R2(valorParcela), Taxas.R2(juros), Taxas.R2(amort), Taxas.R2(Math.Max(saldo, 0))));
            anterior = v;
        }
        return linhas;
    }

    /// <summary>
    /// Taxa mensal implícita: a que faz o valor presente das parcelas (base 30 dias) igualar o principal.
    /// É a "taxa efetiva" que o banco de fato cobrou, independentemente da taxa impressa.
    /// </summary>
    public static double TaxaImplicitaAm(double principal, IReadOnlyList<double> parcelas, IReadOnlyList<int> dias)
    {
        double F(double i) => parcelas.Select((p, k) => p * Math.Pow(1 + i, -dias[k] / 30.0)).Sum() - principal;
        return Raiz.Bissecao(F, 1e-9, 2.0) * 100;
    }
}
