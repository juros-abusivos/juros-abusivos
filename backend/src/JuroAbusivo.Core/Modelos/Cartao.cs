namespace JuroAbusivo.Core.Modelos;

// Espaço E3 — cartão de crédito. Formato igual a frontend/src/api/tipos.ts (JSON em snake_case).

/// <summary>Parcelamento da fatura que cobra parcela neste mês (Numero = qual parcela, De = total de parcelas).</summary>
public sealed record ParcelamentoFatura(double Parcela, int Numero, int De);

/// <summary>Uma fatura mensal, como sai da extração (ou do gabarito sintético).</summary>
public sealed record FaturaExtraida
{
    /// <summary>Mês de referência, "AAAA-MM" (o mês do vencimento).</summary>
    public required string Mes { get; init; }
    public DateOnly Vencimento { get; init; }
    public double Total { get; init; }
    public double PagamentoMinimo { get; init; }
    /// <summary>No mês em que a fatura é parcelada, igual ao total.</summary>
    public double ValorPago { get; init; }
    /// <summary>Parte da fatura que não foi paga e entrou no rotativo (inclui multa e juros de mora).</summary>
    public double SaldoRotativo { get; init; }
    public double JurosRotativo { get; init; }
    public double Iof { get; init; }
    public double MultaMora { get; init; }
    public double JurosMora { get; init; }
    public ParcelamentoFatura? ParcelamentoFatura { get; init; }
    public double TaxaRotativoAm { get; init; }
    public double? TaxaParcelamentoAm { get; init; }
}

/// <summary>Faturas de um mesmo cartão, para a demo (GET /api/cartao/exemplos).</summary>
public sealed record ConjuntoFaturas(
    string Id,
    string Titulo,
    string Descricao,
    string Emissor,
    double RendaMensal,
    IReadOnlyList<FaturaExtraida> Faturas);

public sealed record PedidoAnaliseCartao(string Emissor, IReadOnlyList<FaturaExtraida> Faturas);

public enum CodigoSaidaCartao
{
    FicarNoRotativo,
    ContinuarParcelamento,
    ParcelamentoFatura,
    CreditoPessoal,
    Portabilidade,
    ConsignadoClt,
}

public sealed record SaidaCartao(
    CodigoSaidaCartao Codigo,
    string Nome,
    double TaxaAm,
    int PrazoMeses,
    double Parcela,
    double CustoTotal,
    double Economia,
    string Observacao,
    bool Recomendada);

/// <summary>Teto de 100% do valor original (Lei 14.690/2023, Res. CMN 5.112/2023).</summary>
public sealed record TetoCartao(
    double ValorOriginal,
    double EncargosCobrados,
    double Limite,
    double Excedente,
    bool Ultrapassou,
    string? DesdeMes);

/// <summary>Padrão de uso de crédito caro da Res. BCB 602/2026.</summary>
public sealed record VulnerabilidadeCartao(
    bool Padrao,
    int FaturasComCreditoCaro,
    int Janela,
    int Minimo,
    IReadOnlyList<string> MesesComCreditoCaro);

/// <param name="Referencia">O que acontece se nada mudar. Base da economia das saídas.</param>
/// <param name="Saidas">Alternativas para quitar o saldo, da mais barata para a mais cara.</param>
public sealed record AnaliseCartao(
    string Emissor,
    double SaldoAtual,
    TetoCartao Teto,
    VulnerabilidadeCartao Vulnerabilidade,
    SaidaCartao? Referencia,
    IReadOnlyList<SaidaCartao> Saidas,
    IReadOnlyList<Sinal> Sinais);
