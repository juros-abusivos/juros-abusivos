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
    /// Tempo máximo de cada chamada ao SGS e à Olinda. A Olinda responde em até ~1 s; quando o SGS está fora,
    /// esperar mais não ajuda, e quem paga a espera é a pessoa na tela (medição de 12/12/2026).
    /// </summary>
    public int TimeoutSegundos { get; set; } = 5;

    /// <summary>Depois de uma resposta vazia (mês ainda não publicado), não reconsulta a mesma API por este tempo.</summary>
    public int MinutosSemReconsultarVazio { get; set; } = 360;

    /// <summary>Depois de uma falha ou timeout, não reconsulta a mesma API por este tempo.</summary>
    public int MinutosSemReconsultarFalha { get; set; } = 15;

    /// <summary>Consulta o Mapa de cada modalidade logo depois de subir, para a primeira visita já achar o cache.</summary>
    public bool AquecerAoIniciar { get; set; } = true;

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
