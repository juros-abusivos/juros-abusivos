using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Saidas;

namespace JuroAbusivo.Testes;

/// <summary>Plano de pagamento da Lei 14.181. Valores esperados calculados à mão em cada caso.</summary>
public class SuperendividamentoTests
{
    /// <summary>O exemplo da tela do front (frontend/src/paginas/Superendividamento.tsx).</summary>
    private static readonly PedidoPlano ExemploDaTela = new(3800, 2350,
    [
        new("Banco Fictício Alfa", Modalidade.CartaoRotativo, 6800, 1020),
        new("Financeira Fictícia Delta", Modalidade.CreditoPessoalNaoConsignado, 9400, 880),
        new("Banco Fictício Beta", Modalidade.ChequeEspecial, 2100, 420),
        new("Banco Digital Fictício Zeta", Modalidade.ConsignadoClt, 7300, 610),
    ], null);

    [Fact]
    public void Exemplo_da_tela_quita_em_18_meses_sem_pagar_a_mais()
    {
        var p = Superendividamento.Montar(ExemploDaTela);

        Assert.Equal(1450, p.DisponivelMensal);          // 3800 − 2350
        Assert.Equal(18, p.PrazoMeses);                  // ceil(25600 / 1450) = ceil(17,66)
        Assert.True(p.Viavel);
        Assert.Equal(2930, p.ParcelasAtuaisTotal);
        Assert.Equal(77.11, p.ComprometimentoAtualPct);  // 2930 / 3800
        Assert.Equal([377.77, 522.22, 116.66, 405.55], p.Propostas.Select(x => x.ParcelaProposta)); // saldo / 18, para baixo
        Assert.All(p.Propostas, x => Assert.Equal(18, x.PrazoMeses));

        // Cabe no disponível e quita o saldo (diferença só de arredondamento de centavos).
        Assert.True(p.Propostas.Sum(x => x.ParcelaProposta) <= p.DisponivelMensal);
        Assert.Equal(25600, p.Propostas.Sum(x => x.ParcelaProposta * 18), 0.5);
    }

    [Fact]
    public void Minimo_existencial_vale_quando_as_despesas_sao_menores()
    {
        var p = Superendividamento.Montar(new(1000, 300, [new("X", Modalidade.CartaoRotativo, 2000, 200)], null));
        Assert.Equal(600, p.MinimoExistencial);
        Assert.Equal(400, p.DisponivelMensal); // 1000 − max(300, 600)
        Assert.Equal(5, p.PrazoMeses);
    }

    [Fact]
    public void Minimo_existencial_e_configuravel()
    {
        var p = Superendividamento.Montar(new(2000, 300, [new("X", Modalidade.CartaoRotativo, 2000, 200)], null),
            new RegrasSuperendividamento { MinimoExistencial = 1000 });
        Assert.Equal(1000, p.DisponivelMensal);
        Assert.Equal(1000, p.MinimoExistencial);
    }

    [Fact]
    public void Saldo_que_nao_cabe_em_60_meses_divide_o_disponivel_e_diz_quanto_cobre()
    {
        var p = Superendividamento.Montar(new(2000, 1000,
            [new("A", Modalidade.CreditoPessoalNaoConsignado, 75000, 2500), new("B", Modalidade.CartaoRotativo, 25000, 900)], null));

        Assert.False(p.Viavel);
        Assert.Equal(60, p.PrazoMeses);
        Assert.Equal([750, 250], p.Propostas.Select(x => x.ParcelaProposta)); // 1000 × 75% e × 25%
        Assert.Contains(p.Observacoes, o => o.Contains("cobre 60% do saldo total")); // 1000 × 60 / 100000
    }

    [Fact]
    public void Prazo_maximo_menor_e_respeitado()
    {
        var p = Superendividamento.Montar(ExemploDaTela with { PrazoMaxMeses = 12 });
        Assert.False(p.Viavel);
        Assert.Equal(12, p.PrazoMeses);
        Assert.Equal(1450, p.Propostas.Sum(x => x.ParcelaProposta), 0.02);
    }

    [Fact]
    public void Renda_que_nao_cobre_as_despesas_nao_propoe_parcela_e_orienta_a_defensoria()
    {
        var p = Superendividamento.Montar(new(500, 800, [new("X", Modalidade.CartaoRotativo, 3000, 300)], null));
        Assert.Equal(0, p.DisponivelMensal);
        Assert.False(p.Viavel);
        Assert.Equal(0, p.Propostas[0].ParcelaProposta);
        Assert.Contains(p.Observacoes, o => o.Contains("Defensoria Pública"));
    }

    [Fact]
    public void Financiamento_de_veiculo_fica_fora_e_sua_parcela_sai_do_disponivel()
    {
        var p = Superendividamento.Montar(new(5000, 2000,
            [new("Financeira V", Modalidade.AquisicaoVeiculos, 30000, 1200), new("Banco C", Modalidade.CartaoRotativo, 6000, 900)], null));

        Assert.Equal(1800, p.DisponivelMensal); // 5000 − 2000 − 1200 do veículo
        Assert.Equal(4, p.PrazoMeses);          // 6000 / 1800 = 3,33 → 4
        var veiculo = p.Propostas[0];
        Assert.True(veiculo.ForaDoPlano);
        Assert.Equal(1200, veiculo.ParcelaProposta); // continua com a parcela atual
        Assert.Equal(0, veiculo.PrazoMeses);
        Assert.Equal(1500, p.Propostas[1].ParcelaProposta); // 6000 / 4
        Assert.Contains(p.Observacoes, o => o.Contains("Financeira V") && o.Contains("104-A, §1º"));
    }

    [Fact]
    public void So_dividas_fora_do_plano_nao_geram_proposta()
    {
        var p = Superendividamento.Montar(new(5000, 2000, [new("V", Modalidade.AquisicaoVeiculos, 30000, 1200)], null));
        Assert.Equal(0, p.PrazoMeses);
        Assert.Contains(p.Observacoes, o => o.Contains("Nenhuma das dívidas"));
    }

    [Fact]
    public void Dividas_iguais_contam_duas_vezes()
    {
        var d = new DividaPlano("X", Modalidade.CartaoRotativo, 1000, 100);
        var p = Superendividamento.Montar(new(3000, 2000, [d, d], null));
        Assert.Equal(2, p.Propostas.Count);
        Assert.Equal(2, p.PrazoMeses); // 2000 / 1000
    }

    [Theory]
    [InlineData(3800, 2350, 6800, 9400, 2100)]
    [InlineData(4100, 1900, 333.33, 12345.67, 89.9)]
    [InlineData(2600, 1200, 50000, 1, 7777.77)]
    public void Nunca_passa_do_disponivel_nem_paga_mais_que_o_saldo(double renda, double despesas, double s1, double s2, double s3)
    {
        var p = Superendividamento.Montar(new(renda, despesas,
            [new("A", Modalidade.CartaoRotativo, s1, 0), new("B", Modalidade.ChequeEspecial, s2, 0), new("C", Modalidade.CreditoPessoalNaoConsignado, s3, 0)], null));
        Assert.True(p.Propostas.Sum(x => x.ParcelaProposta) <= p.DisponivelMensal + 1e-9);
        foreach (var x in p.Propostas)
        {
            Assert.True(x.ParcelaProposta * x.PrazoMeses <= x.Saldo + 1e-9, $"{x.Credor} paga mais que o saldo");
            if (p.Viavel) Assert.True(x.Saldo - x.ParcelaProposta * x.PrazoMeses < 0.01 * x.PrazoMeses, $"{x.Credor} fica devendo mais que centavos");
        }
    }

    [Fact]
    public void Validacao_aponta_cada_problema()
    {
        var erros = Superendividamento.Validar(new(-1, 0, [new("", Modalidade.CartaoRotativo, 0, -5)], 61));
        Assert.Contains(erros, e => e.Contains("renda"));
        Assert.Contains(erros, e => e.Contains("credor"));
        Assert.Contains(erros, e => e.Contains("saldo"));
        Assert.Contains(erros, e => e.Contains("parcela atual"));
        Assert.Contains(erros, e => e.Contains("entre 1 e 60"));
        Assert.Throws<ArgumentException>(() => Superendividamento.Montar(new(1000, 0, [], null)));
    }
}
