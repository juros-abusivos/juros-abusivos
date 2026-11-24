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

    public string PastaCache { get; set; } = "../../../dados/cache";

    /// <summary>
    /// Nome da modalidade na Olinda (campo "Modalidade" de TaxasJurosDiariaPorInicioPeriodo).
    /// CONFIRMAR com: curl "{OlindaBaseUrl}TaxasJurosDiariaPorInicioPeriodo?$top=50&$format=json&$select=Segmento,Modalidade"
    /// </summary>
    public Dictionary<Modalidade, string> ModalidadesOlinda { get; set; } = new()
    {
        [Modalidade.CreditoPessoalNaoConsignado] = "Crédito pessoal não consignado - Pré-fixado",
        [Modalidade.AquisicaoVeiculos] = "Aquisição de veículos - Pré-fixado",
        [Modalidade.ConsignadoInss] = "Crédito pessoal consignado INSS - Pré-fixado",
        [Modalidade.ConsignadoClt] = "Crédito pessoal consignado privado - Pré-fixado",
        [Modalidade.ConsignadoServidorPublico] = "Crédito pessoal consignado público - Pré-fixado",
        [Modalidade.CartaoRotativo] = "Cartão de crédito - rotativo total - Pré-fixado",
        [Modalidade.CartaoParcelado] = "Cartão de crédito - parcelado - Pré-fixado",
        [Modalidade.ChequeEspecial] = "Cheque especial - Pré-fixado",
    };

    /// <summary>
    /// Séries SGS da taxa média mensal de novas operações de crédito livre para pessoas físicas.
    /// </summary>
    public Dictionary<Modalidade, SerieSgs> SeriesSgs { get; set; } = new()
    {
        [Modalidade.CreditoPessoalNaoConsignado] = new SerieSgs { Codigo = 25464, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.AquisicaoVeiculos] = new SerieSgs { Codigo = 25471, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.ConsignadoInss] = new SerieSgs { Codigo = 25468, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.ConsignadoClt] = new SerieSgs { Codigo = 25466, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.ConsignadoServidorPublico] = new SerieSgs { Codigo = 25467, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.CartaoRotativo] = new SerieSgs { Codigo = 25477, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.CartaoParcelado] = new SerieSgs { Codigo = 25478, Unidade = UnidadeTaxa.AoMes },
        [Modalidade.ChequeEspecial] = new SerieSgs { Codigo = 25463, Unidade = UnidadeTaxa.AoMes },
    };
}

public enum UnidadeTaxa { AoMes, AoAno }

public sealed class SerieSgs
{
    public int Codigo { get; set; }
    public UnidadeTaxa Unidade { get; set; } = UnidadeTaxa.AoAno;
}
