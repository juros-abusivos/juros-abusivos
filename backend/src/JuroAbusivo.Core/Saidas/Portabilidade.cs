using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;

namespace JuroAbusivo.Core.Saidas;

public sealed record OfertaPortabilidade(string Instituicao, double TaxaAm, double NovaParcela, double EconomiaTotal, double EconomiaMensal);

public sealed record SimulacaoPortabilidade(
    double SaldoDevedor,
    int ParcelasRestantes,
    double ParcelaAtual,
    IReadOnlyList<OfertaPortabilidade> Ofertas)
{
    /// <summary>Portabilidade real pelo Open Finance exige instituição autorizada pelo BC: aqui é simulação.</summary>
    public bool DadosMockados => true;
}

/// <summary>
/// E4 — simula trazer o saldo devedor atual para instituições com taxa menor, mantendo o prazo restante.
/// Usa as taxas por instituição da Olinda (ou semente). Não envia nada para banco nenhum.
/// </summary>
public static class Portabilidade
{
    /// <param name="ignorarQuartilMaisBarato">
    /// O topo do ranking costuma ser taxa promocional (montadora, 0 km) ou perfil de risco muito baixo.
    /// Prometer isso a quem está numa financeira de usados seria enganoso; por padrão, fica de fora.
    /// </param>
    public static SimulacaoPortabilidade Simular(ContratoExtraido c, double taxaEfetivaAm, IReadOnlyList<TaxaInstituicao> ranking, DateOnly hoje,
        int maxOfertas = 3, bool ignorarQuartilMaisBarato = true)
    {
        if (ignorarQuartilMaisBarato && ranking.Count >= 4)
            ranking = ranking.OrderBy(r => r.TaxaAm).Skip(ranking.Count / 4).ToList();

        var vencimentos = Price.Vencimentos(c.PrimeiroVencimento, c.NumeroParcelas);
        var tabela = Price.Tabela(c.ValorTotalFinanciado, taxaEfetivaAm, c.DataEmissao, vencimentos, c.ValorParcela);
        var pagas = tabela.Count(l => l.Vencimento <= hoje);
        var restantes = c.NumeroParcelas - pagas;
        var saldo = pagas == 0 ? c.ValorTotalFinanciado : tabela[pagas - 1].Saldo;

        if (restantes <= 0)
            return new SimulacaoPortabilidade(0, 0, c.ValorParcela, []);

        // Parcelas restantes com períodos de 30 dias a partir de hoje (aproximação suficiente para comparação).
        var dias = Enumerable.Range(1, restantes).Select(k => 30 * k).ToArray();
        var ofertas = ranking
            .Where(r => r.TaxaAm > 0 && r.TaxaAm < taxaEfetivaAm)
            .OrderBy(r => r.TaxaAm)
            .Take(maxOfertas)
            .Select(r =>
            {
                var nova = Taxas.R2(Price.ParcelaPorDias(saldo, r.TaxaAm, dias));
                var economiaMensal = Dinheiro.Subtrair(c.ValorParcela, nova);
                return new OfertaPortabilidade(r.Instituicao, r.TaxaAm, nova,
                    Dinheiro.Multiplicar(economiaMensal, restantes), economiaMensal);
            })
            .ToList();

        return new SimulacaoPortabilidade(saldo, restantes, c.ValorParcela, ofertas);
    }
}
