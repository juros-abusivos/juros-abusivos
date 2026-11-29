using JuroAbusivo.Core.Analise;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Testes;

/// <summary>Regras do detector de golpe (E5): cada sinal, os avisos legítimos que não podem disparar e o tipo provável.</summary>
public class GolpeRegrasTests
{
    private static IReadOnlyList<string> Codigos(string m) => AnalisadorGolpe.Analisar(m).Alertas.Select(a => a.Codigo).ToList();

    [Theory]
    [InlineData("Para receber o empréstimo, deposite a taxa de liberação de R$ 290.", "pagamento_antecipado")]
    [InlineData("É preciso pagar as custas do processo antes do acordo.", "pagamento_antecipado")]
    [InlineData("Deixe as parcelas atrasarem que a gente negocia.", "pare_de_pagar")]
    [InlineData("Quitamos sua dívida pela metade, sem risco.", "promessa_resultado")]
    [InlineData("Crédito aprovado mesmo negativado!", "promessa_resultado")]
    [InlineData("Saiu um mandado contra você.", "contato_por_processo")]
    [InlineData("Responda em até 2 horas.", "urgencia")]
    [InlineData("Me manda o código que chegou por SMS para confirmar.", "dados_sensiveis")]
    [InlineData("Envie uma selfie segurando o documento.", "dados_sensiveis")]
    [InlineData("Instale o aplicativo de segurança AnyDesk para o técnico ajudar.", "acesso_remoto")]
    [InlineData("Faça o Pix para a chave 123.456.789-00, em nome do nosso correspondente.", "pagamento_para_terceiro")]
    [InlineData("Acesse bit.ly/revisao-ja e veja sua proposta.", "link_suspeito")]
    [InlineData("O Banco Central liberou valores a receber no seu CPF.", "uso_de_nome_oficial")]
    [InlineData("Não fale com o seu gerente sobre essa proposta.", "pedido_de_sigilo")]
    [InlineData("Fazemos o repasse sem precisar passar no banco, contrato de gaveta.", "pedido_de_sigilo")]
    [InlineData("Compramos o ágio do seu carro e assumimos as parcelas.", "repasse_de_bem")]
    [InlineData("Identificamos uma compra suspeita no seu cartão.", "alarme_falso")]
    public void Cada_sinal_e_reconhecido(string mensagem, string codigo)
    {
        var a = AnalisadorGolpe.Analisar(mensagem);
        var alerta = Assert.Single(a.Alertas, x => x.Codigo == codigo);
        Assert.Contains(alerta.Trecho, mensagem);
        Assert.False(string.IsNullOrWhiteSpace(alerta.OQueFazer));
    }

    [Theory]
    [InlineData("O banco nunca pede sua senha. Nunca informe sua senha ou o código recebido por SMS.")]
    [InlineData("Atenção: não instale aplicativos a pedido de desconhecidos.")]
    [InlineData("Não cobramos pagamento antecipado para liberar empréstimo.")]
    [InlineData("Sua fatura de novembro já está disponível no aplicativo oficial. Em caso de dúvida, ligue para o número do verso do cartão.")]
    public void Aviso_legitimo_nao_dispara_alerta_grave(string mensagem)
    {
        var a = AnalisadorGolpe.Analisar(mensagem);
        Assert.DoesNotContain(a.Alertas, x => x.Gravidade == Gravidade.Alta);
        Assert.NotEqual(RiscoGolpe.Alto, a.Risco);
    }

    [Theory]
    [InlineData("Nosso escritório faz a revisão de juros do seu financiamento e reduz a parcela em 60%. Pague a taxa de abertura hoje.", "falsa_revisional")]
    [InlineData("Empréstimo aprovado de R$ 10.000! Para liberar, deposite a taxa de análise de R$ 300 na chave 11 98765-4321.", "falso_emprestimo")]
    [InlineData("Limpamos seu nome do Serasa em 5 dias, garantido. Taxa de adesão de R$ 150 via Pix.", "limpa_nome")]
    [InlineData("Central de segurança: identificamos compra suspeita. Me passe o código que chegou por SMS para cancelar.", "falsa_central")]
    [InlineData("Desenrola: sua dívida tem 90% de desconto. Pague a taxa de cadastro do acordo pelo link bit.ly/desenrola.", "falso_orgao_oficial")]
    [InlineData("Compro seu carro financiado: pago o ágio à vista e assumo as parcelas. Só me entregar a chave hoje.", "golpe_do_agio")]
    public void Sinais_juntos_apontam_o_tipo_de_golpe(string mensagem, string tipo)
    {
        var a = AnalisadorGolpe.Analisar(mensagem);
        Assert.Equal(RiscoGolpe.Alto, a.Risco);
        Assert.Equal(tipo, a.Tipo?.Codigo);
        Assert.False(string.IsNullOrWhiteSpace(a.Tipo!.ComoFunciona));
        Assert.NotEmpty(a.SeJaPagou);
        Assert.Contains(a.SeJaPagou, p => p.Contains("MED"));
    }

    [Fact]
    public void Recomendacoes_comecam_pelas_acoes_dos_sinais_graves_e_nao_se_repetem()
    {
        var a = AnalisadorGolpe.Analisar("Chama no WhatsApp. Pare de pagar o banco e pague a taxa de abertura hoje.");

        var primeiraGrave = a.Alertas.First(x => x.Gravidade == Gravidade.Alta).OQueFazer;
        Assert.Contains(a.Recomendacoes.Take(2), r => r == primeiraGrave);
        Assert.Equal(a.Recomendacoes.Count, a.Recomendacoes.Distinct().Count());
        Assert.Contains(a.Recomendacoes, r => r.Contains("Continue pagando"));
    }

    [Fact]
    public void Desenrola_depois_do_prazo_diz_que_a_oferta_e_golpe()
    {
        var a = AnalisadorGolpe.Analisar("Aproveite o Desenrola: pague R$ 99 e limpe seu nome.", new DateOnly(2026, 8, 31), new DateOnly(2026, 11, 29));

        var alerta = Assert.Single(a.Alertas, x => x.Codigo == "uso_de_nome_oficial");
        Assert.Contains("terminou em 31/08/2026", alerta.OQueFazer);
    }

    [Fact]
    public void Caracteres_invisiveis_nao_escondem_o_sinal()
    {
        Assert.Contains("pare_de_pagar", Codigos("Pa​re de pa‍gar o banco."));
    }

    [Fact]
    public void Mensagem_sem_sinal_nao_traz_passos_de_quem_ja_pagou()
    {
        var a = AnalisadorGolpe.Analisar("Sua proposta de portabilidade foi registrada. Acompanhe pelo aplicativo oficial do banco.");
        Assert.Equal(RiscoGolpe.Baixo, a.Risco);
        Assert.Null(a.Tipo);
        Assert.Empty(a.SeJaPagou);
        Assert.NotEmpty(a.Recomendacoes);
    }
}
