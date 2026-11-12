namespace JuroAbusivo.Financeiro;

public sealed record ResultadoTetoRotativo(double ValorOriginal, double EncargosCobrados, double Limite, double Excedente)
{
    public bool UltrapassouTeto => Excedente > 0.005;
}

/// <summary>
/// Regras do cartão (espaço E3).
/// - Teto: juros e encargos de rotativo e parcelamento da fatura limitados a 100% do valor original
///   (Lei 14.690/2023, Res. CMN 5.112/2023).
/// - Padrão de vulnerabilidade da Res. BCB 602: rotativo/parcelamento em 3 ou mais faturas numa janela de 6.
/// </summary>
public static class Cartao
{
    public static ResultadoTetoRotativo VerificarTeto(double valorOriginal, double encargosCobrados)
    {
        var limite = valorOriginal; // 100% do valor original
        return new ResultadoTetoRotativo(valorOriginal, encargosCobrados, limite, Math.Max(0, encargosCobrados - limite));
    }

    /// <param name="usouCreditoCaroPorFatura">Uma entrada por fatura, da mais antiga para a mais recente.</param>
    public static bool PadraoVulnerabilidade(IReadOnlyList<bool> usouCreditoCaroPorFatura, int janela = 6, int minimo = 3)
    {
        // Janela deslizante: qualquer sequência de até `janela` faturas consecutivas com `minimo` usos.
        var ultimoInicio = Math.Max(0, usouCreditoCaroPorFatura.Count - janela);
        for (var ini = 0; ini <= ultimoInicio; ini++)
            if (usouCreditoCaroPorFatura.Skip(ini).Take(janela).Count(x => x) >= minimo)
                return true;
        return false;
    }

    /// <summary>Saldo após n meses no rotativo, juros compostos simples ao mês. Útil para o "quanto você vai pagar se não sair".</summary>
    public static double SaldoRotativo(double saldoInicial, double taxaAmPct, int meses) =>
        saldoInicial * Math.Pow(1 + taxaAmPct / 100, meses);
}
