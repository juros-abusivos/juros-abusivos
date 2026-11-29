using System.Text.Json;
using System.Text.Json.Nodes;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;
using static JuroAbusivo.Extracao.NormalizadorResposta;

namespace JuroAbusivo.Extracao;

/// <summary>
/// Uma fatura lida de um PDF, antes de juntar com as outras.
/// <paramref name="PagamentoConhecido"/> = a própria fatura diz quanto foi pago (quadro "situação do pagamento").
/// Quando não diz, <see cref="ConsolidadorFaturas"/> procura na fatura do mês seguinte, que traz o
/// "pagamento recebido" e o "saldo financiado no rotativo" da fatura anterior.
/// </summary>
public sealed record FaturaLida(
    string Arquivo,
    string? Emissor,
    FaturaExtraida Fatura,
    bool PagamentoConhecido,
    double? PagamentoRecebidoAnterior,
    double? SaldoRotativoAnterior);

public sealed record RespostaFatura(FaturaLida? Lida, IReadOnlyList<string> Avisos, string? Erro);

/// <summary>
/// Converte a resposta do LLM (valores como impressos) em <see cref="FaturaExtraida"/>, aplicando as convenções
/// de forma determinística:
/// - mês de referência = mês do vencimento;
/// - fatura parcelada: valor_pago = total e saldo_rotativo = 0 (o saldo foi para o parcelamento);
/// - saldo do rotativo ausente: total − pago + multa + juros de mora.
/// Tolera números e datas em texto pt-BR, como o normalizador de contratos.
/// </summary>
public static class NormalizadorFatura
{
    private static readonly string[] Obrigatorios = ["vencimento", "total", "pagamento_minimo"];

    public static RespostaFatura Normalizar(string resposta, string arquivo)
    {
        var avisos = new List<string>();
        var bruto = RecortarJson(resposta);
        if (bruto is null) return new(null, avisos, "A resposta do LLM não contém um objeto JSON.");

        JsonObject o;
        try
        {
            o = JsonNode.Parse(bruto, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })?.AsObject()
                ?? throw new JsonException("vazio");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return new(null, avisos, $"JSON inválido na resposta do LLM: {e.Message}");
        }

        // Faixas plausíveis (segurança da saída): taxa ao mês até 100%, valores até R$ 10 milhões.
        double? Num(JsonNode? no, string campo) =>
            NumeroOuNull(no, $"{arquivo}: {campo}", avisos) is { } n
                ? Seguranca.Faixa(Math.Abs(n.GetValue<double>()), 0, campo.Contains("taxa") ? 100 : 10_000_000, $"{arquivo}: {campo}", avisos)
                : null;
        int? Inteiro(JsonNode? no, string campo) => Num(no, campo) is { } d ? (int)Math.Round(d) : null;

        var vencimento = DataOuNull(o["vencimento"], $"{arquivo}: vencimento", avisos)?.GetValue<string>();
        var total = Num(o["total"], "total");
        var minimo = Num(o["pagamento_minimo"], "pagamento_minimo");
        var lidos = new object?[] { vencimento, total, minimo };
        var faltando = Obrigatorios.Where((_, i) => lidos[i] is null).ToList();
        if (faltando.Count > 0)
            return new(null, avisos, $"O LLM não encontrou campos obrigatórios: {string.Join(", ", faltando)}.");

        ParcelamentoFatura? emCurso = null;
        if (o["parcelamento_em_curso"] is JsonObject pc && Num(pc["parcela"], "parcelamento_em_curso.parcela") is { } parcela
            && Inteiro(pc["numero"], "parcelamento_em_curso.numero") is { } numero && Inteiro(pc["de"], "parcelamento_em_curso.de") is { } de)
            emCurso = new ParcelamentoFatura(parcela, numero, de);

        var taxaRotativo = Num(o["taxa_rotativo_am"], "taxa_rotativo_am");
        if (taxaRotativo is null) avisos.Add($"{arquivo}: não achei a taxa do rotativo.");
        var taxaParcelamento = emCurso is null ? null : Num(o["taxa_parcelamento_am"], "taxa_parcelamento_am");

        // Situação do pagamento desta própria fatura.
        double multa = 0, mora = 0, valorPago = total!.Value, saldoRotativo = 0;
        var conhecido = false;
        if (o["situacao_pagamento"] is JsonObject s)
        {
            multa = Num(s["multa_mora"], "situacao_pagamento.multa_mora") ?? 0;
            mora = Num(s["juros_mora"], "situacao_pagamento.juros_mora") ?? 0;
            var pago = Num(s["valor_pago"], "situacao_pagamento.valor_pago");
            var enviado = Num(s["saldo_enviado_rotativo"], "situacao_pagamento.saldo_enviado_rotativo");
            if (s["parcelamento_contratado"] is JsonObject)
            {
                (valorPago, saldoRotativo, conhecido) = (total.Value, 0, true);
            }
            else if (pago is not null || enviado is not null)
            {
                valorPago = pago ?? Taxas.R2(total.Value - enviado!.Value + multa + mora);
                saldoRotativo = enviado ?? Taxas.R2(Math.Max(0, total.Value - pago!.Value + multa + mora));
                conhecido = true;
            }
        }

        var fatura = new FaturaExtraida
        {
            Mes = vencimento![..7],
            Vencimento = DateOnly.Parse(vencimento),
            Total = total.Value,
            PagamentoMinimo = minimo!.Value,
            ValorPago = valorPago,
            SaldoRotativo = saldoRotativo,
            JurosRotativo = Num(o["juros_rotativo"], "juros_rotativo") ?? 0,
            Iof = Num(o["iof"], "iof") ?? 0,
            MultaMora = multa,
            JurosMora = mora,
            ParcelamentoFatura = emCurso,
            TaxaRotativoAm = taxaRotativo ?? 0,
            TaxaParcelamentoAm = taxaParcelamento,
        };

        // Texto livre que volta do modelo: limpo e limitado (aparece na tela e na contestação enviada ao banco).
        var emissor = o["emissor"] is JsonValue ev && ev.TryGetValue<string>(out var nome)
            ? Seguranca.LimparTexto(nome, 120, $"{arquivo}: emissor", avisos) : null;
        return new(new FaturaLida(arquivo, emissor, fatura, conhecido,
            Num(o["pagamento_recebido_fatura_anterior"], "pagamento_recebido_fatura_anterior"),
            Num(o["saldo_rotativo_anterior"], "saldo_rotativo_anterior")), avisos, null);
    }
}
