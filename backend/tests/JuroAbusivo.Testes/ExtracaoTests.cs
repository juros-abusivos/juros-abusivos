using System.Globalization;
using System.Text.Json;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

public class NormalizadorTests
{
    [Theory]
    [InlineData("1234.56", 1234.56)]
    [InlineData("R$ 1.234,56", 1234.56)]
    [InlineData("3,89% ao mês", 3.89)]
    [InlineData("1.234", 1234)]
    [InlineData("58,08%", 58.08)]
    [InlineData("48 parcelas", 48)]
    public void Numero_aceita_formatos_brasileiros(string texto, double esperado) =>
        Assert.Equal(esperado, NormalizadorResposta.Numero(texto)!.Value, 6);

    [Theory]
    [InlineData("2026-08-12", false, "2026-08-12")]
    [InlineData("12/08/2026", false, "2026-08-12")]
    [InlineData("08/2026", true, "2026-08-01")]
    [InlineData("2021-06", true, "2021-06-01")]
    [InlineData("2021-06-15", true, "2021-06-01")]
    public void Data_aceita_formatos_comuns(string texto, bool primeiroDoMes, string esperado) =>
        Assert.Equal(esperado, NormalizadorResposta.Data(texto, primeiroDoMes));

    [Theory]
    [InlineData("FINANCIAMENTO DE VEÍCULO – CDC COM ALIENAÇÃO FIDUCIÁRIA", "aquisicao_veiculos")]
    [InlineData("Empréstimo consignado em benefício previdenciário (INSS)", "consignado_inss")]
    [InlineData("Programa Crédito do Trabalhador", "consignado_clt")]
    [InlineData("consignado_servidor_publico", "consignado_servidor_publico")]
    [InlineData("Empréstimo pessoal (crédito pessoal não consignado)", "credito_pessoal_nao_consignado")]
    public void Modalidade_por_extenso_vira_codigo(string texto, string esperado) =>
        Assert.Equal(esperado, NormalizadorResposta.Modalidade(texto));

    [Theory]
    [InlineData("Tarifa de avaliação do bem dado em garantia", "avaliacao")]
    [InlineData("tarifa_cadastro", "cadastro")]
    [InlineData("Despesa de registro do contrato (gravame)", "registro")]
    [InlineData("Título de capitalização", "titulo_capitalizacao")]
    [InlineData("Taxa de Emissão de Boleto", "taxa_de_emissao_de_boleto")]
    public void Tarifas_com_outros_nomes_viram_chaves_conhecidas(string chave, string esperado) =>
        Assert.Equal(esperado, NormalizadorResposta.ChaveTarifa(chave));

    [Fact]
    public void Resposta_de_modelo_pequeno_com_textos_e_cercas_vira_contrato()
    {
        const string resposta = """
            Claro! Aqui está o JSON:
            ```json
            {
              "instituicao": "Vale Verde Crédito S.A.",
              "modalidade": "Financiamento de veículo",
              "data_emissao": "12/08/2026",
              "primeiro_vencimento": "11/09/2026",
              "numero_parcelas": "48",
              "valor_parcela": "R$ 2.480,66",
              "valor_liberado": "R$ 46.900,00",
              "valor_total_financiado": "R$ 53.092,57",
              "iof": "R$ 1.715,77",
              "tarifas": { "Tarifa de cadastro": "R$ 999,00", "Tarifa de avaliação do bem": "690,00", "registro": null },
              "seguro": { "premio": "R$ 2.438,80", "seguradora": "Vale Verde Seguradora S.A.", "optou": "sim", "termo_apartado": "não" },
              "taxa_juros_am_declarada": "3,89%",
              "taxa_juros_aa_declarada": "58,08% ao ano",
              "cet_am_declarado": 4.14,
              "cet_aa_declarado": "62,76",
              "capitalizacao_mensal_pactuada": "sim",
              "veiculo": { "descricao": "Onix 2019", "zero_km": false, "laudo_avaliacao": "—" },
              "cliente": { "renda_mensal": "R$ 3.600,00", "cliente_desde": "08/2026", "parcelas_consignadas_existentes": null },
            }
            ```
            Espero ter ajudado.
            """;
        var r = NormalizadorResposta.Normalizar(resposta);
        Assert.True(r.Erro is null, r.Erro);
        var c = r.Contrato!;
        Assert.Equal(Modalidade.AquisicaoVeiculos, c.Modalidade);
        Assert.Equal(new DateOnly(2026, 8, 12), c.DataEmissao);
        Assert.Equal(48, c.NumeroParcelas);
        Assert.Equal(2480.66, c.ValorParcela, 2);
        Assert.Equal(53092.57, c.ValorTotalFinanciado, 2);
        Assert.Equal(999.0, c.Tarifas["cadastro"], 2);
        Assert.Equal(690.0, c.Tarifas["avaliacao"], 2);
        Assert.False(c.Tarifas.ContainsKey("registro"));
        Assert.True(c.Seguro!.Optou);
        Assert.False(c.Seguro.TermoApartado);
        Assert.Equal(62.76, c.CetAaDeclarado!.Value, 2);
        Assert.True(c.CapitalizacaoMensalPactuada);
        Assert.Null(c.Veiculo!.LaudoAvaliacao);
        Assert.Equal(new DateOnly(2026, 8, 1), c.Cliente.ClienteDesde);
        Assert.Equal("Vale Verde Crédito S.A.", c.Instituicao.Nome);
    }

    [Fact]
    public void Campos_obrigatorios_faltando_viram_erro_claro()
    {
        var r = NormalizadorResposta.Normalizar("""{ "instituicao": {"nome": "X"}, "modalidade": "aquisicao_veiculos" }""");
        Assert.Null(r.Contrato);
        Assert.Contains("valor_parcela", r.Erro!);
        Assert.Contains("data_emissao", r.Erro!);
    }

    [Fact]
    public void Sem_informacao_do_termo_do_seguro_nao_acusa_venda_casada()
    {
        var json = JsonMinimo().Replace("\"seguro\": null", "\"seguro\": { \"premio\": 500, \"seguradora\": \"S\" }");
        var r = NormalizadorResposta.Normalizar(json);
        Assert.True(r.Contrato!.Seguro!.TermoApartado);
        Assert.True(r.Contrato.Seguro.Optou);
        Assert.Contains(r.Avisos, a => a.Contains("termo separado"));
    }

    [Fact]
    public void Sem_json_na_resposta_vira_erro()
    {
        var r = NormalizadorResposta.Normalizar("Desculpe, não consegui ler o documento.");
        Assert.Null(r.Contrato);
        Assert.NotNull(r.Erro);
    }

    public static IEnumerable<object[]> Casos() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "gabarito"), "CTR-*.json").Order().Select(f => new object[] { Path.GetFileName(f) });

    /// <summary>Uma resposta perfeita (o próprio gabarito em JSON) passa pelo normalizador sem perder nada.</summary>
    [Theory]
    [MemberData(nameof(Casos))]
    public void Resposta_perfeita_atravessa_o_normalizador_sem_perdas(string arquivo)
    {
        var esperado = Gabarito.Carregar(File.ReadAllText(Path.Combine(Dados.PastaSinteticos(), "gabarito", arquivo))).Contrato;
        var r = NormalizadorResposta.Normalizar(JsonSerializer.Serialize(esperado, Json.Opcoes));
        Assert.True(r.Erro is null, r.Erro);
        var c = r.Contrato!;
        Assert.Equal(esperado.Modalidade, c.Modalidade);
        Assert.Equal(esperado.DataEmissao, c.DataEmissao);
        Assert.Equal(esperado.PrimeiroVencimento, c.PrimeiroVencimento);
        Assert.Equal(esperado.NumeroParcelas, c.NumeroParcelas);
        Assert.Equal(esperado.ValorParcela, c.ValorParcela, 2);
        Assert.Equal(esperado.ValorLiberado, c.ValorLiberado, 2);
        Assert.Equal(esperado.ValorTotalFinanciado, c.ValorTotalFinanciado, 2);
        Assert.Equal(esperado.Iof, c.Iof, 2);
        Assert.Equal(esperado.Tarifas.OrderBy(t => t.Key).Select(t => $"{t.Key}={t.Value:F2}"), c.Tarifas.OrderBy(t => t.Key).Select(t => $"{t.Key}={t.Value:F2}"));
        Assert.Equal(esperado.Seguro?.Optou, c.Seguro?.Optou);
        Assert.Equal(esperado.Seguro?.TermoApartado, c.Seguro?.TermoApartado);
        Assert.Equal(esperado.CapitalizacaoMensalPactuada, c.CapitalizacaoMensalPactuada);
        Assert.Equal(esperado.Veiculo?.LaudoAvaliacao, c.Veiculo?.LaudoAvaliacao);
        Assert.Equal(esperado.Cliente.ClienteDesde, c.Cliente.ClienteDesde);
        Assert.Equal(esperado.Cliente.ParcelasConsignadasExistentes, c.Cliente.ParcelasConsignadasExistentes);
    }

    private static string JsonMinimo() => """
        { "instituicao": {"nome": "Banco X"}, "modalidade": "credito_pessoal_nao_consignado",
          "data_emissao": "2026-01-10", "primeiro_vencimento": "2026-02-10", "numero_parcelas": 12,
          "valor_parcela": 120, "valor_liberado": 1000, "valor_total_financiado": 1000, "iof": 0,
          "tarifas": {}, "seguro": null, "cliente": {} }
        """;
}

public class MontadorTextoTests
{
    private static PalavraPdf P(string t, double x0, double y, double largura = 0) =>
        new(t, x0, x0 + (largura > 0 ? largura : t.Length * 4.5), y, y + 8.6);

    private static List<PalavraPdf> Linha(string texto, double x0, double y)
    {
        var lista = new List<PalavraPdf>();
        var x = x0;
        foreach (var w in texto.Split(' '))
        {
            lista.Add(P(w, x, y));
            x += w.Length * 4.5 + 2.7;
        }
        return lista;
    }

    [Fact]
    public void Rotulo_que_quebra_volta_para_a_linha_do_valor()
    {
        var palavras = new List<PalavraPdf>();
        palavras.AddRange(Linha("2. Tarifa de cadastro", 50, 700));
        palavras.AddRange(Linha("R$ 999,00", 241, 700));
        palavras.AddRange(Linha("3. Tarifa de avaliação do bem dado em", 50, 684));
        palavras.AddRange(Linha("R$ 690,00", 241, 684));
        palavras.AddRange(Linha("garantia", 50, 672));
        palavras.AddRange(Linha("4. IOF (financiado)", 50, 656));
        palavras.AddRange(Linha("R$ 1.715,77", 241, 656));
        var texto = MontadorTexto.Montar([new PaginaPdf(1, 595, 842, palavras)]);
        Assert.Contains("3. Tarifa de avaliação do bem dado em garantia | R$ 690,00", texto);
        Assert.Contains("4. IOF (financiado) | R$ 1.715,77", texto);
        Assert.DoesNotContain("\ngarantia", texto);
    }

    [Fact]
    public void Texto_corrido_nao_ganha_separador_nem_juncao()
    {
        var palavras = new List<PalavraPdf>();
        palavras.AddRange(Linha("1. PROMESSA DE PAGAMENTO. Pagarei por esta Cédula de Crédito Bancário,", 50, 700));
        palavras.AddRange(Linha("emitida nos termos da Lei nº 10.931/2004.", 50, 688));
        var texto = MontadorTexto.Montar([new PaginaPdf(1, 595, 842, palavras)]);
        Assert.DoesNotContain(" | ", texto);
        Assert.Contains("Bancário,\nemitida", texto.Replace("\r", ""));
    }

    [Fact]
    public void Cabecalho_e_rodape_repetidos_saem_e_conteudo_fica()
    {
        PaginaPdf Pagina(int n) => new(n, 595, 842,
        [
            .. Linha("DOCUMENTO SINTÉTICO – SEM VALOR LEGAL", 190, 820),
            .. Linha($"Conteúdo da página {n}", 50, 500),
            .. Linha($"Página {n} de 3", 480, 20),
        ]);
        var texto = MontadorTexto.Montar([Pagina(1), Pagina(2), Pagina(3)]);
        Assert.DoesNotContain("SEM VALOR LEGAL", texto);
        Assert.DoesNotContain("de 3", texto);
        Assert.Contains("Conteúdo da página 2", texto);
    }

    [Fact]
    public void Planilha_longa_e_encurtada_mantendo_inicio_e_fim()
    {
        var palavras = new List<PalavraPdf>();
        palavras.AddRange(Linha("PLANILHA DE EVOLUÇÃO", 50, 800));
        for (var k = 1; k <= 20; k++)
        {
            var y = 790 - 12 * k;
            palavras.AddRange(Linha(k.ToString(CultureInfo.InvariantCulture), 50, y));
            palavras.AddRange(Linha($"11/{k % 12 + 1:00}/2026", 90, y));
            palavras.AddRange(Linha("R$ 2.480,66", 200, y));
            palavras.AddRange(Linha("R$ 1.000,00", 300, y));
        }
        var texto = MontadorTexto.Montar([new PaginaPdf(1, 595, 842, palavras)]);
        Assert.Contains("[... 16 linhas da tabela omitidas ...]", texto);
        Assert.Contains("1 | 11/02/2026", texto);
        Assert.Contains("20 | 11/09/2026", texto);
        Assert.DoesNotContain("10 | 11/11/2026", texto);
    }
}

/// <summary>
/// Ponta a ponta com o PdfPig nos 30 PDFs: todo valor do contrato precisa estar no texto que vai para o LLM,
/// na mesma linha do rótulo. Roda onde o pacote PdfPig estiver disponível (compilado com SemPdfPig, é ignorado).
/// </summary>
public class TextoPdfTests
{
    public static IEnumerable<object[]> Casos() => NormalizadorTests.Casos();

    [Theory]
    [MemberData(nameof(Casos))]
    public void Texto_do_pdf_contem_todos_os_valores_do_quadro_resumo(string arquivo)
    {
        var id = Path.GetFileNameWithoutExtension(arquivo);
        var pdf = Path.Combine(Dados.PastaSinteticos(), "pdf", id + ".pdf");
        string texto;
        try
        {
            using var s = File.OpenRead(pdf);
            texto = new ExtratorTextoPdfPig().Extrair(s);
        }
        catch (NotSupportedException)
        {
            return; // build sem PdfPig
        }

        var c = Gabarito.Carregar(File.ReadAllText(Path.Combine(Dados.PastaSinteticos(), "gabarito", arquivo))).Contrato;
        var linhas = texto.Split('\n');
        void NaMesmaLinha(string rotulo, string valor) =>
            Assert.True(linhas.Any(l => l.Contains(rotulo) && l.Contains(valor)), $"{id}: \"{rotulo}\" e \"{valor}\" não estão na mesma linha");

        NaMesmaLinha("Valor total do crédito (valor da CCB)", Formato.Brl(c.ValorTotalFinanciado));
        NaMesmaLinha("Valor líquido liberado", Formato.Brl(c.ValorLiberado));
        NaMesmaLinha("IOF (financiado)", Formato.Brl(c.Iof));
        NaMesmaLinha("Prazo e parcelas", Formato.Brl(c.ValorParcela));
        NaMesmaLinha("Custo Efetivo Total (CET)", Formato.Pct(c.CetAaDeclarado!.Value));
        NaMesmaLinha("Taxa de juros remuneratórios", Formato.Pct(c.TaxaJurosAmDeclarada!.Value));
        Assert.Contains(c.Instituicao.Nome, texto);
        Assert.Contains(c.DataEmissao.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), texto);
        Assert.Contains(c.PrimeiroVencimento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), texto);
        Assert.DoesNotContain("DOCUMENTO SINTÉTICO PARA TESTES", texto);
    }
}
