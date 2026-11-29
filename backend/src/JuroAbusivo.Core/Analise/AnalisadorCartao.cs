using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;
using static JuroAbusivo.Core.Formato;

namespace JuroAbusivo.Core.Analise;

/// <summary>
/// Taxas e limites do cartão. Ficam em appsettings ("Cartao") para trocar pelas médias do BC sem recompilar.
/// Padrão: médias PF de set/2026, as mesmas do gerador de faturas sintéticas (dados/sinteticos/gerador/faturas.py).
/// As médias de rotativo, parcelamento, crédito pessoal e consignado CLT são do SGS de setembro de 2026.
/// </summary>
public sealed record ParametrosCartao
{
    public double TaxaRotativoAm { get; init; } = 15.29;
    public double TaxaParcelamentoAm { get; init; } = 9.37;
    public double TaxaCreditoPessoalAm { get; init; } = 6.42;
    /// <summary>Banco entre os 25% mais baratos que atendem o perfil (aproximação).</summary>
    public double TaxaCreditoPessoalBaratoAm { get; init; } = 4.2;
    public double TaxaConsignadoCltAm { get; init; } = 3.75;
    /// <summary>Prazo das saídas quando a dívida está no rotativo.</summary>
    public int PrazoSaidasMeses { get; init; } = 12;
    /// <summary>Res. BCB 602: crédito caro em pelo menos <see cref="MinimoVulnerabilidade"/> de <see cref="JanelaVulnerabilidade"/> faturas.</summary>
    public int JanelaVulnerabilidade { get; init; } = 6;
    public int MinimoVulnerabilidade { get; init; } = 3;
}

/// <summary>
/// E3 — raio-x do cartão. Regras em docs/API-FRONT.md (grupo cartao); gabarito em dados/sinteticos/faturas.
/// Todo número sai daqui: nada vem do LLM.
/// </summary>
public sealed class AnalisadorCartao(ParametrosCartao? parametros = null)
{
    private readonly ParametrosCartao _p = parametros ?? new ParametrosCartao();

    public AnaliseCartao Analisar(string emissor, IReadOnlyList<FaturaExtraida> faturas)
    {
        if (faturas.Count == 0) throw new ArgumentException("Envie pelo menos uma fatura.", nameof(faturas));
        var fs = faturas.OrderBy(f => f.Mes, StringComparer.Ordinal).ToList();
        var ultima = fs[^1];

        // Teto de 100%: encargos desde que a dívida entrou no rotativo, contra o valor que entrou.
        var k = fs.FindIndex(f => f.SaldoRotativo > 0);
        var valorOriginal = k >= 0 ? fs[k].SaldoRotativo : 0;
        var encargos = k >= 0 ? Taxas.R2(fs.Skip(k + 1).Sum(f => f.JurosRotativo + f.Iof + f.MultaMora + f.JurosMora)) : 0;
        var teto = Cartao.VerificarTeto(valorOriginal, encargos);
        var excedente = Taxas.R2(teto.Excedente);

        // Res. BCB 602: conta a fatura que foi para o rotativo ou em que um parcelamento começou (parcela 1),
        // não cada mês de um parcelamento já em curso.
        var janela = fs.TakeLast(_p.JanelaVulnerabilidade).ToList();
        var usouCreditoCaro = janela.Select(f => f.SaldoRotativo > 0 || f.ParcelamentoFatura?.Numero == 1).ToList();
        var caras = janela.Where((_, i) => usouCreditoCaro[i]).ToList();
        var padrao = Cartao.PadraoVulnerabilidade(usouCreditoCaro, _p.JanelaVulnerabilidade, _p.MinimoVulnerabilidade);

        // Saldo do parcelamento = valor presente das parcelas que faltam (o que se quita hoje).
        var pf = ultima.ParcelamentoFatura;
        var faltam = pf is null ? 0 : pf.De - pf.Numero;
        var saldoParcelado = pf is null ? 0 : Taxas.R2(Price.ValorPresente(pf.Parcela, _p.TaxaParcelamentoAm, faltam));
        var saldo = Taxas.R2(ultima.SaldoRotativo + saldoParcelado);

        var sinais = new List<Sinal>();
        if (excedente > 0)
            sinais.Add(new("teto_rotativo_ultrapassado", Gravidade.Alta,
                $"Desde {MesExtenso(fs[k].Mes)}, os juros e encargos somam {Brl(encargos)}, acima do valor original de {Brl(valorOriginal)}. Os {Brl(excedente)} a mais passam do teto legal.",
                "Lei 14.690/2023 e Res. CMN 5.112/2023: juros e encargos do rotativo e do parcelamento limitados a 100% do valor original"));
        if (padrao)
            sinais.Add(new("padrao_vulnerabilidade", Gravidade.Media,
                $"Você usou rotativo ou parcelamento em {caras.Count} das últimas {janela.Count} faturas. A partir de 31/03/2027, o banco só poderá te oferecer renegociação, portabilidade ou troca por crédito mais barato.",
                "Res. BCB 602/2026 (cliente em situação de vulnerabilidade)"));

        SaidaCartao? referencia = null;
        IReadOnlyList<SaidaCartao> saidas = [];
        if (saldo > 0) (referencia, saidas) = Saidas(saldo, ultima, valorOriginal, encargos, excedente);

        return new AnaliseCartao(
            emissor,
            saldo,
            new TetoCartao(valorOriginal, encargos, teto.Limite, excedente, excedente > 0, k >= 0 ? fs[k].Mes : null),
            new VulnerabilidadeCartao(padrao, caras.Count, janela.Count, _p.MinimoVulnerabilidade, caras.Select(f => f.Mes).ToList()),
            referencia,
            saidas,
            sinais);
    }

    private (SaidaCartao Referencia, List<SaidaCartao> Saidas) Saidas(
        double saldo, FaturaExtraida ultima, double valorOriginal, double encargos, double excedente)
    {
        var soParcelamento = ultima.SaldoRotativo == 0 && ultima.ParcelamentoFatura is not null;
        SaidaCartao referencia;
        int n;
        if (soParcelamento)
        {
            var p = ultima.ParcelamentoFatura!;
            n = p.De - p.Numero;
            referencia = new(CodigoSaidaCartao.ContinuarParcelamento, "Continuar no parcelamento", _p.TaxaParcelamentoAm, n,
                p.Parcela, Taxas.R2(p.Parcela * n), 0, $"Faltam {n} parcelas de {Brl(p.Parcela)}.", false);
        }
        else
        {
            n = _p.PrazoSaidasMeses;
            // O teto limita o que ainda pode ser cobrado sobre esta dívida.
            var folgaTeto = Math.Max(0, valorOriginal - encargos);
            var juros = Taxas.R2(Math.Min(Cartao.SaldoRotativo(saldo, _p.TaxaRotativoAm, n) - saldo, folgaTeto));
            referencia = new(CodigoSaidaCartao.FicarNoRotativo, "Continuar no rotativo", _p.TaxaRotativoAm, n,
                Taxas.R2((saldo + juros) / n), Taxas.R2(saldo + juros), 0,
                excedente > 0
                    ? $"O teto já foi atingido: novos encargos sobre esta dívida são indevidos. Conteste os {Brl(excedente)} cobrados a mais."
                    : $"O teto de 100% limita os encargos que ainda podem ser cobrados a {Brl(folgaTeto)}.",
                false);
        }

        var baseCusto = referencia.CustoTotal;
        SaidaCartao Opcao(CodigoSaidaCartao codigo, string nome, double taxa, string observacao)
        {
            var parcela = Taxas.R2(Price.Parcela(saldo, taxa, n));
            var custo = Taxas.R2(parcela * n);
            return new(codigo, nome, taxa, n, parcela, custo, Taxas.R2(baseCusto - custo), observacao, false);
        }

        var saidas = new List<SaidaCartao>();
        if (!soParcelamento)
            saidas.Add(Opcao(CodigoSaidaCartao.ParcelamentoFatura, "Parcelamento da fatura", _p.TaxaParcelamentoAm,
                "Oferecido pelo próprio emissor do cartão."));
        saidas.Add(Opcao(CodigoSaidaCartao.CreditoPessoal, "Crédito pessoal (média do mercado)", _p.TaxaCreditoPessoalAm,
            "Taxa média do mercado; seu banco pode cobrar mais ou menos."));
        saidas.Add(Opcao(CodigoSaidaCartao.Portabilidade, "Crédito pessoal em banco mais barato", _p.TaxaCreditoPessoalBaratoAm,
            "Taxa de um banco entre os 25% mais baratos que atendem perfis como o seu."));
        saidas.Add(Opcao(CodigoSaidaCartao.ConsignadoClt, "Consignado CLT", _p.TaxaConsignadoCltAm,
            "Só para quem tem carteira assinada. A parcela é descontada do salário."));

        // Recomendada = a mais barata, sem o consignado CLT (exige carteira assinada), e só se economizar de verdade.
        // Com o teto atingido, ficar no rotativo custa só o saldo: nenhuma troca economiza e nada é recomendado (DT-02).
        var melhor = saidas.Where(s => s.Codigo != CodigoSaidaCartao.ConsignadoClt && s.Economia > 0).MinBy(s => s.CustoTotal);
        if (melhor is not null) saidas[saidas.IndexOf(melhor)] = melhor with { Recomendada = true };
        return (referencia, saidas.OrderBy(s => s.CustoTotal).ToList());
    }
}
