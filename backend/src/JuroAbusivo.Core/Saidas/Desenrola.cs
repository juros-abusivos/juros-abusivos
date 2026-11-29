using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Saidas;

/// <summary>
/// Regras do Desenrola 2.0 (MP 1.355/2026). Valores em appsettings ("Desenrola") porque a MP pode
/// ser prorrogada ou convertida em lei com outros números.
/// Situação: a adesão de pessoas físicas foi prorrogada até 31/08/2026, data em que a MP perdeu a validade.
/// Em 28/11/2026 não havia notícia de nova prorrogação: o produto diz "adesão encerrada" e mostra outras saídas.
/// Se o governo reabrir, basta mudar Desenrola:PrazoAdesao e Desenrola:VerificadoEm no appsettings.
/// Fontes (conferidas em 24/11/2026): MP 1.355 sem eficácia desde 31/08/2026, sem virar lei
/// (congressonacional.leg.br/materias/medidas-provisorias/-/mpv/173846). O Desenrola 3.0 (MP 1.393/2026, vigente até
/// 04/03/2027) tem outras regras e ainda não tem adesão do consumidor: não reaproveite estas regras para ele.
/// </summary>
public sealed record RegrasDesenrola
{
    public Modalidade[] Modalidades { get; init; } =
        [Modalidade.CartaoRotativo, Modalidade.CartaoParcelado, Modalidade.ChequeEspecial, Modalidade.CreditoPessoalNaoConsignado];
    public DateOnly ContratadoAte { get; init; } = new(2026, 1, 31);
    public int AtrasoMinimoDias { get; init; } = 90;
    public int AtrasoMaximoDias { get; init; } = 730;
    public double SalarioMinimo { get; init; } = 1621.00;
    public double RendaMaximaEmSalarios { get; init; } = 5;
    public DateOnly PrazoAdesao { get; init; } = new(2026, 8, 31);

    /// <summary>Última vez que alguém conferiu o prazo nas fontes oficiais. A tela mostra essa data.</summary>
    public DateOnly VerificadoEm { get; init; } = new(2026, 11, 28);
}

/// <summary>Se a adesão está aberta hoje. A tela usa para não oferecer um programa encerrado.</summary>
public sealed record SituacaoDesenrola(bool Aberto, DateOnly PrazoAdesao, DateOnly VerificadoEm);

public sealed record DividaParaDesenrola(Modalidade Modalidade, DateOnly DataContratacao, int DiasEmAtraso);

public sealed record ResultadoElegibilidade(bool Elegivel, IReadOnlyList<string> Motivos);

public static class Desenrola
{
    public static SituacaoDesenrola Situacao(DateOnly hoje, RegrasDesenrola? regras = null)
    {
        var r = regras ?? new RegrasDesenrola();
        return new SituacaoDesenrola(hoje <= r.PrazoAdesao, r.PrazoAdesao, r.VerificadoEm);
    }

    public static ResultadoElegibilidade Verificar(DividaParaDesenrola d, double rendaMensal, DateOnly hoje, RegrasDesenrola? regras = null)
    {
        var r = regras ?? new RegrasDesenrola();
        var motivos = new List<string>();

        if (hoje > r.PrazoAdesao)
            motivos.Add($"O prazo de adesão terminou em {Formato.Data(r.PrazoAdesao)}.");
        if (!r.Modalidades.Contains(d.Modalidade))
            motivos.Add($"{d.Modalidade.Nome()} não está entre as modalidades do programa.");
        if (d.DataContratacao > r.ContratadoAte)
            motivos.Add($"A dívida foi contratada depois de {Formato.Data(r.ContratadoAte)}.");
        if (d.DiasEmAtraso < r.AtrasoMinimoDias)
            motivos.Add($"O atraso ({d.DiasEmAtraso} dias) é menor que {r.AtrasoMinimoDias} dias.");
        if (d.DiasEmAtraso > r.AtrasoMaximoDias)
            motivos.Add($"O atraso ({d.DiasEmAtraso} dias) passa de {r.AtrasoMaximoDias} dias.");
        var teto = r.SalarioMinimo * r.RendaMaximaEmSalarios;
        if (rendaMensal > teto)
            motivos.Add($"A renda ({Formato.Brl(rendaMensal)}) passa de {r.RendaMaximaEmSalarios} salários mínimos ({Formato.Brl(teto)}).");

        return new ResultadoElegibilidade(motivos.Count == 0, motivos);
    }
}
