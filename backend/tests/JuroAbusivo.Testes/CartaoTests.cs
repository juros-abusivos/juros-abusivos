using System.Text.Json;
using System.Text.Json.Nodes;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Analise;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Financeiro;

namespace JuroAbusivo.Testes;

/// <summary>
/// Regressão do cartão (E3) contra as faturas sintéticas de dados/sinteticos/faturas.
/// O gabarito sai de gerador/faturas.py, que segue a mesma regra do mock do front.
/// Se quebrar: ou o gerador mudou (regere e confira), ou o analisador regrediu.
/// </summary>
public class CartaoTests
{
    private const double Centavo = 0.011;
    private static readonly string Pasta = Path.Combine(Dados.PastaSinteticos(), "faturas");
    private static readonly AnalisadorCartao Analisador = new();

    public static IEnumerable<object[]> Casos() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "faturas", "gabarito"), "FAT-*.json")
            .Order(StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

    private static CasoGabaritoCartao Carregar(string arquivo) =>
        GabaritoCartao.Carregar(File.ReadAllText(Path.Combine(Pasta, "gabarito", arquivo)));

    private static AnaliseCartao Analisar(CasoGabaritoCartao c) => Analisador.Analisar(c.Conjunto.Emissor, c.Conjunto.Faturas);

    private static void Perto(JsonNode? esperado, double obtido, string campo) =>
        Assert.True(Math.Abs(esperado!.GetValue<double>() - obtido) < Centavo, $"{campo}: esperado {esperado}, obtido {obtido}");

    [Fact]
    public void Ha_os_tres_conjuntos_do_mock()
    {
        var ids = GabaritoCartao.CarregarPasta(Path.Combine(Pasta, "gabarito")).Select(c => c.Conjunto.Id);
        Assert.Equal(["rotativo-longo", "tres-em-seis", "parcelou"], ids);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Todo_pdf_do_gabarito_existe(string arquivo)
    {
        var c = Carregar(arquivo);
        Assert.Equal(c.Conjunto.Faturas.Count, c.Pdfs.Count);
        Assert.All(c.Pdfs, p => Assert.True(File.Exists(Path.Combine(Pasta, "pdf", p)), p));
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Teto_e_saldo_batem_com_o_gabarito(string arquivo)
    {
        var c = Carregar(arquivo);
        var r = Analisar(c);
        var e = c.AnaliseEsperada;
        Perto(e["saldo_atual"], r.SaldoAtual, $"{c.Codigo} saldo_atual");
        var t = e["teto"]!;
        Perto(t["valor_original"], r.Teto.ValorOriginal, $"{c.Codigo} valor_original");
        Perto(t["encargos_cobrados"], r.Teto.EncargosCobrados, $"{c.Codigo} encargos_cobrados");
        Perto(t["limite"], r.Teto.Limite, $"{c.Codigo} limite");
        Perto(t["excedente"], r.Teto.Excedente, $"{c.Codigo} excedente");
        Assert.Equal(t["ultrapassou"]!.GetValue<bool>(), r.Teto.Ultrapassou);
        Assert.Equal(t["desde_mes"]?.GetValue<string>(), r.Teto.DesdeMes);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Padrao_de_vulnerabilidade_bate_com_o_gabarito(string arquivo)
    {
        var c = Carregar(arquivo);
        var v = Analisar(c).Vulnerabilidade;
        var e = c.AnaliseEsperada["vulnerabilidade"]!;
        Assert.Equal(e["padrao"]!.GetValue<bool>(), v.Padrao);
        Assert.Equal(e["faturas_com_credito_caro"]!.GetValue<int>(), v.FaturasComCreditoCaro);
        Assert.Equal(e["janela"]!.GetValue<int>(), v.Janela);
        Assert.Equal(e["minimo"]!.GetValue<int>(), v.Minimo);
        Assert.Equal(e["meses_com_credito_caro"]!.AsArray().Select(m => m!.GetValue<string>()), v.MesesComCreditoCaro);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Sinais_sao_exatamente_os_esperados(string arquivo)
    {
        var c = Carregar(arquivo);
        var esperados = c.AnaliseEsperada["sinais"]!.AsArray()
            .Select(s => $"{s!["codigo"]}:{s["gravidade"]}").Order(StringComparer.Ordinal);
        var obtidos = Analisar(c).Sinais
            .Select(s => $"{s.Codigo}:{JsonSerializer.Serialize(s.Gravidade, Json.Opcoes).Trim('"')}").Order(StringComparer.Ordinal);
        Assert.Equal(esperados, obtidos);
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public void Referencia_e_saidas_batem_com_o_gabarito(string arquivo)
    {
        var c = Carregar(arquivo);
        var r = Analisar(c);
        var e = c.AnaliseEsperada;

        var saidasEsperadas = e["saidas"]!.AsArray();
        if (e["referencia"] is not JsonObject refe)
        {
            Assert.Null(r.Referencia);
            Assert.Empty(r.Saidas);
            return;
        }
        ConfereSaida(c.Codigo, refe, r.Referencia!);

        // Mesma ordem (da mais barata para a mais cara) e mesma recomendada.
        Assert.Equal(saidasEsperadas.Select(s => s!["codigo"]!.GetValue<string>()), r.Saidas.Select(s => Codigo(s.Codigo)));
        foreach (var (esp, obt) in saidasEsperadas.Zip(r.Saidas))
            ConfereSaida(c.Codigo, esp!, obt);
    }

    private static void ConfereSaida(string caso, JsonNode e, SaidaCartao s)
    {
        var nome = $"{caso} {e["codigo"]}";
        Assert.Equal(e["codigo"]!.GetValue<string>(), Codigo(s.Codigo));
        Assert.Equal(e["prazo_meses"]!.GetValue<int>(), s.PrazoMeses);
        Assert.Equal(e["recomendada"]!.GetValue<bool>(), s.Recomendada);
        Perto(e["taxa_am"], s.TaxaAm, $"{nome} taxa_am");
        Perto(e["parcela"], s.Parcela, $"{nome} parcela");
        Perto(e["custo_total"], s.CustoTotal, $"{nome} custo_total");
        Perto(e["economia"], s.Economia, $"{nome} economia");
        Assert.False(string.IsNullOrWhiteSpace(s.Nome));
        Assert.False(string.IsNullOrWhiteSpace(s.Observacao));
    }

    private static string Codigo(CodigoSaidaCartao c) => JsonSerializer.Serialize(c, Json.Opcoes).Trim('"');

    [Fact]
    public void Ordem_das_faturas_na_entrada_nao_muda_o_resultado()
    {
        var c = GabaritoCartao.CarregarPasta(Path.Combine(Pasta, "gabarito"))[0];
        var embaralhadas = c.Conjunto.Faturas.Reverse().ToList();
        var a = JsonSerializer.Serialize(Analisar(c), Json.Opcoes);
        var b = JsonSerializer.Serialize(Analisador.Analisar(c.Conjunto.Emissor, embaralhadas), Json.Opcoes);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Sem_faturas_e_erro() =>
        Assert.Throws<ArgumentException>(() => Analisador.Analisar("Banco X", []));

    [Fact]
    public void Fatura_paga_em_dia_nao_tem_saldo_nem_saidas()
    {
        var f = new FaturaExtraida { Mes = "2026-10", Vencimento = new(2026, 10, 10), Total = 900, PagamentoMinimo = 135, ValorPago = 900, TaxaRotativoAm = 15.29 };
        var r = Analisador.Analisar("Banco X", [f]);
        Assert.Equal(0, r.SaldoAtual);
        Assert.Null(r.Referencia);
        Assert.Empty(r.Saidas);
        Assert.Empty(r.Sinais);
        Assert.Null(r.Teto.DesdeMes);
    }

    [Fact]
    public void Json_usa_os_nomes_do_front()
    {
        // frontend/src/api/tipos.ts: FaturaExtraida, AnaliseCartao e SaidaCartao em snake_case.
        var c = GabaritoCartao.CarregarPasta(Path.Combine(Pasta, "gabarito"))[0];
        var json = JsonNode.Parse(JsonSerializer.Serialize(Analisar(c), Json.Opcoes))!;
        Assert.NotNull(json["saldo_atual"]);
        Assert.NotNull(json["teto"]!["desde_mes"]);
        Assert.NotNull(json["vulnerabilidade"]!["meses_com_credito_caro"]);
        Assert.Equal("ficar_no_rotativo", json["referencia"]!["codigo"]!.GetValue<string>());
        Assert.Equal("alta", json["sinais"]![0]!["gravidade"]!.GetValue<string>());

        var fatura = JsonNode.Parse(JsonSerializer.Serialize(c.Conjunto.Faturas[1], Json.Opcoes))!;
        foreach (var campo in new[] { "mes", "vencimento", "total", "pagamento_minimo", "valor_pago", "saldo_rotativo", "juros_rotativo",
                                       "iof", "multa_mora", "juros_mora", "parcelamento_fatura", "taxa_rotativo_am", "taxa_parcelamento_am" })
            Assert.True(fatura.AsObject().ContainsKey(campo), campo);
    }

    [Fact]
    public void Price_mensal_e_valor_presente_sao_inversos()
    {
        var parcela = Price.Parcela(1_000, 5, 12);
        Assert.Equal(112.83, parcela, 2);
        Assert.Equal(1_000, Price.ValorPresente(parcela, 5, 12), 6);
        Assert.Equal(100, Price.Parcela(1_200, 0, 12), 6);
        Assert.Equal(0, Price.ValorPresente(100, 5, 0));
    }
}
