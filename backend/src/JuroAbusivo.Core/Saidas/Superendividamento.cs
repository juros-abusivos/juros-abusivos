using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;
using static JuroAbusivo.Core.Formato;

namespace JuroAbusivo.Core.Saidas;

/// <summary>
/// Regras do plano de pagamento da Lei 14.181/2021 (superendividamento, CDC arts. 104-A e 104-B).
/// Ficam em appsettings ("Superendividamento") porque o mínimo existencial é contestado e pode mudar por decreto.
/// </summary>
public sealed record RegrasSuperendividamento
{
    /// <summary>Decreto 11.567/2023: R$ 600. Valor contestado (ADPFs no STF); por isso configurável.</summary>
    public double MinimoExistencial { get; init; } = 600;

    /// <summary>CDC art. 104-A: plano com prazo máximo de 5 anos.</summary>
    public int PrazoMaximoMeses { get; init; } = 60;

    /// <summary>
    /// CDC art. 104-A, §1º: dívidas de crédito com garantia real, financiamento imobiliário e crédito rural ficam
    /// fora da repactuação. Financiamento de veículo tem alienação fiduciária (garantia real).
    /// </summary>
    public Modalidade[] ModalidadesForaDoPlano { get; init; } = [Modalidade.AquisicaoVeiculos];
}

public sealed record DividaPlano(string Credor, Modalidade Modalidade, double Saldo, double ParcelaAtual);

public sealed record PedidoPlano(double RendaMensal, double DespesasEssenciais, IReadOnlyList<DividaPlano> Dividas, int? PrazoMaxMeses);

/// <param name="ForaDoPlano">Dívida excluída da repactuação por lei: continua com a parcela atual.</param>
public sealed record PropostaCredor(
    string Credor,
    Modalidade Modalidade,
    double Saldo,
    double ParcelaAtual,
    double ParcelaProposta,
    int PrazoMeses,
    bool ForaDoPlano);

/// <summary>Formato de PlanoSuperendividamento em frontend/src/api/tipos.ts (mais ForaDoPlano em cada proposta).</summary>
public sealed record PlanoSuperendividamento(
    double RendaMensal,
    double DespesasEssenciais,
    double MinimoExistencial,
    double DisponivelMensal,
    double ParcelasAtuaisTotal,
    double ComprometimentoAtualPct,
    int PrazoMeses,
    bool Viavel,
    IReadOnlyList<PropostaCredor> Propostas,
    IReadOnlyList<string> Observacoes);

/// <summary>
/// E4 — plano de pagamento para levar ao Procon, à Defensoria ou à audiência de conciliação (CDC art. 104-A).
/// Função pura: preserva o mínimo existencial, divide o que sobra entre os credores na proporção do saldo,
/// sem novos juros, em até 60 meses.
/// </summary>
public static class Superendividamento
{
    public static IReadOnlyList<string> Validar(PedidoPlano p, RegrasSuperendividamento? regras = null)
    {
        var r = regras ?? new RegrasSuperendividamento();
        var erros = new List<string>();
        if (p.RendaMensal < 0) erros.Add("A renda mensal não pode ser negativa.");
        if (p.DespesasEssenciais < 0) erros.Add("As despesas essenciais não podem ser negativas.");
        if (p.Dividas is not { Count: > 0 }) erros.Add("Informe pelo menos uma dívida.");
        else
            foreach (var (d, i) in p.Dividas.Select((d, i) => (d, i + 1)))
            {
                if (string.IsNullOrWhiteSpace(d.Credor)) erros.Add($"Dívida {i}: informe o credor.");
                if (d.Saldo <= 0) erros.Add($"Dívida {i}: o saldo precisa ser maior que zero.");
                if (d.ParcelaAtual < 0) erros.Add($"Dívida {i}: a parcela atual não pode ser negativa.");
            }
        if (p.PrazoMaxMeses is { } prazo && (prazo < 1 || prazo > r.PrazoMaximoMeses))
            erros.Add($"O prazo máximo precisa estar entre 1 e {r.PrazoMaximoMeses} meses (CDC art. 104-A).");
        return erros;
    }

    public static PlanoSuperendividamento Montar(PedidoPlano p, RegrasSuperendividamento? regras = null)
    {
        var r = regras ?? new RegrasSuperendividamento();
        if (Validar(p, r) is { Count: > 0 } erros) throw new ArgumentException(string.Join(" ", erros), nameof(p));

        var prazoMax = p.PrazoMaxMeses ?? r.PrazoMaximoMeses;
        bool ForaDoPlano(DividaPlano d) => r.ModalidadesForaDoPlano.Contains(d.Modalidade);
        // Where em vez de Except: duas dívidas iguais (mesmo credor e valores) são duas dívidas.
        var fora = p.Dividas.Where(ForaDoPlano).ToList();
        var dentro = p.Dividas.Where(d => !ForaDoPlano(d)).ToList();

        var parcelasAtuais = Dinheiro.Somar(p.Dividas.Select(d => d.ParcelaAtual));
        var parcelasFora = Dinheiro.Somar(fora.Select(d => d.ParcelaAtual));
        var preservado = Math.Max(p.DespesasEssenciais, r.MinimoExistencial);
        // As dívidas fora do plano continuam sendo pagas: a parcela delas sai antes da divisão.
        var disponivel = Math.Max(0, Dinheiro.Somar(p.RendaMensal, -preservado, -parcelasFora));
        var saldoPlano = Dinheiro.Somar(dentro.Select(d => d.Saldo));

        // Prazo: o menor número de meses que cabe no disponível, até o máximo.
        int prazo;
        bool viavel;
        if (saldoPlano == 0) (prazo, viavel) = (0, true);
        else if (disponivel <= 0) (prazo, viavel) = (prazoMax, false);
        else
        {
            var necessario = (int)Math.Ceiling(saldoPlano / disponivel - 1e-9);
            viavel = necessario <= prazoMax;
            prazo = viavel ? Math.Max(1, necessario) : prazoMax;
        }

        // Viável: cada credor recebe o saldo em parcelas iguais (fecha o saldo, sem pagar a mais).
        // Inviável: o disponível inteiro, na proporção do saldo; o resto é negociado na audiência.
        // Arredonda para baixo: com o arredondamento comum, 6 × R$ 55,56 passaria 3 centavos do saldo de R$ 333,33.
        double Proposta(DividaPlano d) =>
            prazo == 0 ? 0
            : viavel ? Centavos(d.Saldo / prazo)
            : Centavos(disponivel * d.Saldo / saldoPlano);

        var propostas = p.Dividas.Select(d => ForaDoPlano(d)
                ? new PropostaCredor(d.Credor, d.Modalidade, d.Saldo, d.ParcelaAtual, d.ParcelaAtual, 0, true)
                : new PropostaCredor(d.Credor, d.Modalidade, d.Saldo, d.ParcelaAtual, Proposta(d), prazo, false))
            .ToList();

        var observacoes = new List<string>
        {
            "Os valores propostos não incluem novos juros remuneratórios: a correção de cada dívida é negociada na audiência.",
        };
        if (viavel && prazo > 0)
            observacoes.Add($"As parcelas somam {Brl(Dinheiro.Somar(propostas.Where(x => !x.ForaDoPlano).Select(x => x.ParcelaProposta)))} por mês e quitam o saldo de {Brl(saldoPlano)} em {prazo} meses (a última parcela de cada credor ajusta os centavos). Pela lei, a primeira parcela pode vencer em até 180 dias da homologação do plano.");
        if (!viavel && disponivel > 0)
            observacoes.Add($"Mesmo em {prazoMax} meses, a renda disponível cobre {Math.Round(disponivel * prazo / saldoPlano * 100)}% do saldo total. Proponho que o restante seja tratado na audiência, com redução de juros e encargos já cobrados.");
        if (disponivel <= 0 && saldoPlano > 0)
            observacoes.Add("A renda não cobre as despesas essenciais. Procure a Defensoria Pública para orientação antes da audiência.");
        foreach (var d in fora)
            observacoes.Add($"{d.Credor} ({d.Modalidade.Nome()}) fica fora do plano: dívida com garantia real não entra na repactuação (CDC art. 104-A, §1º). A parcela de {Brl(d.ParcelaAtual)} continua e já foi descontada do disponível.");
        if (dentro.Count == 0)
            observacoes.Add("Nenhuma das dívidas informadas entra na repactuação da Lei 14.181.");

        return new PlanoSuperendividamento(
            p.RendaMensal,
            p.DespesasEssenciais,
            r.MinimoExistencial,
            disponivel,
            parcelasAtuais,
            p.RendaMensal > 0 ? Taxas.R2(parcelasAtuais / p.RendaMensal * 100) : 0,
            prazo,
            viavel,
            propostas,
            observacoes);
    }

    /// <summary>Trunca em centavos (o 1e-9 evita que 1450,00 vire 1449,99 por erro de ponto flutuante).</summary>
    private static double Centavos(double valor) => Math.Floor(valor * 100 + 1e-9) / 100;
}
