using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

public class NormalizadorFaturaTests
{
    private const string RespostaTipica = """
        ```json
        {
          "emissor": "Banco Fictício Alfa",
          "vencimento": "10/04/2026",
          "total": "R$ 3.425,65",
          "pagamento_minimo": "R$ 513,85",
          "juros_rotativo": "R$ 428,12",
          "iof": "17,53",
          "taxa_rotativo_am": "15,29% a.m.",
          "parcelamento_em_curso": null,
          "taxa_parcelamento_am": null,
          "pagamento_recebido_fatura_anterior": "- R$ 600,00",
          "saldo_rotativo_anterior": "R$ 2.800,00",
          "situacao_pagamento": { "valor_pago": "R$ 513,85", "multa_mora": 0, "juros_mora": 0,
                                  "saldo_enviado_rotativo": "R$ 2.911,80", "parcelamento_contratado": null }
        }
        ```
        """;

    [Fact]
    public void Resposta_com_textos_pt_br_e_cercas_vira_fatura()
    {
        var r = NormalizadorFatura.Normalizar(RespostaTipica, "abril.pdf");
        Assert.Null(r.Erro);
        var f = r.Lida!.Fatura;
        Assert.Equal("2026-04", f.Mes);
        Assert.Equal(new DateOnly(2026, 4, 10), f.Vencimento);
        Assert.Equal(3425.65, f.Total);
        Assert.Equal(513.85, f.PagamentoMinimo);
        Assert.Equal(513.85, f.ValorPago);
        Assert.Equal(2911.80, f.SaldoRotativo);
        Assert.Equal(428.12, f.JurosRotativo);
        Assert.Equal(17.53, f.Iof);
        Assert.Equal(15.29, f.TaxaRotativoAm);
        Assert.Null(f.ParcelamentoFatura);
        Assert.True(r.Lida.PagamentoConhecido);
        Assert.Equal(600, r.Lida.PagamentoRecebidoAnterior); // "- R$ 600,00" vira positivo
        Assert.Equal("Banco Fictício Alfa", r.Lida.Emissor);
    }

    [Fact]
    public void Fatura_parcelada_tem_valor_pago_igual_ao_total_e_rotativo_zero()
    {
        const string resposta = """
            { "emissor": "X", "vencimento": "2026-06-10", "total": 3900, "pagamento_minimo": 585, "juros_rotativo": 0, "iof": 0,
              "taxa_rotativo_am": 15.29,
              "situacao_pagamento": { "valor_pago": 900, "multa_mora": 0, "juros_mora": 0, "saldo_enviado_rotativo": 0,
                                      "parcelamento_contratado": { "valor": 3000, "parcelas": 10, "parcela": 475.10 } } }
            """;
        var f = NormalizadorFatura.Normalizar(resposta, "junho.pdf").Lida!.Fatura;
        Assert.Equal(3900, f.ValorPago);
        Assert.Equal(0, f.SaldoRotativo);
    }

    [Fact]
    public void Saldo_do_rotativo_ausente_e_calculado_com_multa_e_mora()
    {
        const string resposta = """
            { "vencimento": "2026-05-10", "total": 1000, "pagamento_minimo": 150, "taxa_rotativo_am": 15,
              "situacao_pagamento": { "valor_pago": 100, "multa_mora": 1, "juros_mora": 0.5, "saldo_enviado_rotativo": null } }
            """;
        var f = NormalizadorFatura.Normalizar(resposta, "maio.pdf").Lida!.Fatura;
        Assert.Equal(901.5, f.SaldoRotativo, 6);
    }

    [Fact]
    public void Parcelamento_em_curso_e_lido()
    {
        const string resposta = """
            { "vencimento": "2026-07-10", "total": "R$ 1.875,10", "pagamento_minimo": "R$ 281,27", "taxa_rotativo_am": 15.29,
              "parcelamento_em_curso": { "parcela": "R$ 475,10", "numero": "1", "de": 10 }, "taxa_parcelamento_am": "9,37%" }
            """;
        var r = NormalizadorFatura.Normalizar(resposta, "julho.pdf");
        Assert.Equal(new ParcelamentoFatura(475.10, 1, 10), r.Lida!.Fatura.ParcelamentoFatura);
        Assert.Equal(9.37, r.Lida.Fatura.TaxaParcelamentoAm);
        Assert.False(r.Lida.PagamentoConhecido);
    }

    [Fact]
    public void Campos_obrigatorios_faltando_viram_erro_claro()
    {
        var r = NormalizadorFatura.Normalizar("""{ "total": 100 }""", "x.pdf");
        Assert.Null(r.Lida);
        Assert.Contains("vencimento", r.Erro);
        Assert.Contains("pagamento_minimo", r.Erro);
    }

    [Fact]
    public void Sem_json_vira_erro() =>
        Assert.NotNull(NormalizadorFatura.Normalizar("Não encontrei a fatura.", "x.pdf").Erro);
}

public class ConsolidadorFaturasTests
{
    private static FaturaLida Lida(string mes, double total = 1000, bool conhecido = true, double pago = 1000, double rotativo = 0,
        double juros = 0, ParcelamentoFatura? parc = null, double? pagoAnterior = null, double? rotativoAnterior = null, string emissor = "Banco X") =>
        new($"{mes}.pdf", emissor, new FaturaExtraida
        {
            Mes = mes, Vencimento = DateOnly.Parse(mes + "-10"), Total = total, PagamentoMinimo = total * 0.15, ValorPago = pago,
            SaldoRotativo = rotativo, JurosRotativo = juros, ParcelamentoFatura = parc, TaxaRotativoAm = 15,
        }, conhecido, pagoAnterior, rotativoAnterior);

    [Fact]
    public void Ordena_por_mes_e_escolhe_o_emissor()
    {
        var (emissor, faturas, avisos) = ConsolidadorFaturas.Consolidar([Lida("2026-06"), Lida("2026-04"), Lida("2026-05")]);
        Assert.Equal("Banco X", emissor);
        Assert.Equal(["2026-04", "2026-05", "2026-06"], faturas.Select(f => f.Mes));
        Assert.Empty(avisos);
    }

    [Fact]
    public void Pagamento_desconhecido_vem_da_fatura_seguinte()
    {
        var (_, faturas, avisos) = ConsolidadorFaturas.Consolidar(
        [
            Lida("2026-04", total: 2000, conhecido: false),
            Lida("2026-05", total: 1500, juros: 225, pagoAnterior: 500, rotativoAnterior: 1500),
        ]);
        Assert.Equal(500, faturas[0].ValorPago);
        Assert.Equal(1500, faturas[0].SaldoRotativo);
        Assert.Contains(avisos, a => a.Contains("lido na fatura seguinte"));
    }

    [Fact]
    public void Parcelamento_que_comeca_na_seguinte_marca_a_fatura_como_parcelada()
    {
        var (_, faturas, _) = ConsolidadorFaturas.Consolidar(
        [
            Lida("2026-06", total: 3900, conhecido: false),
            Lida("2026-07", parc: new ParcelamentoFatura(475.10, 1, 10)),
        ]);
        Assert.Equal(3900, faturas[0].ValorPago);
        Assert.Equal(0, faturas[0].SaldoRotativo);
    }

    [Fact]
    public void Sem_nenhuma_pista_considera_paga_e_avisa()
    {
        var (_, faturas, avisos) = ConsolidadorFaturas.Consolidar([Lida("2026-10", total: 800, conhecido: false)]);
        Assert.Equal(800, faturas[0].ValorPago);
        Assert.Contains(avisos, a => a.Contains("não achei quanto foi pago"));
    }

    [Fact]
    public void Mes_faltando_e_mes_repetido_viram_aviso()
    {
        var (_, faturas, avisos) = ConsolidadorFaturas.Consolidar([Lida("2026-03"), Lida("2026-05"), Lida("2026-05")]);
        Assert.Equal(2, faturas.Count);
        Assert.Contains(avisos, a => a.Contains("Falta a fatura de abril de 2026"));
        Assert.Contains(avisos, a => a.Contains("Mais de uma fatura de maio de 2026"));
    }

    [Fact]
    public void Juros_que_nao_batem_com_o_rotativo_anterior_viram_aviso()
    {
        var (_, _, avisos) = ConsolidadorFaturas.Consolidar(
            [Lida("2026-04", pago: 0, rotativo: 1000), Lida("2026-05", juros: 999)]); // 15% de 1000 = 150
        Assert.Contains(avisos, a => a.Contains("juros do rotativo de R$ 999,00"));
    }

    [Fact]
    public void Taxa_anual_lida_no_lugar_da_mensal_vira_aviso()
    {
        var l = Lida("2026-04");
        var (_, _, avisos) = ConsolidadorFaturas.Consolidar([l with { Fatura = l.Fatura with { TaxaRotativoAm = 451.44 } }]);
        Assert.Contains(avisos, a => a.Contains("taxa anual"));
    }

    [Fact]
    public void Emissores_diferentes_viram_aviso()
    {
        var (_, _, avisos) = ConsolidadorFaturas.Consolidar([Lida("2026-04"), Lida("2026-05", emissor: "Outro Banco")]);
        Assert.Contains(avisos, a => a.Contains("emissores diferentes"));
    }
}

/// <summary>
/// Ponta a ponta sem rede: PDF real → PdfPig → MontadorTexto → "LLM" que só copia o texto dos rótulos
/// (valores como impressos, em pt-BR) → NormalizadorFatura → ConsolidadorFaturas.
/// Se passar, o PDF carrega todos os campos e as convenções do código reproduzem o gabarito.
/// Não mede a qualidade de um LLM de verdade: para isso, rode a extração com um provedor configurado.
/// </summary>
public class ExtracaoFaturasPdfTests
{
    private static readonly string Pasta = Path.Combine(Dados.PastaSinteticos(), "faturas");

    public static IEnumerable<object[]> Casos() => CartaoTests.Casos();

    private static CasoGabaritoCartao Carregar(string arquivo) =>
        GabaritoCartao.Carregar(File.ReadAllText(Path.Combine(Pasta, "gabarito", arquivo)));

    private static List<ArquivoFatura> Pdfs(CasoGabaritoCartao c) =>
        c.Pdfs.Select(p => new ArquivoFatura(Path.GetFileName(p), File.ReadAllBytes(Path.Combine(Pasta, "pdf", p)))).ToList();

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Pdf_texto_e_llm_copista_reproduzem_o_gabarito(string arquivo)
    {
        var c = Carregar(arquivo);
        var extrator = new ExtratorFaturasLlm(new ExtratorTextoPdfPig(), new LlmCopista());

        var r = await extrator.ExtrairAsync(Pdfs(c));

        Assert.Equal(c.Conjunto.Emissor, r.Emissor);
        Assert.Equal("llm", r.Metodo);
        Assert.Empty(r.Avisos); // nenhuma conferência dispara nas faturas do gabarito
        Assert.Equal(JsonSerializer.Serialize(c.Conjunto.Faturas, Json.Opcoes), JsonSerializer.Serialize(r.Faturas, Json.Opcoes));
    }

    [Fact]
    public async Task Ordem_de_envio_dos_pdfs_nao_importa()
    {
        var c = Carregar("FAT-003.json");
        var extrator = new ExtratorFaturasLlm(new ExtratorTextoPdfPig(), new LlmCopista());
        var r = await extrator.ExtrairAsync(Pdfs(c).AsEnumerable().Reverse().ToList());
        Assert.Equal(c.Conjunto.Faturas.Select(f => f.Mes), r.Faturas.Select(f => f.Mes));
    }

    [Fact]
    public async Task Falha_do_llm_vira_aviso_sem_derrubar_as_outras_faturas()
    {
        var c = Carregar("FAT-002.json");
        var extrator = new ExtratorFaturasLlm(new ExtratorTextoPdfPig(), new LlmCopista { FalharSeContem = "10/07/2026" });
        var r = await extrator.ExtrairAsync(Pdfs(c));
        Assert.Equal(5, r.Faturas.Count);
        Assert.Contains(r.Avisos, a => a.Contains("FAT-002-2026-07.pdf") && a.Contains("não foi possível ler a fatura agora"));
        Assert.Contains(r.Avisos, a => a.Contains("Falta a fatura de julho de 2026"));
    }

    [Fact]
    public async Task Arquivo_que_nao_e_pdf_vira_aviso()
    {
        var extrator = new ExtratorFaturasLlm(new ExtratorTextoPdfPig(), new LlmCopista());
        var r = await extrator.ExtrairAsync([new ArquivoFatura("foto.pdf", "não sou um PDF"u8.ToArray())]);
        Assert.Empty(r.Faturas);
        Assert.Contains(r.Avisos, a => a.Contains("foto.pdf"));
    }

    [Fact]
    public async Task Modo_gabarito_devolve_as_faturas_pelo_nome_do_arquivo()
    {
        var c = Carregar("FAT-001.json");
        var r = await new ExtratorFaturasGabarito(Path.Combine(Pasta, "gabarito"))
            .ExtrairAsync([.. Pdfs(c), new ArquivoFatura("outra.pdf", [1])]);
        Assert.Equal("gabarito", r.Metodo);
        Assert.Equal(c.Conjunto.Emissor, r.Emissor);
        Assert.Equal(JsonSerializer.Serialize(c.Conjunto.Faturas, Json.Opcoes), JsonSerializer.Serialize(r.Faturas, Json.Opcoes));
        Assert.Contains(r.Avisos, a => a.Contains("outra.pdf"));
    }

    /// <summary>
    /// "LLM" de teste: copia do texto montado o valor de cada rótulo, como texto impresso ("R$ 1.234,56").
    /// Não calcula nada; as convenções ficam com o normalizador e o consolidador, como no LLM de verdade.
    /// </summary>
    private sealed class LlmCopista : IClienteLlm
    {
        public string? FalharSeContem { get; init; }

        public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default)
        {
            var abre = $"<{Seguranca.TagDocumento}>";
            var inicio = usuario.IndexOf(abre, StringComparison.Ordinal) + abre.Length;
            var texto = usuario[inicio..usuario.LastIndexOf($"</{Seguranca.TagDocumento}>", StringComparison.Ordinal)];
            if (FalharSeContem is not null && texto.Contains(FalharSeContem))
                throw new HttpRequestException("LLM respondeu 503: indisponível");

            var linhas = texto.Split('\n').Select(l => l.Trim()).ToList();
            string? Valor(string rotulo) =>
                linhas.FirstOrDefault(l => l.StartsWith(rotulo + " |", StringComparison.Ordinal)
                                          || Regex.IsMatch(l, "^" + Regex.Escape(rotulo).Replace(@"\ ", @"\s") + @"[^|]*\|"))
                    ?.Split('|', 2)[1].Trim();

            var parcela = linhas.Select(l => Regex.Match(l, @"^Parcelamento da fatura – parcela (\d+)/(\d+) \| (.+)$")).FirstOrDefault(m => m.Success);
            var contratado = Regex.Match(Valor("Parcelamento da fatura contratado") ?? "", @"saldo de (R\$ [\d.,]+) em (\d+)x de (R\$ [\d.,]+)");
            var registrado = Valor("Pagamento registrado");

            var o = new JsonObject
            {
                ["emissor"] = linhas.First(l => l.Contains("FATURA DO CARTÃO")).Split('|')[0].Trim(),
                ["vencimento"] = Valor("Vencimento"),
                ["total"] = Valor("Total desta fatura"),
                ["pagamento_minimo"] = Valor("Pagamento mínimo"),
                ["juros_rotativo"] = Valor("Juros do rotativo"),
                ["iof"] = Valor("IOF sobre o financiamento"),
                ["taxa_rotativo_am"] = Valor("Juros do crédito rotativo")?.Split('·')[0].Trim(),
                ["parcelamento_em_curso"] = parcela is null ? null
                    : new JsonObject { ["parcela"] = parcela.Groups[3].Value, ["numero"] = parcela.Groups[1].Value, ["de"] = parcela.Groups[2].Value },
                ["taxa_parcelamento_am"] = Valor("Juros do parcelamento da fatura em curso")?.Split('·')[0].Trim(),
                ["pagamento_recebido_fatura_anterior"] = Valor("(-) Pagamento recebido"),
                ["saldo_rotativo_anterior"] = Valor("(=) Saldo financiado no crédito rotativo") ?? Valor("Saldo financiado no crédito rotativo"),
                ["situacao_pagamento"] = registrado is null ? null : new JsonObject
                {
                    ["valor_pago"] = registrado.Split(" em ")[0],
                    ["multa_mora"] = Valor("Pago abaixo do mínimo: multa (2%)") ?? "0",
                    ["juros_mora"] = Valor("Pago abaixo do mínimo: juros de mora (1%)") ?? "0",
                    ["saldo_enviado_rotativo"] = Valor("Saldo enviado ao crédito rotativo"),
                    ["parcelamento_contratado"] = contratado.Success
                        ? new JsonObject { ["valor"] = contratado.Groups[1].Value, ["parcelas"] = contratado.Groups[2].Value, ["parcela"] = contratado.Groups[3].Value }
                        : null,
                },
            };
            return Task.FromResult(o.ToJsonString());
        }
    }
}
