using System.Text.RegularExpressions;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Analise;

public enum RiscoGolpe { Baixo, Medio, Alto }

/// <param name="OQueFazer">Ação concreta para este sinal específico.</param>
public sealed record AlertaGolpe(string Codigo, string Trecho, string Explicacao, Gravidade Gravidade, string OQueFazer);

/// <summary>O golpe mais provável, quando os sinais formam um padrão conhecido.</summary>
public sealed record TipoGolpe(string Codigo, string Nome, string ComoFunciona);

/// <param name="Recomendacoes">O que fazer, do mais urgente para o mais geral.</param>
/// <param name="SeJaPagou">Passos para quem já pagou ou passou dados (vazio quando não há sinal de alerta).</param>
public sealed record AnaliseGolpe(
    RiscoGolpe Risco,
    TipoGolpe? Tipo,
    IReadOnlyList<AlertaGolpe> Alertas,
    IReadOnlyList<string> Recomendacoes,
    IReadOnlyList<string> SeJaPagou);

/// <summary>
/// E5: detector de golpe sobre a mensagem colada. Só regras determinísticas, sem LLM: a mensagem não sai do servidor
/// e nenhum texto pode "convencer" a análise. Cada regra devolve o trecho exato que a disparou, a explicação e o que fazer.
/// Expressões com NonBacktracking (sem ReDoS). Regras que costumam aparecer em avisos legítimos ("nunca informe sua senha")
/// são ignoradas quando vêm logo depois de uma negação.
/// </summary>
public static class AnalisadorGolpe
{
    private const RegexOptions OpcoesRegex = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    private sealed record Regra(string Codigo, string Padrao, Gravidade Gravidade, string Explicacao, string OQueFazer, bool IgnorarSeNegado = false)
    {
        public Regex Expressao { get; } = new(Padrao, OpcoesRegex);
    }

    // A ordem é a ordem dos alertas na resposta. Regras novas entram no fim.
    private static readonly Regra[] Regras =
    [
        new("pagamento_antecipado",
            @"(taxa|pagamento|dep[oó]sito|pix|boleto|valor)[^.!?\n]{0,50}(antecipad|adiantad|libera[çc][aã]o|antes d|para liberar|de abertura|para (receber|desbloquear|aprovar|garantir|iniciar|dar entrada))" +
            @"|(pagu?e|pagar|deposit[ae]|transfir[ao]|recolh[ae])[^.!?\n]{0,30}(custas|honor[aá]rios|cau[çc][aã]o|taxa|seguro (de|para) libera)" +
            @"|taxa (de )?(an[aá]lise|libera[çc][aã]o|desbloqueio|cart[oó]rio|ades[aã]o|cadastro do acordo)",
            Gravidade.Alta,
            "Pedido de pagamento antes do serviço. Banco e advogado sério não cobram para \"liberar\" acordo, revisão ou empréstimo.",
            "Não pague nada para \"liberar\" acordo, revisão ou empréstimo. Crédito de verdade desconta as tarifas do próprio valor, nunca pede depósito antes.",
            IgnorarSeNegado: true),
        new("pare_de_pagar",
            @"(pare|parar|suspend[a-z0-9_]*|deix[a-z0-9_]* de|n[aã]o (precisa )?pag)[^.!?\n]{0,15}pag" +
            @"|deix[ae] (as parcelas |o boleto |a d[ií]vida )?(atrasar|vencer)|n[aã]o pague mais|cancel[a-z]* o d[eé]bito autom",
            Gravidade.Alta,
            "Orientação para parar de pagar. No financiamento de veículo, isso leva à busca e apreensão do carro; nas outras dívidas, a juros de atraso e nome negativado.",
            "Continue pagando as parcelas. Se a parcela não cabe, peça renegociação no próprio banco ou monte aqui o plano de superendividamento."),
        new("promessa_resultado",
            @"(garant[a-z0-9_]*|100 ?%|certeza|reduz[a-z0-9_]*[^.!?\n]{0,25}[0-9]{2} ?%|quita[a-z0-9_]* (com|por)|limp[a-z0-9_]* (o )?(seu )?nome" +
            @"|pela metade|metade do valor|sem risco|causa ganha|ganho certo|desconto de at[eé] [0-9]{2}|at[eé] [0-9]{2} ?% (de desconto|menos)" +
            @"|aprovad[oa] (na hora|sem consulta|mesmo negativad)|sem consulta (ao |a )?(spc|serasa))",
            Gravidade.Alta,
            "Promessa de resultado. Ninguém pode garantir o resultado de uma revisão ou de um acordo antes de ler o contrato; a OAB proíbe esse tipo de promessa.",
            "Desconfie de qualquer número prometido antes de alguém ler o seu contrato. Veja aqui, de graça, quanto você paga acima da média."),
        new("contato_por_processo",
            @"(processo|busca e apreens[aã]o|a[çc][aã]o judicial|consta (em|um) |mandado|intima[çc][aã]o|cita[çc][aã]o judicial)",
            Gravidade.Media,
            "Contato a partir de um processo. Golpistas copiam dados de processos públicos para parecer oficiais.",
            "Confira o processo você mesmo no site do Tribunal de Justiça do seu estado, pelo número do processo, nunca pelo link enviado."),
        new("urgencia",
            @"(hoje|[uú]ltim[ao]s? (dia|vaga|chance|hora)|urgente|imediat[a-z0-9_]*|s[oó] at[eé] amanh[aã]|prazo final|em at[eé] [0-9]{1,2} ?(h|horas|minutos)\b|n[aã]o perca)",
            Gravidade.Media,
            "Pressa artificial para você decidir sem pesquisar.",
            "Não decida no impulso: proposta séria não some porque você levou um dia para conferir."),
        new("canal_informal",
            @"(whats\s?app|zap\b|wa\.me|telegram|direct|inbox)",
            Gravidade.Baixa,
            "Contato só por aplicativo de mensagem, sem canal oficial verificável.",
            "Procure a empresa pelos canais oficiais (site, aplicativo ou telefone impresso no contrato ou no cartão), nunca pelo número que mandou a mensagem."),
        new("dados_sensiveis",
            @"(inform|envi|mand|pass|digit|confirm|forne[çc]|compartilh|diga|fale|pe[çd])[a-z]*[^.!?\n]{0,30}(senha|c[oó]digo (de )?(seguran[çc]a|verifica[çc][aã]o|acesso|que (chegou|recebeu))|token|cvv|c[oó]digo do cart[aã]o|selfie|foto (do|da|de) (seu |sua )?(documento|rg|cnh|cart[aã]o|rosto))",
            Gravidade.Alta,
            "Pedido de senha, código recebido por SMS, CVV ou foto de documento. Com isso, o golpista entra na sua conta ou faz empréstimo no seu nome.",
            "Nunca passe senha, código recebido por SMS, CVV ou foto de documento. Nenhum banco pede isso por mensagem ou ligação.",
            IgnorarSeNegado: true),
        new("acesso_remoto",
            @"(anydesk|teamviewer|rustdesk|acesso remoto|compartilh[a-z]* (a )?(sua )?tela|instal[a-z]* (o |um |este |esse |nosso )?(aplicativo|app|programa)( de (seguran[çc]a|prote[çc][aã]o|suporte))?)",
            Gravidade.Alta,
            "Pedido para instalar aplicativo ou dar acesso à tela. Com acesso remoto, o golpista mexe no seu celular e no aplicativo do banco.",
            "Não instale nada a pedido de quem te contatou. Se já instalou, desligue a internet do aparelho e ligue para o banco pelo número do cartão.",
            IgnorarSeNegado: true),
        new("pagamento_para_terceiro",
            @"(chave( pix)?\s*[:\-]?\s*([0-9]{3}\.?[0-9]{3}\.?[0-9]{3}-?[0-9]{2}|\(?[0-9]{2}\)?\s?9?[0-9]{4}-?[0-9]{4}|[a-z0-9._%+-]+@[a-z0-9.-]+)" +
            @"|pix[^.!?\n]{0,40}(cpf|celular|e-?mail)|(conta|pix|dep[oó]sito)[^.!?\n]{0,30}em nome d[eoa] |conta (de|da|do) (pessoa f[ií]sica|terceiro|nosso (advogado|correspondente|parceiro)))",
            Gravidade.Alta,
            "Pagamento para CPF, celular ou conta de pessoa física, em nome diferente do da empresa. Empresa de verdade recebe em conta da própria empresa.",
            "Não pague para CPF ou conta de pessoa física. Confira se o nome que aparece no Pix é o da empresa antes de confirmar qualquer pagamento."),
        new("link_suspeito",
            @"(bit\.ly|tinyurl|cutt\.ly|encurta|is\.gd|t\.co/|rb\.gy|https?://[0-9]{1,3}\.[0-9]{1,3}|\.(xyz|top|click|online|site|shop|info|live)\b|clique (no|neste|nesse|aqui|abaixo)( link)?)",
            Gravidade.Media,
            "Link encurtado, de domínio estranho ou pedido para clicar. É o caminho mais comum para páginas falsas de banco.",
            "Não clique. Digite você mesmo o endereço oficial do banco ou do órgão no navegador."),
        new("uso_de_nome_oficial",
            @"(banco central|bacen|\bbcb\b|governo federal|minist[eé]rio d[aoe]|desenrola|valores a receber|receita federal|tesouro nacional|\bgov\.br\b)",
            Gravidade.Media,
            "Usa o nome de órgão público ou programa oficial para parecer confiável.",
            "Banco Central e governo não mandam mensagem cobrando nem pedindo dados. Valores a Receber é de graça e só no site do Banco Central (bcb.gov.br), entrando com a conta gov.br: digite o endereço, não clique em link recebido."),
        new("pedido_de_sigilo",
            @"(n[aã]o (conte|fale|avise|comente|procure|ligue|comunique)[^.!?\n]{0,25}(banco|gerente|ningu[eé]m|fam[ií]lia|ag[eê]ncia|parente)|em sigilo|segredo" +
            @"|sem (precisar |ter que )?(passar|ir|avisar|falar|envolver)[^.!?\n]{0,12}banco|de gaveta)",
            Gravidade.Alta,
            "Pedido de segredo ou para deixar o banco de fora. Quem quer que o banco e a família não saibam quer evitar que alguém te alerte.",
            "Conte para alguém de confiança e ligue você mesmo para o banco antes de fazer qualquer coisa."),
        new("repasse_de_bem",
            @"(repass[a-z]* (o |do |seu )?(financiamento|carro|ve[ií]culo|contrato|moto)|venda (de|com) [aá]gio|\b[aá]gio\b|entreg[a-z]* (o |seu |a |sua )?(carro|ve[ií]culo|moto|chave)|assum[a-z]* (a |as |sua |suas )?(d[ií]vida|parcelas))",
            Gravidade.Alta,
            "Proposta de repassar o veículo financiado ou \"vender o ágio\". Sem o banco aprovar a transferência, a dívida continua no seu nome e o carro some.",
            "Só transfira um bem financiado com a aprovação do banco, por escrito. Repasse \"de gaveta\" deixa a dívida, as multas e o risco com você."),
        new("alarme_falso",
            @"(compra (suspeita|n[aã]o reconhecida)|cart[aã]o (foi )?clonado|conta (ser[aá] |foi )?(bloqueada|suspensa|encerrada|invadida)|central de seguran[çc]a|setor de (fraude|seguran[çc]a)|conta segura|transa[çc][aã]o suspeita)",
            Gravidade.Media,
            "Susto para você agir rápido: compra suspeita, cartão clonado ou conta bloqueada. É a abertura do golpe da falsa central.",
            "Desligue e ligue você mesmo para o número do verso do cartão. A central de verdade nunca pede senha nem transferência para \"conta segura\"."),
    ];

    private static readonly Regex Advogado = new(@"advogad[a-z0-9_]*|escrit[oó]rio|dra?\.", OpcoesRegex);
    private static readonly Regex NumeroOab = new(@"OAB\s*/?\s*[A-Z]{2}\s*[0-9]", OpcoesRegex);

    /// <summary>Negação logo antes do trecho ("nunca informe", "não instale"): aviso legítimo, não pedido.</summary>
    private static readonly Regex NegacaoNoFim = new(@"\b(nunca|jamais|n[aã]o|nem)\s+([a-zÀ-ÿ]+\s+){0,2}$", OpcoesRegex);

    // Temas (não são alertas): ajudam a dizer qual golpe é.
    private static readonly Regex TemaRevisional = new(@"revis[aã]o|revisional|juros abusiv|redu[çz][a-z]* (d[ao]s? )?(parcela|juros|d[ií]vida)|a[çc][aã]o (judicial|revisional)", OpcoesRegex);
    private static readonly Regex TemaEmprestimo = new(@"empr[eé]stimo|cr[eé]dito (pr[eé]-?)?aprovado|libera[çc][aã]o (do|de) (cr[eé]dito|empr[eé]stimo|valor)|consignado", OpcoesRegex);
    private static readonly Regex TemaLimpaNome = new(@"limp[a-z]* (o )?(seu )?nome|tir[a-z]* (o )?(seu )?nome|\bscore\b|serasa|\bspc\b|negativa", OpcoesRegex);

    private static readonly string[] Gerais =
    [
        "Continue pagando as parcelas do contrato enquanto confere.",
        "Fale com a empresa só pelos canais oficiais: site, aplicativo ou telefone impresso no contrato ou no cartão.",
        "Você pode ver de graça, aqui, quanto paga acima da média e quais saídas existem fora da Justiça.",
    ];

    private static readonly string[] PassosSeJaPagou =
    [
        "Pagou por Pix? Peça hoje ao seu banco, pelo aplicativo ou SAC, a devolução pelo MED (Mecanismo Especial de Devolução). O pedido pode ser feito em até 80 dias, mas quanto antes, maior a chance de o dinheiro ainda estar na conta.",
        "Registre boletim de ocorrência. Dá para fazer pela internet, na delegacia virtual do seu estado.",
        "Guarde prints da conversa, os comprovantes e o número ou perfil de quem te contatou.",
        "Passou senha, código ou instalou aplicativo? Ligue para o banco pelo número oficial, bloqueie os cartões e troque as senhas.",
        "Envolve advogado ou escritório? Denuncie à OAB da sua seccional com os prints.",
        "Reclame também no Banco Central (bcb.gov.br ou telefone 145) se a mensagem usou o nome de um banco.",
    ];

    /// <param name="fimDesenrola">Fim da adesão ao Desenrola (appsettings). Mensagem que cita o programa depois disso é ainda mais suspeita.</param>
    public static AnaliseGolpe Analisar(string mensagem, DateOnly? fimDesenrola = null, DateOnly? hoje = null)
    {
        var texto = SemInvisiveis(mensagem);
        var alertas = new List<AlertaGolpe>();
        foreach (var regra in Regras)
        {
            var achou = PrimeiroValido(regra, texto);
            if (achou is null) continue;
            var oQueFazer = regra.OQueFazer;
            if (regra.Codigo == "uso_de_nome_oficial" && fimDesenrola is { } fim && achou.Value.Contains("desenrola", StringComparison.OrdinalIgnoreCase))
                oQueFazer += (hoje ?? DateOnly.FromDateTime(DateTime.Today)) > fim
                    ? $" A adesão ao Desenrola terminou em {Formato.Data(fim)}: oferta em nome do programa agora é golpe."
                    : " A adesão ao Desenrola é gratuita e feita só nos canais oficiais do programa e dos bancos.";
            alertas.Add(new(regra.Codigo, achou.Value.Trim(), regra.Explicacao, regra.Gravidade, oQueFazer));
        }

        var advogado = Advogado.Match(texto);
        if (advogado.Success && !NumeroOab.IsMatch(texto))
            alertas.Add(new("sem_oab", advogado.Value,
                "Fala em advogado ou escritório, mas não informa o número da OAB. Peça o número e confira no Cadastro Nacional dos Advogados.",
                Gravidade.Media,
                "Peça o nome completo e o número da OAB e confira em cna.oab.org.br. Advogado de verdade não cobra adiantado para \"liberar\" nada."));

        // Pontos: grave 3, médio 2, leve 1. Alto = dois sinais graves, ou um grave com reforço (grave + médio já basta).
        var altas = alertas.Count(a => a.Gravidade == Gravidade.Alta);
        var pontos = alertas.Sum(a => a.Gravidade switch { Gravidade.Alta => 3, Gravidade.Media => 2, _ => 1 });
        var risco = altas >= 2 || (altas == 1 && pontos >= 5)
            ? RiscoGolpe.Alto
            : alertas.Count > 0 ? RiscoGolpe.Medio : RiscoGolpe.Baixo;

        var tipo = risco == RiscoGolpe.Baixo ? null : Tipo(alertas.Select(a => a.Codigo).ToHashSet(), texto);

        // O que fazer: primeiro as ações dos sinais graves, depois as dos demais, depois as gerais. Sem repetir.
        var recomendacoes = alertas
            .OrderBy(a => a.Gravidade switch { Gravidade.Alta => 0, Gravidade.Media => 1, _ => 2 })
            .Select(a => a.OQueFazer)
            .Concat(risco == RiscoGolpe.Baixo
                ? ["Mesmo sem sinais conhecidos, confirme a proposta pelo canal oficial da empresa antes de pagar ou enviar dados.", .. Gerais]
                : Gerais)
            .Distinct()
            .ToList();

        return new(risco, tipo, alertas, recomendacoes, risco == RiscoGolpe.Baixo ? [] : PassosSeJaPagou);
    }

    private static Match? PrimeiroValido(Regra regra, string texto)
    {
        for (var m = regra.Expressao.Match(texto); m.Success; m = m.NextMatch())
        {
            if (!regra.IgnorarSeNegado) return m;
            var antes = texto[Math.Max(0, m.Index - 30)..m.Index];
            if (!NegacaoNoFim.IsMatch(antes)) return m;
        }
        return null;
    }

    /// <summary>Os sinais formam um golpe conhecido? Do padrão mais específico para o mais geral.</summary>
    private static TipoGolpe? Tipo(HashSet<string> c, string texto)
    {
        bool Tem(params string[] codigos) => codigos.Any(c.Contains);
        var cobra = Tem("pagamento_antecipado", "pagamento_para_terceiro");

        if (Tem("repasse_de_bem"))
            return new("golpe_do_agio", "Golpe do ágio (repasse de financiamento)",
                "Alguém \"compra\" o seu carro financiado pagando um valor por fora e promete assumir as parcelas. Para de pagar, some com o carro, e a dívida e as multas continuam no seu nome.");
        if (Tem("alarme_falso", "acesso_remoto") || (Tem("dados_sensiveis") && !TemaRevisional.IsMatch(texto)))
            return new("falsa_central", "Falsa central do banco",
                "Alguém se passa pelo banco, fala de compra suspeita ou conta bloqueada e pede senha, código, instalação de aplicativo ou transferência para uma \"conta segura\".");
        if (Tem("uso_de_nome_oficial") && (cobra || Tem("dados_sensiveis", "link_suspeito")))
            return new("falso_orgao_oficial", "Golpe em nome de órgão ou programa oficial",
                "Usa o nome do Banco Central, do governo, do Desenrola ou do Valores a Receber para cobrar uma taxa ou pegar seus dados. Os programas oficiais são gratuitos e não mandam mensagem cobrando.");
        if (TemaLimpaNome.IsMatch(texto) && (cobra || Tem("promessa_resultado")))
            return new("limpa_nome", "Falso \"limpa nome\"",
                "Promete tirar o seu nome do Serasa ou do SPC, ou aumentar o seu score, mediante pagamento. Só pagar ou negociar a dívida com o credor tira o nome do cadastro.");
        if (TemaEmprestimo.IsMatch(texto) && cobra)
            return new("falso_emprestimo", "Falso empréstimo com taxa antecipada",
                "Anuncia crédito aprovado, até para negativado, e pede um depósito para \"liberar\" o dinheiro. O empréstimo nunca chega.");
        if ((TemaRevisional.IsMatch(texto) || Tem("contato_por_processo", "sem_oab")) && (cobra || Tem("promessa_resultado", "pare_de_pagar")))
            return new("falsa_revisional", "Falsa revisão de juros",
                "Promete baixar a parcela ou quitar a dívida com uma \"ação revisional\", cobra adiantado e manda parar de pagar. A dívida cresce, o nome vai para o cadastro e, no financiamento de veículo, vem a busca e apreensão.");
        return null;
    }

    /// <summary>Tira caracteres de largura zero e de controle bidi usados para escapar dos padrões.</summary>
    private static string SemInvisiveis(string s) =>
        string.Concat(s.Where(ch => char.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.Format));
}
