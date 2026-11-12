namespace JuroAbusivo.Core.Modelos;

/// <summary>
/// Modalidades. Serializadas em snake_case ("credito_pessoal_nao_consignado"), o mesmo vocabulário
/// do gabarito dos contratos sintéticos e do prompt de extração.
/// </summary>
public enum Modalidade
{
    CreditoPessoalNaoConsignado,
    AquisicaoVeiculos,
    ConsignadoInss,
    ConsignadoClt,
    ConsignadoServidorPublico,
    CartaoRotativo,
    CartaoParcelado,
    ChequeEspecial,
}

public static class ModalidadeExt
{
    public static bool EhConsignado(this Modalidade m) =>
        m is Modalidade.ConsignadoInss or Modalidade.ConsignadoClt or Modalidade.ConsignadoServidorPublico;

    public static string Nome(this Modalidade m) => m switch
    {
        Modalidade.CreditoPessoalNaoConsignado => "Crédito pessoal não consignado",
        Modalidade.AquisicaoVeiculos => "Financiamento de veículo",
        Modalidade.ConsignadoInss => "Consignado INSS",
        Modalidade.ConsignadoClt => "Consignado CLT (Crédito do Trabalhador)",
        Modalidade.ConsignadoServidorPublico => "Consignado de servidor público",
        Modalidade.CartaoRotativo => "Rotativo do cartão",
        Modalidade.CartaoParcelado => "Parcelamento da fatura",
        Modalidade.ChequeEspecial => "Cheque especial",
        _ => m.ToString(),
    };
}

/// <summary>Chaves conhecidas do dicionário de tarifas (as mesmas do gabarito).</summary>
public static class TiposTarifa
{
    public const string Cadastro = "cadastro";
    public const string Avaliacao = "avaliacao";
    public const string Registro = "registro";
    public const string TituloCapitalizacao = "titulo_capitalizacao";
    public const string Assistencia = "assistencia";
}

public sealed record Instituicao(string Nome, string? Cnpj = null);

public sealed record Seguro(double Premio, string? Seguradora, bool Optou, bool TermoApartado);

public sealed record Veiculo(string? Descricao, bool ZeroKm, string? LaudoAvaliacao);

/// <param name="ClienteDesde">Mês de início do relacionamento (dia 1). Igual ao mês da emissão = cliente novo.</param>
/// <param name="ParcelasConsignadasExistentes">Outras parcelas consignadas já descontadas (para a margem de 35%).</param>
public sealed record Cliente(
    double? RendaMensal = null,
    DateOnly? ClienteDesde = null,
    double? ParcelasConsignadasExistentes = null);

/// <summary>
/// O que a extração (OCR + LLM) devolve e o usuário confirma campo a campo.
/// Tudo o que é cálculo sai daqui por código determinístico; o LLM nunca calcula.
/// </summary>
public sealed record ContratoExtraido
{
    public required Instituicao Instituicao { get; init; }
    public required Modalidade Modalidade { get; init; }
    public required DateOnly DataEmissao { get; init; }
    public required DateOnly PrimeiroVencimento { get; init; }
    public required int NumeroParcelas { get; init; }
    public required double ValorParcela { get; init; }

    /// <summary>Valor que chegou de fato ao cliente (ou ao vendedor do bem). Base do CET.</summary>
    public required double ValorLiberado { get; init; }

    /// <summary>Valor total da CCB = liberado + tarifas + seguro + IOF. Base da taxa efetiva.</summary>
    public required double ValorTotalFinanciado { get; init; }

    public double Iof { get; init; }
    public Dictionary<string, double> Tarifas { get; init; } = new();
    public Seguro? Seguro { get; init; }

    public double? TaxaJurosAmDeclarada { get; init; }
    public double? TaxaJurosAaDeclarada { get; init; }
    public double? CetAmDeclarado { get; init; }
    public double? CetAaDeclarado { get; init; }

    /// <summary>Existe cláusula expressa de capitalização mensal? (Súmulas 539 e 541/STJ)</summary>
    public bool? CapitalizacaoMensalPactuada { get; init; }

    public Veiculo? Veiculo { get; init; }
    public Cliente Cliente { get; init; } = new();
}
