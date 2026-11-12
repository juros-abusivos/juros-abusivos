using System.Text.Json.Nodes;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Sinteticos;

/// <summary>Um contrato sintético: o que está impresso (entrada) e o que o motor deve achar (gabarito).</summary>
public sealed record CasoGabarito(
    string Id,
    ContratoExtraido Contrato,
    double TaxaEfetivaAm,
    double CetRealAa,
    double MultiploDaMedia,
    double PagoAcimaTotal,
    double PagoAcimaAteRef,
    IReadOnlySet<string> SinaisEsperados,
    DateOnly DataReferencia);

/// <summary>Lê dados/sinteticos/gabarito/CTR-xxx.json (formato do gerador Python).</summary>
public static class Gabarito
{
    public static IReadOnlyList<CasoGabarito> CarregarPasta(string pasta) =>
        Directory.GetFiles(pasta, "CTR-*.json").OrderBy(f => f).Select(f => Carregar(File.ReadAllText(f))).ToList();

    public static CasoGabarito Carregar(string json)
    {
        var raiz = JsonNode.Parse(json)!;
        var c = raiz["contrato_impresso"]!;
        var g = raiz["gabarito"]!;
        var v = c["valores"]!;
        var cond = c["condicoes"]!;
        var emissao = DateOnly.Parse(c["emissao"]!.GetValue<string>());

        var tarifas = v["tarifas"]!.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<double>());

        Seguro? seguro = c["seguro"] is JsonObject s
            ? new Seguro(s["premio"]!.GetValue<double>(), s["seguradora"]?.GetValue<string>(), s["optou"]!.GetValue<bool>(), s["termo_apartado"]!.GetValue<bool>())
            : null;

        Veiculo? veiculo = c["veiculo"] is JsonObject ve
            ? new Veiculo(ve["descricao"]?.GetValue<string>(), ve["zero_km"]!.GetValue<bool>(), ve["laudo"]?.GetValue<string>())
            : null;

        var emitente = c["emitente"]!;
        DateOnly? desde = null;
        if (emitente["cliente_desde"]?.GetValue<string>() is { Length: 7 } mmaaaa)
            desde = new DateOnly(int.Parse(mmaaaa[3..]), int.Parse(mmaaaa[..2]), 1);
        var existentes = (c["beneficio"] ?? c["vinculo"])?["consignados_existentes"]?.GetValue<double>();

        var plantadas = g["irregularidades_plantadas"]!.AsArray().Select(x => x!.GetValue<string>()).ToHashSet();

        var contrato = new ContratoExtraido
        {
            Instituicao = new Instituicao(c["instituicao"]!["razao"]!.GetValue<string>(), c["instituicao"]!["cnpj"]?.GetValue<string>()),
            Modalidade = ParseModalidade(c["modalidade"]!.GetValue<string>()),
            DataEmissao = emissao,
            PrimeiroVencimento = DateOnly.Parse(cond["primeiro_vencimento"]!.GetValue<string>()),
            NumeroParcelas = cond["n_parcelas"]!.GetValue<int>(),
            ValorParcela = cond["valor_parcela"]!.GetValue<double>(),
            ValorLiberado = v["valor_liberado"]!.GetValue<double>(),
            ValorTotalFinanciado = v["valor_total_financiado"]!.GetValue<double>(),
            Iof = v["iof"]!.GetValue<double>(),
            Tarifas = tarifas,
            Seguro = seguro,
            TaxaJurosAmDeclarada = cond["taxa_am_declarada"]?.GetValue<double>(),
            TaxaJurosAaDeclarada = cond["taxa_aa_declarada"]?.GetValue<double>(),
            CetAmDeclarado = cond["cet_am_declarado"]?.GetValue<double>(),
            CetAaDeclarado = cond["cet_aa_declarado"]?.GetValue<double>(),
            // O JSON não traz a cláusula; no PDF ela está na cláusula 2 ("capitalizados mensalmente").
            // A extração real deve ler isso do texto. Aqui derivamos do que foi plantado.
            CapitalizacaoMensalPactuada = !plantadas.Contains("capitalizacao_nao_pactuada"),
            Veiculo = veiculo,
            Cliente = new Cliente(emitente["renda_mensal"]?.GetValue<double>(), desde, existentes),
        };

        var calc = g["calculo_real"]!;
        var refm = g["referencia_mercado"]!;
        return new CasoGabarito(
            Id: c["id"]!.GetValue<string>(),
            Contrato: contrato,
            TaxaEfetivaAm: calc["taxa_efetiva_am"]!.GetValue<double>(),
            CetRealAa: calc["cet_real_aa"]!.GetValue<double>(),
            MultiploDaMedia: refm["multiplo_da_media"]!.GetValue<double>(),
            PagoAcimaTotal: refm["pago_acima_da_media_total_previsto"]!.GetValue<double>(),
            PagoAcimaAteRef: refm["pago_acima_da_media_ate_ref"]!.GetValue<double>(),
            SinaisEsperados: g["sinais_esperados"]!.AsArray().Select(x => x!["codigo"]!.GetValue<string>()).ToHashSet(),
            DataReferencia: DateOnly.Parse(refm["data_referencia"]!.GetValue<string>()));
    }

    public static Modalidade ParseModalidade(string snake)
    {
        var pascal = string.Concat(snake.Split('_').Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
        return Enum.Parse<Modalidade>(pascal);
    }
}
