using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;
using static JuroAbusivo.Core.Formato;

namespace JuroAbusivo.Core.Analise;

/// <summary>
/// E1 + E2 — regras determinísticas. Cada sinal cita a base (norma ou súmula) e usa números do contrato.
/// Os códigos são os mesmos do gabarito (dados/sinteticos/gabarito), para medir precisão e recall.
/// </summary>
public static class DetectorSinais
{
    public static IReadOnlyList<Sinal> Detectar(ContratoExtraido c, CalculoReal calc, ReferenciaMercado? mercado, ParametrosRegras p)
    {
        var s = new List<Sinal>();
        var taxa = calc.TaxaEfetivaAm;

        // --- Régua de mercado (informativo: a média é referência, não teto) ---
        if (mercado is not null)
        {
            var m = mercado.MultiploDaMedia;
            var texto = $"Taxa efetiva {Pct(taxa)} a.m. é {Vezes(m)} a média do BC para a modalidade em {mercado.Mes[5..]}/{mercado.Mes[..4]} ({Pct(mercado.MediaAm)} a.m.).";
            const string baseMedia = "Comparação com a taxa média do BC (REsp 1.061.530/STJ: referência, não teto; Tema 1.378 pendente)";
            if (m >= p.Multiplo3) s.Add(new("taxa_3x_media", Gravidade.Alta, texto, baseMedia));
            else if (m >= p.Multiplo2) s.Add(new("taxa_2x_media", Gravidade.Alta, texto, baseMedia));
            else if (m >= p.Multiplo1) s.Add(new("taxa_1_5x_media", Gravidade.Media, texto, baseMedia));
        }

        if (c.Modalidade == Modalidade.ConsignadoInss && taxa > p.TetoConsignadoInssAm + p.ToleranciaTetoInssPp)
            s.Add(new("acima_teto_inss", Gravidade.Alta,
                $"Taxa efetiva {Pct(taxa)} a.m. acima do teto de {Pct(p.TetoConsignadoInssAm)} a.m. do consignado INSS.",
                "Teto definido pelo INSS após deliberação do CNPS (IN PRES/INSS 138/2022)"));

        // --- O que o contrato diz vs o que a parcela cobra ---
        if (c.TaxaJurosAmDeclarada is { } declarada && taxa - declarada > p.ToleranciaTaxaDivergentePp)
            s.Add(new("taxa_efetiva_divergente", Gravidade.Alta,
                $"O contrato declara {Pct(declarada)} a.m., mas a parcela de {Brl(c.ValorParcela)} só fecha com {Pct(taxa)} a.m.",
                "Dever de informação (CDC art. 6º, III, e art. 52) e Res. CMN 3.517/2007"));

        if (c.CetAmDeclarado is { } cetDecl && calc.CetRealAm - cetDecl > p.ToleranciaCetPp)
            s.Add(new("cet_declarado_menor_que_real", Gravidade.Alta,
                $"CET declarado {Pct(cetDecl)} a.m. / {Pct(c.CetAaDeclarado ?? Taxas.MensalParaAnual(cetDecl))} a.a.; CET real {Pct(calc.CetRealAm)} a.m. / {Pct(calc.CetRealAa)} a.a.",
                "Res. CMN 3.517/2007: o CET inclui juros, tributos, tarifas, seguros e demais despesas"));

        if (c.CapitalizacaoMensalPactuada == false && c.TaxaJurosAmDeclarada is { } am && c.TaxaJurosAaDeclarada is { } aa
            && Math.Abs(aa - 12 * am) < 0.05)
            s.Add(new("capitalizacao_nao_pactuada", Gravidade.Media,
                $"A taxa anual impressa ({Pct(aa)}) é 12x a mensal e não há cláusula de capitalização, mas as parcelas usam juros compostos (equivalente a {Pct(Taxas.MensalParaAnual(am))} a.a.).",
                "Súmulas 539 e 541/STJ: capitalização mensal exige pactuação expressa"));

        var excessoIof = c.Iof - calc.IofCorreto;
        if (c.Iof > 0 && excessoIof > p.ToleranciaIofReais && excessoIof > p.ToleranciaIofRelativa * calc.IofCorreto)
            s.Add(new("iof_acima_do_legal", Gravidade.Media,
                $"IOF cobrado {Brl(c.Iof)}; pela regra (0,38% + 0,0082% ao dia sobre cada amortização, até 365 dias) seria cerca de {Brl(calc.IofCorreto)}.",
                "Decreto 6.306/2007 (alíquotas para pessoa física)"));

        // --- Caça-encargos (E2) ---
        if (c.Seguro is { Optou: true, TermoApartado: false } seg)
            s.Add(new("seguro_sem_opcao", Gravidade.Media,
                $"Seguro prestamista de {Brl(seg.Premio)} contratado na própria CCB{(seg.Seguradora is null ? "" : $" ({seg.Seguradora})")}, sem termo separado nem opção de recusa.",
                "Tema 972/STJ (venda casada)"));

        if (c.Tarifas.TryGetValue(TiposTarifa.TituloCapitalizacao, out var titulo) && titulo > 0)
            s.Add(new("titulo_capitalizacao_embutido", Gravidade.Media,
                $"Título de capitalização de {Brl(titulo)} financiado junto com o empréstimo.",
                "CDC art. 39, I (venda casada)"));

        if (c.Tarifas.TryGetValue(TiposTarifa.Assistencia, out var assist) && assist > 0)
            s.Add(new("servico_acessorio_embutido", Gravidade.Baixa,
                $"Assistência de {Brl(assist)} incluída no valor financiado sem campo de aceite.",
                "CDC art. 39, I e III"));

        if (c.Tarifas.TryGetValue(TiposTarifa.Avaliacao, out var aval) && aval > 0 && c.Veiculo is { } v)
        {
            if (v.ZeroKm)
                s.Add(new("avaliacao_em_zero_km", Gravidade.Media,
                    $"Tarifa de avaliação de {Brl(aval)} cobrada em veículo 0 km.",
                    "Tema 958/STJ: a tarifa exige prova de que o serviço foi prestado"));
            else if (string.IsNullOrWhiteSpace(v.LaudoAvaliacao))
                s.Add(new("avaliacao_sem_laudo", Gravidade.Media,
                    $"Tarifa de avaliação de {Brl(aval)} sem laudo de vistoria identificado.",
                    "Tema 958/STJ: a tarifa exige prova de que o serviço foi prestado"));
        }

        if (c.Tarifas.TryGetValue(TiposTarifa.Cadastro, out var cad) && cad > 0 && c.Cliente.ClienteDesde is { } desde
            && new DateOnly(desde.Year, desde.Month, 1) < new DateOnly(c.DataEmissao.Year, c.DataEmissao.Month, 1))
            s.Add(new("cadastro_cliente_existente", Gravidade.Media,
                $"Tarifa de cadastro de {Brl(cad)} cobrada de cliente desde {desde.Month:00}/{desde.Year}.",
                "Súmula 566/STJ: tarifa de cadastro só no início do relacionamento"));

        if (c.Modalidade.EhConsignado() && calc.ComprometimentoRendaPct is { } margem && margem > p.MargemConsignavelPct)
            s.Add(new("margem_consignavel_excedida", Gravidade.Alta,
                $"Parcela de {Brl(c.ValorParcela)} + consignados existentes de {Brl(c.Cliente.ParcelasConsignadasExistentes ?? 0)} = {Pct(margem, 1)} da renda de {Brl(c.Cliente.RendaMensal ?? 0)} (limite de {Pct(p.MargemConsignavelPct, 0)}).",
                "Lei 10.820/2003 e regras do convênio (margem de 35% para empréstimo)"));

        return s;
    }
}
