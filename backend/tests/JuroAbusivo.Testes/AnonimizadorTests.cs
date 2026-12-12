using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Extracao;

namespace JuroAbusivo.Testes;

/// <summary>
/// Dados pessoais saem do texto antes de ir ao LLM (<see cref="Anonimizador"/>), e nada do que a extração usa some.
/// A prova principal roda nos 30 contratos e nas 20 faturas sintéticos: nenhum dado pessoal do gerador sobra e
/// todos os valores do gabarito continuam no texto, sem gastar com IA.
/// </summary>
public class AnonimizadorTests
{
    private static string A(string texto) => Anonimizador.Anonimizar(texto).Texto;

    // ---------------------------------------------------------------- casos que devem ser mascarados

    [Theory]
    // por padrão, em qualquer linha
    [InlineData("Titular inscrito no CPF 869.985.299-20.", "Titular inscrito no CPF [CPF].")]
    [InlineData("CPF 869.985.299- 20 (PDF quebrou)", "CPF [CPF] (PDF quebrou)")]
    [InlineData("CPF/MF nº 86998529920", "CPF/MF nº [CPF]")]
    [InlineData("Contato do cliente joao.silva+banco@exemplo.com.br", "Contato do cliente [EMAIL]")]
    [InlineData("Ligue (11) 98765-4321 ou 11 3456-7890", "Ligue [TELEFONE] ou [TELEFONE]")]
    [InlineData("Celular 98765-4321", "Celular [TELEFONE]")]
    [InlineData("Rua A, 10 – CEP 01234-567", "Rua A, 10 – CEP [CEP]")]
    [InlineData("CEP 81556- 878", "CEP [CEP]")]
    [InlineData("CEP 01.234-567", "CEP [CEP]")]
    [InlineData("Cartão 1234 5678 9012 3456", "Cartão [CARTAO]")]
    [InlineData("Cartão **** **** **** 1234", "Cartão [CARTAO]")]
    [InlineData("Cartão XXXX.XXXX.XXXX.1234", "Cartão [CARTAO]")]
    [InlineData("Assinado em 14/07/2026 às 12:46, IP 203.0.113.10, mediante senha", "Assinado em 14/07/2026 às 12:46, IP [IP], mediante senha")]
    [InlineData("11. Crédito em conta do emitente | Agência 0078 · Conta 10081-2 – conta de titularidade do emitente",
        "11. Crédito em conta do emitente | Agência [CONTA] · Conta [CONTA] – conta de titularidade do emitente")]
    [InlineData("Ag. 1234-5 C/C 12.345-6", "Ag. [CONTA] C/C [CONTA]")]
    // por rótulo: o rótulo fica, o valor sai
    [InlineData("Nome | Camila Pereira Ferreira", "Nome | [NOME]")]
    [InlineData("Avalista | José Carlos da Silva", "Avalista | [NOME]")]
    [InlineData("RG | 51.334.727-7", "RG | [RG]")]
    [InlineData("Data de nascimento | 24/09/1985", "Data de nascimento | [NASCIMENTO]")]
    [InlineData("Endereço | Rua Coronel Pacheco, 469 – Boa Vista – Belo Horizonte/MG – CEP 31867-251", "Endereço | [ENDERECO]")]
    [InlineData("3. Endereço: Rua X, 10 – Centro", "3. Endereço: [ENDERECO]")]
    [InlineData("Telefone | (11) 98765-4321", "Telefone | [TELEFONE]")]
    [InlineData("E-mail: maria@exemplo.com", "E-mail: [EMAIL]")]
    [InlineData("Estado civil | casado(a)", "Estado civil | [DADO PESSOAL]")]
    [InlineData("Profissão | Técnica de enfermagem", "Profissão | [DADO PESSOAL]")]
    [InlineData("Número do benefício (NB) | 102.190.904-9", "Número do benefício (NB) | [DADO PESSOAL]")]
    [InlineData("Espécie | 32 – Aposentadoria por invalidez previdenciária", "Espécie | [DADO PESSOAL]")]
    [InlineData("Matrícula | 182388", "Matrícula | [DADO PESSOAL]")]
    [InlineData("Empregador / órgão consignante | Clínica Boa Saúde Ltda.", "Empregador / órgão consignante | [DADO PESSOAL]")]
    [InlineData("Placa / Chassi / RENAVAM | WCK6Z70 / 99PCH2S99DN9SC9HU / 71589394630", "Placa / Chassi / RENAVAM | [DADO PESSOAL]")]
    [InlineData("Cartão | final 8462", "Cartão | [CARTAO]")]
    [InlineData("Nome | Ana Paula Lima | CPF | 123.456.789-01", "Nome | [NOME] | CPF | [CPF]")]
    [InlineData("Nome: Maria Aparecida Souza | CPF: 123.456.789-01", "Nome: [NOME] | CPF: [CPF]")]
    public void Mascara_o_dado_pessoal(string entrada, string esperado) => Assert.Equal(esperado, A(entrada));

    // ---------------------------------------------------------------- casos que não podem mudar

    [Theory]
    [InlineData("8. Valor total do crédito (valor da CCB) | R$ 12.345,67")]
    [InlineData("Saldo | 1.234,56")]
    [InlineData("5. Taxa de juros remuneratórios | 2,49% ao mês · 29,51% ao ano (capitalizados mensalmente)")]
    [InlineData("7. Prazo e parcelas | 48 parcelas mensais e sucessivas de R$ 680,94")]
    [InlineData("8. Vencimentos | 1ª em 12/03/2026 · última em 12/02/2030")]
    [InlineData("CNPJ | 43.860.227/0001-20")]
    [InlineData("CNPJ 43860227000120")]
    [InlineData("CCB nº AUR-202607-3332826-4 · Emitida em 14/07/2026 · Praça de pagamento: São Paulo/SP")]
    [InlineData("Vinculado à CCB nº VVF-202606-7922439-2")]
    [InlineData("Renda mensal declarada | R$ 4.500,00")]
    [InlineData("Cliente desde | 03/2019")]
    [InlineData("Outros consignados ativos no benefício | R$ 350,00")]
    [InlineData("Razão social | Banco Aurora S.A.")]
    [InlineData("Sede | Av. das Nações Unidas, 18.400 – São Paulo/SP")]
    [InlineData("2. Prêmio de seguro prestamista (Aurora Seguros S.A.) | R$ 360,00")]
    [InlineData("Seguradora: Aurora Seguros S.A.")]
    [InlineData("Nome | Aurora Seguros S.A.")]
    [InlineData("Cliente | Banco Kairo S.A.")]
    [InlineData("EMITENTE | CREDOR")]
    [InlineData("Veículo | Ford Ka SE 1.0 – ano/modelo 2017/2018 – usado")]
    [InlineData("Vendedor (favorecido do crédito) | Garagem Central Veículos Ltda.")]
    [InlineData("Laudo nº | VV-LAU-0609-338")]
    [InlineData("12. ATENDIMENTO. SAC: 0800 000 1010 · Ouvidoria: 0800 000 1011 · Banco Central: 145.")]
    [InlineData("facial. Código de verificação SHA-256: 19232431834e47c99d4f7065ead8b3a923690b78…")]
    [InlineData("Código 71589394630")]
    [InlineData("Vigência 2025-2026")]
    [InlineData("Espécie | Cédula de Crédito Bancário")]
    [InlineData("Cartão | Gama Elo Mais")]
    [InlineData("9. Forma de pagamento | Débito em conta corrente / boleto")]
    [InlineData("Conta | R$ 10,00")]
    [InlineData("Saldo em conta 1.234,56 no dia")]
    [InlineData("Emitida nos termos da Lei nº 10.931/2004 e da Resolução CMN nº 3.517/2007")]
    [InlineData("IOF | 0,38% + 0,0082% ao dia sobre o saldo financiado")]
    [InlineData("Juros do rotativo (15,29% a.m.) | R$ 0,00")]
    [InlineData("Parcelamento da fatura – parcela 1/10 | R$ 475,10")]
    [InlineData("Total a pagar (soma das parcelas) | R$ 1.234.567.890,12")]
    [InlineData("Gama Elo Mais · CNPJ 92.298.691/0001-80 | Referência: julho/2026")]
    public void Nao_mexe_no_que_a_extracao_usa(string linha) => Assert.Equal(linha, A(linha));

    [Fact]
    public void Nome_achado_pelo_rotulo_sai_do_texto_inteiro()
    {
        var r = Anonimizador.Anonimizar("""
            Nome | Camila Pereira Ferreira
            CPF | 869.985.299-20
            Camila Pereira Ferreira | Banco Aurora S.A.
            Proponente: CAMILA PEREIRA FERREIRA – CPF 869.985.299-20
            """);

        Assert.Equal("""
            Nome | [NOME]
            CPF | [CPF]
            [NOME] | Banco Aurora S.A.
            Proponente: [NOME] – CPF [CPF]
            """, r.Texto);
        Assert.Equal(3, r.Contagem[Anonimizador.Nome]);
        Assert.Equal(2, r.Contagem[Anonimizador.Cpf]);
        Assert.Equal(5, r.Total);
    }

    [Fact]
    public void Cabecalho_de_tabela_nao_e_tratado_como_valor()
    {
        Assert.Equal("Nome | CPF | RG", A("Nome | CPF | RG"));
    }

    [Fact]
    public void Texto_sem_dado_pessoal_nao_tem_contagem()
    {
        var r = Anonimizador.Anonimizar("Valor liberado | R$ 8.000,00");
        Assert.Equal(0, r.Total);
        Assert.Empty(r.Contagem);
    }

    [Fact]
    public void Prompts_explicam_os_marcadores()
    {
        foreach (var sistema in new[] { Prompt.Sistema, PromptFatura.Sistema })
        {
            Assert.Contains(Anonimizador.Marcador(Anonimizador.Nome), sistema);
            Assert.Contains(Anonimizador.Marcador(Anonimizador.Cpf), sistema);
            Assert.Contains("não tente preenchê-los nem deduzi-los", sistema);
        }
    }

    // ---------------------------------------------------------------- os 30 contratos e as 20 faturas sintéticos

    public static IEnumerable<object[]> Contratos() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "gabarito"), "CTR-*.json")
            .Order(StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    public static IEnumerable<object[]> Faturas() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "faturas", "pdf"), "*.pdf", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    /// <summary>O texto montado do PDF (null em build sem PdfPig).</summary>
    private static string? TextoDoPdf(string caminho)
    {
        try
        {
            using var s = File.OpenRead(caminho);
            return new ExtratorTextoPdfPig().Extrair(s);
        }
        catch (NotSupportedException)
        {
            return null; // build sem PdfPig
        }
    }

    // Valores em reais, percentuais, datas, mês/ano e CNPJ: o que a análise usa tem um destes formatos.
    private static readonly Regex Numeros = new(@"R\$\s?[\d.]+,\d{2}|\d+(?:,\d+)?%|\b\d{2}/\d{2}/\d{4}\b|\b\d{2}/\d{4}\b|\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}");

    private static Dictionary<string, int> Contar(string texto, Regex re) =>
        re.Matches(texto).GroupBy(m => m.Value).ToDictionary(g => g.Key, g => g.Count());

    private static int Ocorrencias(string texto, string valor) =>
        Regex.Matches(texto, @"(?<!\w)" + Regex.Escape(valor) + @"(?!\w)").Count;

    private static void SemOcorrencia(string texto, string valor, string id, string campo) =>
        Assert.True(Ocorrencias(texto, valor) == 0, $"{id}: sobrou {campo} «{valor}»");

    [Theory]
    [MemberData(nameof(Contratos))]
    public void Contrato_sintetico_perde_os_dados_pessoais_e_mantem_o_gabarito(string id)
    {
        var pasta = Dados.PastaSinteticos();
        if (TextoDoPdf(Path.Combine(pasta, "pdf", id + ".pdf")) is not { } lido) return;
        var original = Seguranca.Higienizar(lido).Texto;
        var enviado = A(original); // a mesma preparação de ExtratorContratoLlm.ExtrairDoTextoAsync
        var json = File.ReadAllText(Path.Combine(pasta, "gabarito", id + ".json"));
        var impresso = JsonNode.Parse(json)!["contrato_impresso"]!;
        var e = impresso["emitente"]!;

        // 1. Nenhum dado pessoal do gerador sobrou.
        var nome = e["nome"]!.GetValue<string>();
        Assert.Contains(nome, original);
        Assert.DoesNotContain(nome, enviado, StringComparison.OrdinalIgnoreCase);
        SemOcorrencia(enviado, e["cpf"]!.GetValue<string>(), id, "CPF");
        SemOcorrencia(enviado, e["rg"]!.GetValue<string>(), id, "RG");
        SemOcorrencia(enviado, Formato.Data(DateOnly.Parse(e["nascimento"]!.GetValue<string>())), id, "nascimento");
        SemOcorrencia(enviado, e["estado_civil"]!.GetValue<string>(), id, "estado civil");
        Assert.Contains("Profissão | [DADO PESSOAL]", enviado);
        var endereco = e["endereco"]!.GetValue<string>();
        SemOcorrencia(enviado, endereco.Split(" – ")[0], id, "endereço");
        var cep = Regex.Match(endereco, @"(\d{5})-(\d{3})");
        Assert.DoesNotMatch(cep.Groups[1].Value + @"-\s?" + cep.Groups[2].Value, enviado);
        if (impresso["veiculo"] is null)
            foreach (Match m in Regex.Matches(impresso["conta_credito"]!.GetValue<string>(), @"\d[\d-]*"))
                SemOcorrencia(enviado, m.Value, id, "agência/conta");
        if (impresso["beneficio"] is { } b)
            SemOcorrencia(enviado, b["nb"]!.GetValue<string>(), id, "NB");
        if (impresso["vinculo"] is { } v)
            SemOcorrencia(enviado, v["matricula"]!.GetValue<string>(), id, "matrícula");
        if (impresso["veiculo"] is JsonObject ve)
            foreach (var k in new[] { "placa", "chassi", "renavam" })
                if (ve[k]!.GetValue<string>() is var s && !s.StartsWith("A ", StringComparison.Ordinal))
                    SemOcorrencia(enviado, s, id, k);
        var ip = Regex.Match(original, @"IP (\d+\.\d+\.\d+\.\d+)").Groups[1].Value;
        Assert.NotEmpty(ip);
        SemOcorrencia(enviado, ip, id, "IP");

        // 2. Nada do que a análise usa sumiu: cada valor do gabarito aparece o mesmo número de vezes.
        var c = Gabarito.Carregar(json).Contrato;
        var valores = new List<string>
        {
            c.Instituicao.Nome, c.Instituicao.Cnpj!, Formato.Brl(c.ValorLiberado), Formato.Brl(c.ValorTotalFinanciado),
            Formato.Brl(c.Iof), Formato.Brl(c.ValorParcela), Formato.Data(c.DataEmissao), Formato.Data(c.PrimeiroVencimento),
            $"{c.NumeroParcelas} parcelas",
        };
        valores.AddRange(c.Tarifas.Values.Select(Formato.Brl));
        if (c.Seguro is { } seg)
        {
            if (seg.Premio > 0) valores.Add(Formato.Brl(seg.Premio));
            if (seg.Seguradora is not null) valores.Add(seg.Seguradora);
        }
        foreach (var p in new[] { c.TaxaJurosAmDeclarada, c.TaxaJurosAaDeclarada, c.CetAmDeclarado, c.CetAaDeclarado })
            if (p is { } pv) valores.Add(Formato.Pct(pv));
        if (c.Veiculo is { } vei)
        {
            if (vei.Descricao is not null) valores.Add(vei.Descricao);
            if (vei.LaudoAvaliacao is not null) valores.Add(vei.LaudoAvaliacao);
        }
        if (c.Cliente.RendaMensal is { } renda) valores.Add(Formato.Brl(renda));
        if (c.Cliente.ClienteDesde is { } desde) valores.Add(Formato.Mes(desde.Year, desde.Month));
        if (c.Cliente.ParcelasConsignadasExistentes is { } pc) valores.Add(Formato.Brl(pc));

        foreach (var valor in valores)
        {
            var antes = original.Split(valor).Length - 1;
            Assert.True(antes > 0, $"{id}: «{valor}» não está no texto do PDF");
            Assert.True(antes == enviado.Split(valor).Length - 1, $"{id}: «{valor}» sumiu do texto enviado");
        }

        // 3. Todo valor em reais, percentual, data e CNPJ continua igual, menos a data de nascimento.
        var nascimento = Formato.Data(DateOnly.Parse(e["nascimento"]!.GetValue<string>()));
        var esperado = Contar(original, Numeros);
        esperado.Remove(nascimento);
        var obtido = Contar(enviado, Numeros);
        Assert.Equal(esperado.OrderBy(k => k.Key, StringComparer.Ordinal), obtido.OrderBy(k => k.Key, StringComparer.Ordinal));

        // 4. Nenhuma linha some nem se junta: o modelo vê a mesma estrutura.
        Assert.Equal(original.Split('\n').Length, enviado.Split('\n').Length);
    }

    [Theory]
    [MemberData(nameof(Faturas))]
    public void Fatura_sintetica_perde_os_dados_pessoais_e_mantem_os_valores(string arquivo)
    {
        var pasta = Path.Combine(Dados.PastaSinteticos(), "faturas");
        var codigo = arquivo[..7];
        if (TextoDoPdf(Path.Combine(pasta, "pdf", codigo, arquivo + ".pdf")) is not { } lido) return;
        var original = Seguranca.Higienizar(lido).Texto;
        var enviado = A(original); // a mesma preparação de ExtratorFaturasLlm
        var g = JsonNode.Parse(File.ReadAllText(Path.Combine(pasta, "gabarito", codigo + ".json")))!;
        var t = g["titular"]!;

        var nome = t["nome"]!.GetValue<string>();
        Assert.Contains(nome, original);
        Assert.DoesNotContain(nome, enviado, StringComparison.OrdinalIgnoreCase);
        SemOcorrencia(enviado, t["cpf"]!.GetValue<string>(), arquivo, "CPF");
        Assert.DoesNotContain("final " + t["cartao_final"]!.GetValue<string>(), enviado);
        Assert.Contains("Cartão | [CARTAO]", enviado);

        Assert.Contains(g["conjunto"]!["emissor"]!.GetValue<string>(), enviado);
        Assert.Equal(Contar(original, Numeros).OrderBy(k => k.Key, StringComparer.Ordinal),
            Contar(enviado, Numeros).OrderBy(k => k.Key, StringComparer.Ordinal));
        Assert.Equal(original.Split('\n').Length, enviado.Split('\n').Length);
    }

    [Fact]
    public void Contrato_sintetico_anonimizado_duas_vezes_fica_igual()
    {
        if (TextoDoPdf(Path.Combine(Dados.PastaSinteticos(), "pdf", "CTR-016.pdf")) is not { } lido) return;
        var uma = A(Seguranca.Higienizar(lido).Texto);
        Assert.Equal(uma, A(uma));
    }

    // ---------------------------------------------------------------- o extrator usa o Anonimizador

    /// <summary>LLM de teste que guarda o que recebeu e responde um JSON fixo.</summary>
    private sealed class LlmEspiao(string resposta) : IClienteLlm
    {
        public List<string> Recebidos { get; } = [];

        public Task<string> CompletarAsync(string sistema, string usuario, CancellationToken ct = default)
        {
            lock (Recebidos) Recebidos.Add(usuario);
            return Task.FromResult(resposta);
        }
    }

    [Fact]
    public async Task Extrator_de_contrato_manda_o_texto_sem_dados_pessoais()
    {
        var pasta = Dados.PastaSinteticos();
        var pdf = Path.Combine(pasta, "pdf", "CTR-001.pdf");
        if (TextoDoPdf(pdf) is null) return;
        var json = File.ReadAllText(Path.Combine(pasta, "gabarito", "CTR-001.json"));
        var llm = new LlmEspiao(JsonSerializer.Serialize(Gabarito.Carregar(json).Contrato, Json.Opcoes));

        await using var s = File.OpenRead(pdf);
        var r = await new ExtratorContratoLlm(new ExtratorTextoPdfPig(), llm).ExtrairDetalhadoAsync(s);

        Assert.NotNull(r.Resultado.Contrato);
        var enviado = Assert.Single(llm.Recebidos);
        var e = JsonNode.Parse(json)!["contrato_impresso"]!["emitente"]!;
        Assert.DoesNotContain(e["nome"]!.GetValue<string>(), enviado, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(e["cpf"]!.GetValue<string>(), enviado);
        Assert.Contains("Nome | [NOME]", enviado);
        Assert.Contains("Renda mensal declarada | R$ 4.800,00", enviado);
    }

    [Fact]
    public async Task Extrator_de_faturas_manda_o_texto_sem_dados_pessoais()
    {
        var pasta = Path.Combine(Dados.PastaSinteticos(), "faturas");
        var caso = GabaritoCartao.Carregar(File.ReadAllText(Path.Combine(pasta, "gabarito", "FAT-001.json")));
        var pdf = Path.Combine(pasta, "pdf", caso.Pdfs[0]);
        if (TextoDoPdf(pdf) is null) return;
        var llm = new LlmEspiao("{}");

        await new ExtratorFaturasLlm(new ExtratorTextoPdfPig(), llm).ExtrairAsync([new ArquivoFatura(Path.GetFileName(pdf), File.ReadAllBytes(pdf))]);

        Assert.NotEmpty(llm.Recebidos);
        var t = JsonNode.Parse(File.ReadAllText(Path.Combine(pasta, "gabarito", "FAT-001.json")))!["titular"]!;
        foreach (var enviado in llm.Recebidos)
        {
            Assert.DoesNotContain(t["nome"]!.GetValue<string>(), enviado, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(t["cpf"]!.GetValue<string>(), enviado);
            Assert.Contains("CPF | [CPF]", enviado);
        }
    }
}
