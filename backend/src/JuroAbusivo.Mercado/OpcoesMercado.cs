using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Mercado;

/// <summary>Seção "Mercado" do appsettings.</summary>
public sealed class OpcoesMercado
{
    /// <summary>Usar as APIs do BC. Desligue para demo offline (só semente + cache).</summary>
    public bool UsarApisBcb { get; set; } = true;

    public string OlindaBaseUrl { get; set; } = "https://olinda.bcb.gov.br/olinda/servico/taxaJuros/versao/v2/odata/";
    public string SgsBaseUrl { get; set; } = "https://api.bcb.gov.br/dados/serie/";

    /// <summary>Arquivo com médias por modalidade e mês (gerado junto com os contratos sintéticos).</summary>
    public string ArquivoSemente { get; set; } = "../../../dados/sinteticos/referencias_mercado.json";

    /// <summary>Opcional: ranking por instituição salvo da Olinda, para demo sem rede.</summary>
    public string? ArquivoRankingSemente { get; set; } = "../../../dados/mercado/ranking_instituicoes.json";
    public string ArquivoReclamacoes { get; set; } = "../../../dados/mercado/reclamacoes_bcb.json";

    public string PastaCache { get; set; } = "../../../dados/cache";

    /// <summary>
    /// Nome da modalidade na Olinda (campo "Modalidade" de TaxasJurosDiariaPorInicioPeriodo).
    /// </summary>
    public Dictionary<Modalidade, string> ModalidadesOlinda { get; set; } = new()
    {
        [Modalidade.CreditoPessoalNaoConsignado] = "Crédito pessoal não consignado - Prefixado",
        [Modalidade.AquisicaoVeiculos] = "Aquisição de veículos - Prefixado",
        [Modalidade.ConsignadoInss] = "Crédito pessoal consignado INSS - Prefixado",
        [Modalidade.ConsignadoClt] = "Crédito pessoal consignado privado - Prefixado",
        [Modalidade.ConsignadoServidorPublico] = "Crédito pessoal consignado público - Prefixado",
        [Modalidade.CartaoRotativo] = "Cartão de crédito - rotativo total - Prefixado",
        [Modalidade.CartaoParcelado] = "Cartão de crédito - parcelado - Prefixado",
        [Modalidade.ChequeEspecial] = "Cheque especial - Prefixado",
    };

    /// <summary>
    /// Séries SGS de taxa média PF por modalidade. Só 20749 (veículos, % a.a.) foi confirmada na pesquisa.
    /// As demais ficam vazias até alguém confirmar no SGS (https://www3.bcb.gov.br/sgspub) — enquanto isso, usa a semente.
    /// </summary>
    public Dictionary<Modalidade, SerieSgs> SeriesSgs { get; set; } = new()
    {
        [Modalidade.AquisicaoVeiculos] = new SerieSgs { Codigo = 20749, Unidade = UnidadeTaxa.AoAno },
    };
}

public enum UnidadeTaxa { AoMes, AoAno }

public sealed class SerieSgs
{
    public int Codigo { get; set; }
    public UnidadeTaxa Unidade { get; set; } = UnidadeTaxa.AoAno;
}
