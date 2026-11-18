using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Testes;

public class ComparadorExtracaoTests
{
    static ContratoExtraido Base(string arquivo = "CTR-002.json") =>
        Gabarito.Carregar(File.ReadAllText(Path.Combine(Dados.PastaSinteticos(), "gabarito", arquivo))).Contrato;

    static ComparacaoCampo Campo(ContratoExtraido esperado, ContratoExtraido obtido, string nome) =>
        ComparadorExtracao.Comparar(esperado, obtido).Single(c => c.Campo == nome);

    public static IEnumerable<object[]> Casos() => NormalizadorTests.Casos();

    [Theory]
    [MemberData(nameof(Casos))]
    public void Gabarito_contra_ele_mesmo_da_100_por_cento(string arquivo)
    {
        var c = Base(arquivo);
        var r = ComparadorExtracao.Comparar(c, c);
        Assert.All(r.Where(x => x.Aplicavel), x => Assert.True(x.Correto, $"{x.Campo}: {x.Esperado} x {x.Obtido}"));
        Assert.Contains(r, x => x.Aplicavel); // e há o que comparar
    }

    [Fact]
    public void Numero_tolera_centavo_mas_nao_dois()
    {
        var e = Base();
        Assert.True(Campo(e, e with { ValorParcela = e.ValorParcela + 0.01 }, "valor_parcela").Correto);
        Assert.False(Campo(e, e with { ValorParcela = e.ValorParcela + 0.02 }, "valor_parcela").Correto);
    }

    [Fact]
    public void Dois_vazios_nao_contam_e_valor_inventado_conta_como_erro()
    {
        var e = Base() with { CapitalizacaoMensalPactuada = null };
        Assert.False(Campo(e, e, "capitalizacao_mensal_pactuada").Aplicavel);

        var inventado = Campo(e, e with { CapitalizacaoMensalPactuada = true }, "capitalizacao_mensal_pactuada");
        Assert.True(inventado.Aplicavel);
        Assert.False(inventado.Correto);

        var faltou = Campo(e with { CapitalizacaoMensalPactuada = true }, e, "capitalizacao_mensal_pactuada");
        Assert.True(faltou.Aplicavel);
        Assert.False(faltou.Correto);
        Assert.Equal("∅", faltou.Obtido);
    }

    [Fact]
    public void Descricao_do_veiculo_com_ano_a_mais_vale_mas_outro_carro_nao()
    {
        var e = Base() with { Veiculo = new Veiculo("Chevrolet Onix 1.0 LT", false, "Laudo nº 123") };
        Assert.True(Campo(e, e with { Veiculo = e.Veiculo! with { Descricao = "CHEVROLET ONIX 1.0 LT 2019/2019" } }, "veiculo.descricao").Correto);
        Assert.False(Campo(e, e with { Veiculo = e.Veiculo! with { Descricao = "Hyundai HB20 1.0" } }, "veiculo.descricao").Correto);
    }

    [Fact]
    public void Laudo_compara_so_se_existe()
    {
        var e = Base() with { Veiculo = new Veiculo("Fiat Argo", false, "Laudo nº 123, vistoria em 10/11") };
        Assert.True(Campo(e, e with { Veiculo = e.Veiculo! with { LaudoAvaliacao = "laudo 123" } }, "veiculo.laudo_avaliacao").Correto);
        Assert.False(Campo(e, e with { Veiculo = e.Veiculo! with { LaudoAvaliacao = null } }, "veiculo.laudo_avaliacao").Correto);
    }

    [Fact]
    public void Tarifas_comparam_o_dicionario_inteiro_e_ignoram_zeros()
    {
        var e = Base() with { Tarifas = new() { ["cadastro"] = 999, ["avaliacao"] = 690 } };
        Assert.True(Campo(e, e with { Tarifas = new() { ["avaliacao"] = 690, ["cadastro"] = 999, ["registro"] = 0 } }, "tarifas").Correto);
        Assert.False(Campo(e, e with { Tarifas = new() { ["cadastro"] = 999 } }, "tarifas").Correto);
        Assert.False(Campo(e, e with { Tarifas = new() { ["cadastro"] = 999, ["avaliacao"] = 690, ["registro"] = 349 } }, "tarifas").Correto);
    }

    [Fact]
    public void Cnpj_ignora_pontuacao()
    {
        var e = Base() with { Instituicao = new Instituicao("Banco X", "43.860.227/0001-20") };
        Assert.True(Campo(e, e with { Instituicao = new Instituicao("Banco X", "43860227000120") }, "instituicao.cnpj").Correto);
        Assert.False(Campo(e, e with { Instituicao = new Instituicao("Banco X", "43.860.227/0001-21") }, "instituicao.cnpj").Correto);
    }

    [Theory]
    [InlineData("Crédito, Financiamento e Investimento S.A.", "credito financiamento e investimento s a")]
    [InlineData("  ", null)]
    [InlineData("Ford Ka SE 1.0", "ford ka se 1 0")]
    public void Normalizar_tira_acento_pontuacao_e_caixa(string entrada, string? esperado) =>
        Assert.Equal(esperado, ComparadorExtracao.Normalizar(entrada));
}
