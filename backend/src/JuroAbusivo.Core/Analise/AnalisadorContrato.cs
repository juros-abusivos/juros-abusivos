using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;

namespace JuroAbusivo.Core.Analise;

/// <summary>
/// E1 — Raio-X do contrato. Recebe o contrato JÁ CONFIRMADO pelo usuário e devolve:
/// custo real (taxa implícita, CET, IOF), régua de mercado (múltiplo da média, reais acima da média,
/// posição entre os bancos) e sinais (E2). Sem LLM, sem rede além da fonte de taxas.
/// </summary>
public sealed class AnalisadorContrato(IFonteTaxasMercado mercado, ParametrosRegras? parametros = null)
{
    private readonly ParametrosRegras _p = parametros ?? new ParametrosRegras();

    public async Task<ResultadoAnalise> AnalisarAsync(ContratoExtraido c, DateOnly dataReferencia, CancellationToken ct = default)
    {
        Validar(c);

        var vencimentos = Price.Vencimentos(c.PrimeiroVencimento, c.NumeroParcelas);
        var dias = Price.DiasDesde(c.DataEmissao, vencimentos);
        var parcelas = Enumerable.Repeat(c.ValorParcela, c.NumeroParcelas).ToArray();

        // 1. Custo real
        var taxaEfetivaAm = Price.TaxaImplicitaAm(c.ValorTotalFinanciado, parcelas, dias);
        var cet = Cet.Calcular(c.ValorLiberado, parcelas, dias);
        var iofCorreto = Iof.Calcular(c.ValorTotalFinanciado, taxaEfetivaAm, c.DataEmissao, vencimentos, c.ValorParcela);
        var vencidas = vencimentos.Count(v => v <= dataReferencia);

        double? comprometimento = null;
        if (c.Cliente.RendaMensal is > 0)
        {
            var outras = c.Modalidade.EhConsignado() ? c.Cliente.ParcelasConsignadasExistentes ?? 0 : 0;
            comprometimento = (c.ValorParcela + outras) / c.Cliente.RendaMensal.Value * 100;
        }

        var calculo = new CalculoReal(
            TaxaEfetivaAm: taxaEfetivaAm,
            TaxaEfetivaAa: Taxas.MensalParaAnual(taxaEfetivaAm),
            CetRealAm: cet.Am,
            CetRealAa: cet.Aa,
            IofCorreto: Taxas.R2(iofCorreto),
            IofCobrado: c.Iof,
            TotalPagoPrevisto: Taxas.R2(parcelas.Sum()),
            ParcelasVencidasAteRef: vencidas,
            ComprometimentoRendaPct: comprometimento);

        // 2. Régua de mercado (mês da contratação)
        var referencia = await ReferenciaAsync(c, calculo, dias, vencidas, ct);

        // 3. Sinais
        var sinais = DetectorSinais.Detectar(c, calculo, referencia, _p);

        return new ResultadoAnalise(calculo, referencia, sinais, dataReferencia);
    }

    private async Task<ReferenciaMercado?> ReferenciaAsync(ContratoExtraido c, CalculoReal calc, int[] dias, int vencidas, CancellationToken ct)
    {
        var (ano, mes) = (c.DataEmissao.Year, c.DataEmissao.Month);
        var media = await mercado.MediaDaModalidadeAsync(c.Modalidade, ano, mes, ct);
        if (media is null) return null;

        var parcelaMedia = Taxas.R2(Price.ParcelaPorDias(c.ValorTotalFinanciado, media.TaxaAm, dias));
        var diferenca = c.ValorParcela - parcelaMedia;

        PosicaoNoMercado? posicao = null;
        var ranking = await mercado.TaxasPorInstituicaoAsync(c.Modalidade, ano, mes, ct);
        if (ranking.Count > 0)
        {
            var maisBaratas = ranking.Count(r => r.TaxaAm < calc.TaxaEfetivaAm);
            var percentilMaisCaras = 100.0 * (ranking.Count - maisBaratas) / ranking.Count;
            posicao = new PosicaoNoMercado(ranking.Count, percentilMaisCaras, ranking[0].Periodo);
        }

        return new ReferenciaMercado(
            Mes: $"{ano:0000}-{mes:00}",
            MediaAm: media.TaxaAm,
            MediaAa: Taxas.MensalParaAnual(media.TaxaAm),
            MultiploDaMedia: calc.TaxaEfetivaAm / media.TaxaAm,
            ParcelaSeFosseMedia: parcelaMedia,
            PagoAcimaDaMediaTotalPrevisto: Taxas.R2(Math.Max(0, diferenca * c.NumeroParcelas)),
            PagoAcimaDaMediaAteRef: Taxas.R2(Math.Max(0, diferenca * vencidas)),
            Fonte: media.Fonte,
            Posicao: posicao);
    }

    /// <summary>Teto de parcelas. Acima de ~95 mil, as datas dos vencimentos estouram o calendário e a API dava 500.</summary>
    public const int MaxParcelas = 600;

    /// <summary>Datas aceitas: de 1990 até dois anos depois de hoje. Fora disso, é erro de digitação ou de leitura.</summary>
    public static readonly DateOnly DataMinima = new(1990, 1, 1);
    public const int AnosAFrente = 2;

    private static void Validar(ContratoExtraido c)
    {
        var erros = new List<string>();
        var dataMaxima = DateOnly.FromDateTime(DateTime.Today).AddYears(AnosAFrente);
        if (c.NumeroParcelas <= 0) erros.Add("número de parcelas deve ser positivo");
        if (c.NumeroParcelas > MaxParcelas) erros.Add($"número de parcelas deve ser no máximo {MaxParcelas}");
        if (c.DataEmissao < DataMinima || c.DataEmissao > dataMaxima)
            erros.Add($"data de emissão deve estar entre {DataMinima:dd/MM/yyyy} e {dataMaxima:dd/MM/yyyy}");
        if (c.PrimeiroVencimento < DataMinima || c.PrimeiroVencimento > dataMaxima)
            erros.Add($"primeiro vencimento deve estar entre {DataMinima:dd/MM/yyyy} e {dataMaxima:dd/MM/yyyy}");
        if (c.ValorParcela <= 0) erros.Add("valor da parcela deve ser positivo");
        if (c.ValorLiberado <= 0) erros.Add("valor liberado deve ser positivo");
        if (c.ValorTotalFinanciado < c.ValorLiberado) erros.Add("valor total financiado não pode ser menor que o liberado");
        if (c.PrimeiroVencimento <= c.DataEmissao) erros.Add("primeiro vencimento deve ser depois da emissão");
        if (c.ValorParcela * c.NumeroParcelas <= c.ValorTotalFinanciado) erros.Add("soma das parcelas não cobre o valor financiado (taxa zero ou negativa)");
        if (erros.Count > 0) throw new ContratoInvalidoException(erros);
    }
}

public sealed class ContratoInvalidoException(IReadOnlyList<string> erros)
    : Exception("Contrato inválido: " + string.Join("; ", erros))
{
    public IReadOnlyList<string> Erros { get; } = erros;
}
