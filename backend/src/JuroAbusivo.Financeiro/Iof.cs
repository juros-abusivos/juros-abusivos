namespace JuroAbusivo.Financeiro;

/// <summary>Alíquotas de IOF para pessoa física (Decreto 6.306/2007). Configurável porque o governo muda.</summary>
public sealed record AliquotasIof(double AdicionalFixo = 0.0038, double Diaria = 0.000082, int DiasMaximo = 365)
{
    public static AliquotasIof PessoaFisica { get; } = new();
}

/// <summary>
/// IOF em operação de crédito PF: 0,38% sobre o principal + 0,0082% ao dia sobre CADA amortização,
/// contado da emissão até o vencimento daquela amortização, limitado a 365 dias.
/// </summary>
public static class Iof
{
    public static double Calcular(double principal, double taxaAmPct, DateOnly emissao, IReadOnlyList<DateOnly> vencimentos, double parcela, AliquotasIof? aliquotas = null)
    {
        var a = aliquotas ?? AliquotasIof.PessoaFisica;
        var tabela = Price.Tabela(principal, taxaAmPct, emissao, vencimentos, parcela);
        var diario = tabela.Sum(l => l.Amortizacao * a.Diaria * Math.Min(l.Vencimento.DayNumber - emissao.DayNumber, a.DiasMaximo));
        return principal * a.AdicionalFixo + diario;
    }

    /// <summary>
    /// Quando o IOF é financiado, ele entra no próprio principal sobre o qual é calculado.
    /// Resolve por iteração de ponto fixo. Útil para simular "como deveria ter sido" e para portabilidade.
    /// </summary>
    public static (double Principal, double Iof, double Parcela) ResolverFinanciado(
        double valorLiberado, double encargosFinanciados, double taxaAmPct, DateOnly emissao, IReadOnlyList<DateOnly> vencimentos, AliquotasIof? aliquotas = null)
    {
        var dias = Price.DiasDesde(emissao, vencimentos);
        var principal = valorLiberado + encargosFinanciados;
        double iof = 0, parcela = 0;
        for (var k = 0; k < 200; k++)
        {
            parcela = Price.ParcelaPorDias(principal, taxaAmPct, dias);
            iof = Calcular(principal, taxaAmPct, emissao, vencimentos, parcela, aliquotas);
            var novo = valorLiberado + encargosFinanciados + iof;
            if (Math.Abs(novo - principal) < 1e-6) { principal = novo; break; }
            principal = novo;
        }
        principal = Taxas.R2(principal);
        return (principal, Taxas.R2(iof), Taxas.R2(Price.ParcelaPorDias(principal, taxaAmPct, dias)));
    }
}
