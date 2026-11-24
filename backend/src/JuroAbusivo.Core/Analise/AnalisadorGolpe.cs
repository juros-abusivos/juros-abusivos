using System.Text.RegularExpressions;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Analise;

public enum RiscoGolpe { Baixo, Medio, Alto }

public sealed record AlertaGolpe(string Codigo, string Trecho, string Explicacao, Gravidade Gravidade);

public sealed record AnaliseGolpe(
    RiscoGolpe Risco, IReadOnlyList<AlertaGolpe> Alertas, IReadOnlyList<string> Recomendacoes);

public static class AnalisadorGolpe
{
    private const RegexOptions OpcoesRegex = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    private sealed record Regra(string Codigo, string Padrao, Gravidade Gravidade, string Explicacao)
    {
        public Regex Expressao { get; } = new(Padrao, OpcoesRegex);
    }

    private static readonly Regra[] Regras =
    [
        new("pagamento_antecipado",
            @"(taxa|pagamento|dep[oó]sito|pix|boleto)[^.!?\n]{0,50}(antecipad|adiantad|libera[çc][aã]o|antes d|para liberar|de abertura)",
            Gravidade.Alta, "Pedido de pagamento antes do serviço. Banco e advogado sério não cobram para \"liberar\" acordo ou revisão."),
        new("pare_de_pagar",
            @"(pare|parar|suspend[a-z0-9_]*|deix[a-z0-9_]* de|n[aã]o (precisa )?pag)[^.!?\n]{0,15}pag",
            Gravidade.Alta, "Orientação para parar de pagar. No financiamento de veículo, isso leva à busca e apreensão do carro."),
        new("promessa_resultado",
            @"(garant[a-z0-9_]*|100 ?%|certeza|reduz[a-z0-9_]*[^.!?\n]{0,25}[0-9]{2} ?%|quita[a-z0-9_]* (com|por)|limp[a-z0-9_]* (o )?(seu )?nome)",
            Gravidade.Alta, "Promessa de resultado. Ninguém pode garantir o resultado de uma revisão; a OAB proíbe esse tipo de promessa."),
        new("contato_por_processo",
            @"(processo|busca e apreens[aã]o|a[çc][aã]o judicial|consta (em|um) )",
            Gravidade.Media, "Contato a partir de um processo. Golpistas copiam dados de processos públicos para parecer oficiais."),
        new("urgencia",
            @"(hoje|[uú]ltim[ao]s? (dia|vaga|chance)|urgente|imediat[a-z0-9_]*|s[oó] at[eé] amanh[aã]|prazo final)",
            Gravidade.Media, "Pressa artificial para você decidir sem pesquisar."),
        new("canal_informal",
            @"(whats\s?app|zap\b|wa\.me|telegram)",
            Gravidade.Baixa, "Contato só por aplicativo de mensagem, sem canal oficial verificável.")
    ];

    private static readonly Regex Advogado = new(@"advogad[a-z0-9_]*|escrit[oó]rio|dra?\.", OpcoesRegex);
    private static readonly Regex NumeroOab = new(@"OAB\s*/?\s*[A-Z]{2}\s*[0-9]", OpcoesRegex);
    private static readonly IReadOnlyList<string> Recomendacoes = Array.AsReadOnly(new[]
    {
        "Não faça nenhum pagamento antecipado e não envie fotos de documentos.",
        "Continue pagando as parcelas do contrato.",
        "Confira o advogado no Cadastro Nacional dos Advogados (cna.oab.org.br) antes de qualquer conversa.",
        "Você pode ver de graça, aqui, quanto paga acima da média e quais saídas existem fora da Justiça."
    });

    public static AnaliseGolpe Analisar(string mensagem)
    {
        var alertas = new List<AlertaGolpe>();
        foreach (var regra in Regras)
        {
            var trecho = regra.Expressao.Match(mensagem);
            if (trecho.Success)
                alertas.Add(new(regra.Codigo, trecho.Value.Trim(), regra.Explicacao, regra.Gravidade));
        }

        var advogado = Advogado.Match(mensagem);
        if (advogado.Success && !NumeroOab.IsMatch(mensagem))
            alertas.Add(new("sem_oab", advogado.Value,
                "Fala em advogado ou escritório, mas não informa o número da OAB. Peça o número e confira no Cadastro Nacional dos Advogados.",
                Gravidade.Media));

        var altas = alertas.Count(a => a.Gravidade == Gravidade.Alta);
        var risco = altas >= 2 || (altas == 1 && alertas.Count >= 3)
            ? RiscoGolpe.Alto
            : alertas.Count > 0 ? RiscoGolpe.Medio : RiscoGolpe.Baixo;

        return new(risco, alertas, Recomendacoes);
    }
}
