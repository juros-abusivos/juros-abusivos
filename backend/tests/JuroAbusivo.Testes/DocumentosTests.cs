using JuroAbusivo.Core;
using JuroAbusivo.Core.Analise;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Saidas;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Mercado;

namespace JuroAbusivo.Testes;

/// <summary>
/// Documento pronto (E4). As regras de redação valem para todos os documentos que o corpus sintético gera:
/// nada de "abusivo" ou "ilegal", prazo de 10 dias, lembrete de continuar pagando.
/// </summary>
public class DocumentosTests
{
    private static readonly string Pasta = Dados.PastaSinteticos();
    private static readonly AnalisadorContrato Analisador = new(new FonteSemente(Path.Combine(Pasta, "referencias_mercado.json")));

    private static readonly TipoDocumento[] TiposDeContrato =
        [TipoDocumento.CancelamentoSeguro, TipoDocumento.EstornoTarifa, TipoDocumento.ReclamacaoSac, TipoDocumento.ReclamacaoConsumidorGov];

    private static async Task<(ContratoExtraido Contrato, ResultadoAnalise Analise)> Analisar(string id)
    {
        var caso = Gabarito.Carregar(File.ReadAllText(Path.Combine(Pasta, "gabarito", id + ".json")));
        return (caso.Contrato, await Analisador.AnalisarAsync(caso.Contrato, caso.DataReferencia));
    }

    private static IEnumerable<AnaliseCartao> AnalisesCartao() =>
        GabaritoCartao.CarregarPasta(Path.Combine(Pasta, "faturas", "gabarito"))
            .Select(c => new AnalisadorCartao().Analisar(c.Conjunto.Emissor, c.Conjunto.Faturas));

    private static readonly PedidoPlano PlanoComVeiculo = new(3800, 2350,
    [
        new("Banco Fictício Alfa", Modalidade.CartaoRotativo, 6800, 1020),
        new("Financeira Fictícia Delta", Modalidade.CreditoPessoalNaoConsignado, 9400, 880),
        new("Banco Fictício Gama", Modalidade.AquisicaoVeiculos, 18000, 300),
    ], null);

    /// <summary>Todo texto do documento, inclusive anexo e orientações.</summary>
    private static string Texto(Documento d) => string.Join("\n",
        new[] { d.Titulo, d.Destinatario, d.Canal }
            .Concat(d.Paragrafos)
            .Concat(d.Anexo is null ? [] : [d.Anexo.Titulo, .. d.Anexo.Linhas.SelectMany(l => l)])
            .Concat(d.Orientacoes));

    private static void ConfereRedacao(Documento d, string origem)
    {
        var texto = Texto(d);
        Assert.False(texto.Contains("abusiv", StringComparison.OrdinalIgnoreCase), $"{origem}/{d.Tipo} diz \"abusivo\"");
        Assert.False(texto.Contains("ilegal", StringComparison.OrdinalIgnoreCase), $"{origem}/{d.Tipo} diz \"ilegal\"");
        Assert.False(texto.Contains("pare de pagar", StringComparison.OrdinalIgnoreCase), $"{origem}/{d.Tipo} orienta parar de pagar");
        // O plano vai ao Procon ou à Defensoria, para uma audiência: não há prazo de resposta a pedir.
        if (d.Tipo != TipoDocumento.PlanoSuperendividamento)
            Assert.True(texto.Contains("10 dias"), $"{origem}/{d.Tipo} não pede resposta em 10 dias");
        Assert.True(d.Orientacoes.Any(o => o.StartsWith("Continue pagando", StringComparison.Ordinal)), $"{origem}/{d.Tipo} não lembra de continuar pagando");
        Assert.NotEmpty(d.Paragrafos);
        Assert.All(d.Paragrafos, p => Assert.False(string.IsNullOrWhiteSpace(p), $"{origem}/{d.Tipo} tem parágrafo vazio"));
        Assert.All(d.Anexo?.Linhas ?? [], l => Assert.Equal(2, l.Length));
    }

    [Fact]
    public async Task Todo_documento_do_corpus_segue_as_regras_de_redacao()
    {
        var gerados = new Dictionary<TipoDocumento, int>();
        void Conta(TipoDocumento t) => gerados[t] = gerados.GetValueOrDefault(t) + 1;

        foreach (var arq in Directory.GetFiles(Path.Combine(Pasta, "gabarito"), "CTR-*.json").Order())
        {
            var id = Path.GetFileNameWithoutExtension(arq);
            var (c, a) = await Analisar(id);
            foreach (var tipo in TiposDeContrato)
            {
                var pedido = new PedidoDocumento(tipo, c, a);
                if (Documentos.Validar(pedido).Count > 0) continue;
                ConfereRedacao(Documentos.Gerar(pedido), id);
                Conta(tipo);
            }
        }
        foreach (var cartao in AnalisesCartao().Where(x => x.Teto.Ultrapassou))
        {
            ConfereRedacao(Documentos.Gerar(new(TipoDocumento.ContestacaoCartao, Cartao: cartao)), cartao.Emissor);
            Conta(TipoDocumento.ContestacaoCartao);
        }
        ConfereRedacao(Documentos.Gerar(new(TipoDocumento.PlanoSuperendividamento, Plano: Superendividamento.Montar(PlanoComVeiculo))), "plano");
        Conta(TipoDocumento.PlanoSuperendividamento);

        // O corpus exercita os seis modelos; a reclamação no Consumidor.gov.br vale para qualquer contrato.
        Assert.All(Enum.GetValues<TipoDocumento>(), t => Assert.True(gerados.GetValueOrDefault(t) > 0, $"nenhum {t} gerado"));
        Assert.Equal(30, gerados[TipoDocumento.ReclamacaoConsumidorGov]);
    }

    [Fact]
    public async Task Seguro_com_termo_apartado_nao_afirma_que_faltou_o_termo()
    {
        var (c, a) = await Analisar("CTR-002");
        var d = Documentos.Gerar(new(TipoDocumento.CancelamentoSeguro, c with { Seguro = c.Seguro! with { TermoApartado = true } }, a));
        Assert.DoesNotContain("sem termo de adesão separado", string.Join(' ', d.Paragrafos));
    }

    [Fact]
    public async Task Consignado_mantem_a_sigla_em_maiusculas()
    {
        var (c, a) = await Analisar("CTR-003");
        Assert.Contains("contrato de consignado INSS", Documentos.Gerar(new(TipoDocumento.ReclamacaoConsumidorGov, c, a)).Paragrafos[0]);
    }

    [Fact]
    public async Task Cancelamento_do_seguro_da_CTR_002_cita_o_premio_e_o_Tema_972()
    {
        var (c, a) = await Analisar("CTR-002");
        Assert.Contains(a.Sinais, s => s.Codigo == "seguro_sem_opcao");

        var d = Documentos.Gerar(new(TipoDocumento.CancelamentoSeguro, c, a));
        var texto = Texto(d);
        Assert.Contains(Formato.Brl(c.Seguro!.Premio), texto);
        Assert.Contains(c.Instituicao.Nome, d.Destinatario);
        Assert.Contains("Tema 972", texto);
        Assert.Contains("[seu nome completo]", d.Paragrafos[0]);
        Assert.Contains("[seu CPF]", d.Paragrafos[0]);
        Assert.Contains(d.Anexo!.Linhas, l => l[0].StartsWith("CET recalculado") && l[1] == $"{Formato.Pct(a.Calculo.CetRealAa)} ao ano");
    }

    [Fact]
    public async Task Estorno_junta_dois_sinais_da_mesma_tarifa_e_nao_soma_duas_vezes()
    {
        var (c, a) = await Analisar("CTR-002");
        c = c with { Tarifas = new() { [TiposTarifa.Avaliacao] = 450, [TiposTarifa.Cadastro] = 900 } };
        a = a with
        {
            Sinais =
            [
                new("avaliacao_sem_laudo", Gravidade.Media, "Tarifa de avaliação sem laudo.", "Res. CMN 3.919/2010"),
                new("avaliacao_em_zero_km", Gravidade.Media, "Avaliação cobrada em carro zero.", "Tema 958/STJ"),
                new("cadastro_cliente_existente", Gravidade.Media, "Cadastro cobrado de quem já era cliente.", "Súmula 566/STJ"),
            ],
        };

        var d = Documentos.Gerar(new(TipoDocumento.EstornoTarifa, c, a));
        var itens = d.Paragrafos.Where(p => char.IsDigit(p[0])).ToList();
        Assert.Equal(2, itens.Count);
        Assert.StartsWith("1. Tarifa de avaliação do bem de R$ 450,00:", itens[0]);
        Assert.Contains("Tema 958/STJ", itens[0]);
        Assert.Contains("Solicito o estorno de R$ 1.350,00", string.Join("\n", d.Paragrafos));
    }

    [Fact]
    public async Task Reclamacao_no_consumidor_gov_deixa_a_comparacao_com_a_media_so_no_anexo()
    {
        var (c, a) = await Analisar("CTR-002");
        var d = Documentos.Gerar(new(TipoDocumento.ReclamacaoConsumidorGov, c, a));
        var corpo = string.Join("\n", d.Paragrafos);
        foreach (var s in a.Sinais.Where(s => s.Codigo.StartsWith("taxa_") && s.Codigo != "taxa_efetiva_divergente"))
            Assert.DoesNotContain(s.Explicacao, corpo);
        Assert.Contains(d.Anexo!.Linhas, l => l[0].StartsWith("Taxa média do Banco Central"));
    }

    [Fact]
    public void Contestacao_do_cartao_pede_o_estorno_do_excedente()
    {
        var cartao = AnalisesCartao().First(x => x.Teto.Ultrapassou);
        var d = Documentos.Gerar(new(TipoDocumento.ContestacaoCartao, Cartao: cartao));
        Assert.Contains($"o estorno de {Formato.Brl(cartao.Teto.Excedente)}", string.Join("\n", d.Paragrafos));
        Assert.Contains("Lei 14.690/2023", Texto(d));
        Assert.StartsWith("Envie pelo SAC do emissor do cartão", d.Orientacoes[0]);
    }

    [Fact]
    public void Plano_marca_o_veiculo_como_fora_do_plano_no_anexo()
    {
        var plano = Superendividamento.Montar(PlanoComVeiculo);
        var d = Documentos.Gerar(new(TipoDocumento.PlanoSuperendividamento, Plano: plano));
        var veiculo = d.Anexo!.Linhas.Single(l => l[0].StartsWith("Banco Fictício Gama"));
        Assert.Equal("fora do plano: segue com R$ 300,00/mês", veiculo[1]);
        Assert.Equal(3, d.Anexo.Linhas.Count);
        // Viável: propõe a soma das parcelas (saldo ÷ prazo), não o disponível inteiro, para bater com a observação do plano.
        var soma = plano.Propostas.Where(x => !x.ForaDoPlano).Sum(x => x.ParcelaProposta);
        Assert.True(plano.Viavel && soma < plano.DisponivelMensal);
        Assert.Contains(d.Paragrafos, p => p.StartsWith($"Proponho destinar {Formato.Brl(soma)} por mês"));
        Assert.Contains(d.Paragrafos, p => p.Contains($"As parcelas somam {Formato.Brl(soma)} por mês"));
    }

    [Fact]
    public async Task Validar_diz_o_que_falta()
    {
        var (c, a) = await Analisar("CTR-002");
        Assert.Contains("um contrato com seguro", Documentos.Validar(new(TipoDocumento.CancelamentoSeguro)).Single());
        Assert.Contains("um contrato com seguro", Documentos.Validar(new(TipoDocumento.CancelamentoSeguro, c with { Seguro = null }, a)).Single());
        Assert.Contains("um contrato analisado", Documentos.Validar(new(TipoDocumento.EstornoTarifa, c)).Single());
        Assert.Contains("nenhuma tarifa", Documentos.Validar(new(TipoDocumento.EstornoTarifa, c, a with { Sinais = [] })).Single());
        Assert.Contains("divergência de cálculo", Documentos.Validar(new(TipoDocumento.ReclamacaoSac, c, a with { Sinais = [] })).Single());
        Assert.Contains("um plano montado", Documentos.Validar(new(TipoDocumento.PlanoSuperendividamento)).Single());

        var semExcedente = AnalisesCartao().First(x => x.Teto.Ultrapassou);
        semExcedente = semExcedente with { Teto = semExcedente.Teto with { Ultrapassou = false, Excedente = 0 } };
        Assert.Contains("do teto de 100%", Documentos.Validar(new(TipoDocumento.ContestacaoCartao, Cartao: semExcedente)).Single());

        Assert.Throws<ArgumentException>(() => Documentos.Gerar(new(TipoDocumento.ReclamacaoConsumidorGov)));
    }
}
