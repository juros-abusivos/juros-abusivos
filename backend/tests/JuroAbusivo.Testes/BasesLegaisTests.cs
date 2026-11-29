using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Saidas;

namespace JuroAbusivo.Testes;

/// <summary>
/// Afirmações legais do plano de superendividamento, conferidas no texto oficial em 29/11/2026 (DT-04).
/// Se alguém mudar um texto destes, confira de novo na lei antes de mudar o teste.
/// </summary>
public class BasesLegaisTests
{
    private static readonly PedidoPlano Pedido = new(3800, 2350,
    [
        new("Banco Alfa", Modalidade.CartaoRotativo, 6800, 1020),
        new("Banco Zeta", Modalidade.ConsignadoClt, 7300, 610),
        new("Financeira V", Modalidade.AquisicaoVeiculos, 30000, 400),
    ], null);

    [Fact]
    public void Os_180_dias_sao_do_plano_judicial_e_citam_o_104_B()
    {
        var p = Superendividamento.Montar(Pedido);

        // Errado (removido): os 180 dias não valem para o plano de conciliação.
        Assert.DoesNotContain(p.Observacoes, o => o.Contains("180 dias da homologação do plano"));
        Assert.Contains(p.Observacoes, o => o.Contains("180 dias") && o.Contains("104-B, § 4º") && o.Contains("juiz"));
    }

    [Fact]
    public void Garantia_real_fora_do_plano_cita_o_104_A_paragrafo_1()
    {
        var p = Superendividamento.Montar(Pedido);
        Assert.Contains(p.Observacoes, o => o.Contains("Financeira V") && o.Contains("104-A, §1º"));
        Assert.True(p.Propostas.Single(x => x.Credor == "Financeira V").ForaDoPlano);
    }

    [Fact]
    public void Consignado_mantem_a_forma_de_pagamento()
    {
        var p = Superendividamento.Montar(Pedido);
        Assert.Contains(p.Observacoes, o => o.Contains("consignado") && o.Contains("Decreto 11.150/2022, art. 6º"));
    }

    [Fact]
    public void Documento_do_plano_cita_os_artigos_o_credor_ausente_e_os_links_oficiais()
    {
        var d = Documentos.Gerar(new(TipoDocumento.PlanoSuperendividamento, Plano: Superendividamento.Montar(Pedido)));
        var texto = string.Join("\n", d.Paragrafos.Concat(d.Orientacoes));

        Assert.Contains("104-A a 104-C", texto);
        Assert.Contains("só recebe depois dos credores presentes (CDC, art. 104-A, § 2º)", texto);
        Assert.Contains("planalto.gov.br/ccivil_03/_ato2019-2022/2021/lei/l14181.htm", texto);
        Assert.Contains("planalto.gov.br/ccivil_03/_ato2019-2022/2022/decreto/D11150.htm", texto);
        Assert.Contains("bcb.gov.br/cidadaniafinanceira/registrato", texto);
        Assert.DoesNotContain("pode ficar sujeito ao plano.", texto); // versão incompleta antiga
    }
}
