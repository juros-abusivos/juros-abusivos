using JuroAbusivo.Financeiro;

namespace JuroAbusivo.Testes;

public class FinanceiroTests
{
    private static readonly DateOnly Emissao = new(2026, 1, 1);

    [Fact]
    public void Price_com_periodos_de_30_dias_bate_com_formula_classica()
    {
        // R$ 10.000, 2% a.m., 12x → PMT = PV·i / (1 − (1+i)^−n) = 945,60
        var dias = Enumerable.Range(1, 12).Select(k => 30 * k).ToArray();
        var pmt = Price.ParcelaPorDias(10_000, 2.0, dias);
        Assert.Equal(945.60, Math.Round(pmt, 2), 2);
    }

    [Theory]
    [InlineData(1.85, 84)]
    [InlineData(3.89, 48)]
    [InlineData(19.50, 15)]
    public void Taxa_implicita_recupera_a_taxa_usada_na_parcela(double taxa, int n)
    {
        var venc = Price.Vencimentos(new DateOnly(2026, 2, 10), n);
        var dias = Price.DiasDesde(Emissao, venc);
        var pmt = Price.ParcelaPorDias(20_000, taxa, dias);
        var parcelas = Enumerable.Repeat(pmt, n).ToArray();
        Assert.Equal(taxa, Price.TaxaImplicitaAm(20_000, parcelas, dias), 6);
    }

    [Fact]
    public void Cet_sem_encargos_e_igual_a_taxa_de_juros()
    {
        // Sem tarifa, seguro ou IOF, o CET (base 365) é a mesma taxa expressa em outra convenção de dias.
        var dias = Enumerable.Range(1, 24).Select(k => 30 * k).ToArray();
        var pmt = Price.ParcelaPorDias(5_000, 3.0, dias);
        var cet = Cet.Calcular(5_000, Enumerable.Repeat(pmt, 24).ToArray(), dias);
        var esperadoAa = (Math.Pow(1.03, 365.0 / 30) - 1) * 100;
        Assert.Equal(esperadoAa, cet.Aa, 6);
    }

    [Fact]
    public void Encargos_embutidos_aumentam_o_cet()
    {
        var dias = Enumerable.Range(1, 24).Select(k => 30 * k).ToArray();
        var pmt = Price.ParcelaPorDias(5_500, 3.0, dias); // financiou 5.500, recebeu 5.000
        var parcelas = Enumerable.Repeat(pmt, 24).ToArray();
        var semEncargo = Cet.Calcular(5_500, parcelas, dias);
        var comEncargo = Cet.Calcular(5_000, parcelas, dias);
        Assert.True(comEncargo.Aa > semEncargo.Aa + 5);
    }

    [Fact]
    public void Conversao_mensal_anual_ida_e_volta()
    {
        // O BC publica o rotativo de set/2026 como 451,71% a.a. e 15,29% a.m. (mensal arredondado a partir do anual).
        Assert.Equal(15.29, Taxas.AnualParaMensal(451.71), 2);
        Assert.Equal(15.29, Taxas.AnualParaMensal(Taxas.MensalParaAnual(15.29)), 9);
    }

    [Fact]
    public void Iof_respeita_teto_de_365_dias()
    {
        // Uma única amortização que vence em 2 anos: alíquota diária limitada a 365 dias.
        var venc = new[] { Emissao.AddDays(730) };
        var pmt = Price.ParcelaPorDias(1_000, 0.0001, Price.DiasDesde(Emissao, venc));
        var iof = Iof.Calcular(1_000, 0.0001, Emissao, venc, pmt);
        Assert.Equal(1_000 * 0.0038 + 1_000 * 0.000082 * 365, iof, 1);
    }

    [Fact]
    public void Teto_do_rotativo_e_100_por_cento_do_valor_original()
    {
        Assert.False(Cartao.VerificarTeto(1_000, 999).UltrapassouTeto);
        var r = Cartao.VerificarTeto(1_000, 1_250);
        Assert.True(r.UltrapassouTeto);
        Assert.Equal(250, r.Excedente, 6);
    }

    [Theory]
    [InlineData(new[] { true, false, true, false, true, false }, true)]   // 3 em 6
    [InlineData(new[] { true, false, false, false, false, true }, false)] // 2 em 6
    [InlineData(new[] { true, true, false, false, false, false, false, true }, false)] // 3 usos, mas nunca na mesma janela de 6
    [InlineData(new[] { false, false, true, true, true }, true)]          // menos de 6 faturas
    public void Padrao_de_vulnerabilidade_da_res_602(bool[] faturas, bool esperado) =>
        Assert.Equal(esperado, Cartao.PadraoVulnerabilidade(faturas));

    [Fact]
    public void Soma_de_dinheiro_e_exata_onde_double_erra()
    {
        Assert.NotEqual(0.3, 0.1 + 0.2);              // o problema do double
        Assert.Equal(0.3, Dinheiro.Somar(0.1, 0.2));

        // 1.000 parcelas de R$ 0,10: em double a soma escorrega; em decimal dá R$ 100,00 exatos.
        var parcelas = Enumerable.Repeat(0.1, 1000).ToList();
        Assert.NotEqual(100.0, parcelas.Sum());
        Assert.Equal(100.0, Dinheiro.Somar(parcelas));
    }

    [Theory]
    [InlineData(2.675, 2.68)]  // em double, 2,675 é 2,67499999… e Taxas.R2 dá 2,67; o gerador Python dá 2,68
    [InlineData(1.005, 1.01)]
    [InlineData(-1.005, -1.01)]
    public void Centavos_arredondam_como_o_gerador_python(double valor, double esperado) =>
        Assert.Equal(esperado, Dinheiro.Somar(valor));

    [Fact]
    public void Diferenca_e_multiplicacao_em_centavos()
    {
        Assert.Equal(0.01, Dinheiro.Subtrair(1.11, 1.10));
        Assert.NotEqual(435.0, 4.35 * 100);                  // em double: 434.99999999999994
        Assert.Equal(435.0, Dinheiro.Multiplicar(4.35, 100));
    }
}
