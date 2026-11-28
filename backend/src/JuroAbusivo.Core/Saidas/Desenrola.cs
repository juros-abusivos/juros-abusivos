using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Saidas;

/// <summary>
/// Regras do Desenrola 2.0 (MP 1.355/2026). Valores em appsettings ("Desenrola") porque a MP pode
/// ser prorrogada ou convertida em lei com outros números.
/// Conferido em 24/11/2026 na ficha do Congresso: a MP 1.355 perdeu a eficácia em 31/08/2026, sem virar lei
/// (congressonacional.leg.br/materias/medidas-provisorias/-/mpv/173846). O produto diz "prazo encerrado".
/// O Desenrola 3.0 (MP 1.393/2026, vigente até 04/03/2027) tem outras regras e ainda não tem adesão do consumidor
/// (repasse previsto para fev/2027): não reaproveite estas regras para ele. A tela de Saídas só informa.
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
}

public sealed record DividaParaDesenrola(Modalidade Modalidade, DateOnly DataContratacao, int DiasEmAtraso);

public sealed record ResultadoElegibilidade(bool Elegivel, IReadOnlyList<string> Motivos);

public static class Desenrola
{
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
