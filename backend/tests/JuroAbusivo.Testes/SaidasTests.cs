using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Saidas;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Testes;

public class SaidasTests
{
    private static readonly DateOnly DentroDoPrazo = new(2026, 8, 1);

    [Fact]
    public void Desenrola_elegivel_no_caso_tipico()
    {
        var d = new DividaParaDesenrola(Modalidade.CartaoRotativo, new DateOnly(2025, 10, 1), 120);
        var r = Desenrola.Verificar(d, 3_000, DentroDoPrazo);
        Assert.True(r.Elegivel);
        Assert.Empty(r.Motivos);
    }

    [Fact]
    public void Desenrola_lista_todos_os_motivos_de_inelegibilidade()
    {
        var d = new DividaParaDesenrola(Modalidade.ConsignadoInss, new DateOnly(2026, 3, 1), 30);
        var r = Desenrola.Verificar(d, 9_000, DentroDoPrazo);
        Assert.False(r.Elegivel);
        Assert.Equal(4, r.Motivos.Count); // modalidade, data, atraso, renda
    }

    [Fact]
    public void Desenrola_depois_do_prazo_de_adesao_nao_e_elegivel()
    {
        var d = new DividaParaDesenrola(Modalidade.CartaoRotativo, new DateOnly(2025, 10, 1), 120);
        var r = Desenrola.Verificar(d, 3_000, new DateOnly(2026, 11, 11));
        Assert.False(r.Elegivel);
        Assert.Contains(r.Motivos, m => m.Contains("prazo de adesão"));
    }

    [Fact]
    public void Portabilidade_so_oferece_quem_cobra_menos_e_ignora_taxa_promocional()
    {
        var caso = Gabarito.Carregar(File.ReadAllText(Path.Combine(Dados.PastaSinteticos(), "gabarito", "CTR-002.json")));
        var ranking = new[] { 0.42, 1.2, 1.5, 1.9, 2.4, 3.0, 4.5, 5.0 }
            .Select((t, k) => new TaxaInstituicao($"IF {k}", null, t, 0, k + 1, "teste")).ToList();

        var sim = Portabilidade.Simular(caso.Contrato, taxaEfetivaAm: 3.89, ranking, new DateOnly(2026, 11, 10));

        Assert.True(sim.DadosMockados);
        Assert.Equal(46, sim.ParcelasRestantes);
        Assert.DoesNotContain(sim.Ofertas, o => o.TaxaAm == 0.42); // quartil mais barato fica de fora
        Assert.All(sim.Ofertas, o => Assert.True(o.TaxaAm < 3.89 && o.NovaParcela < caso.Contrato.ValorParcela && o.EconomiaTotal > 0));
        Assert.Equal(1.5, sim.Ofertas[0].TaxaAm);
    }
}
