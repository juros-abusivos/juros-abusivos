using JuroAbusivo.Core.Modelos;
using static JuroAbusivo.Core.Formato;

namespace JuroAbusivo.Core.Saidas;

// Espaço E4 — documento pronto. Formato igual a Documento e PedidoDocumento em frontend/src/api/tipos.ts.

public enum TipoDocumento
{
    CancelamentoSeguro,
    EstornoTarifa,
    ReclamacaoSac,
    ReclamacaoConsumidorGov,
    ContestacaoCartao,
    PlanoSuperendividamento,
}

/// <summary>O que a tela já tem em mãos: o contrato e a análise, a análise do cartão ou o plano.</summary>
public sealed record PedidoDocumento(
    TipoDocumento Tipo,
    ContratoExtraido? Contrato = null,
    ResultadoAnalise? Analise = null,
    AnaliseCartao? Cartao = null,
    PlanoSuperendividamento? Plano = null);

/// <param name="Linhas">Pares [rótulo, valor]; no JSON, uma lista de listas de duas strings.</param>
public sealed record AnexoDocumento(string Titulo, IReadOnlyList<string[]> Linhas);

/// <param name="Paragrafos">Corpo do documento. Campos pessoais ficam entre colchetes ([seu CPF]) e a tela os grifa.</param>
/// <param name="Orientacoes">Como e onde enviar. Não entram no PDF.</param>
public sealed record Documento(
    TipoDocumento Tipo,
    string Titulo,
    string Destinatario,
    string Canal,
    IReadOnlyList<string> Paragrafos,
    AnexoDocumento? Anexo,
    IReadOnlyList<string> Orientacoes);

/// <summary>
/// Monta o texto dos documentos que o próprio consumidor envia: pedido ao SAC e à Ouvidoria, reclamação no
/// Consumidor.gov.br, contestação do cartão e proposta de plano da Lei 14.181. O PDF é gerado pelo navegador.
/// Regras de redação (testadas em DocumentosTests): não é petição; nunca diz "abusivo" nem "ilegal"; cita a norma;
/// pede resposta em 10 dias; lembra de continuar pagando; deixa os campos pessoais entre colchetes.
/// Todo número vem do contrato, da análise ou do plano, já calculados por código.
/// </summary>
public static class Documentos
{
    public const string Nome = "[seu nome completo]";
    public const string Cpf = "[seu CPF]";
    public const string Contato = "[seu telefone e e-mail]";

    private const string PrazoResposta = "Peço resposta por escrito em até 10 dias.";

    private static readonly string[] OrientacoesBanco =
    [
        "Envie pelo SAC do banco (telefone, chat ou e-mail) e anote o número de protocolo.",
        "Sem resposta em 5 dias úteis, ou com resposta insatisfatória, envie o mesmo texto à Ouvidoria, informando o protocolo do SAC.",
        "Se a Ouvidoria não resolver em 10 dias úteis, registre no Consumidor.gov.br ou no Banco Central (bcb.gov.br/acessoinformacao/registrarreclamacao).",
        "Continue pagando as parcelas enquanto a reclamação estiver em andamento.",
    ];

    private static readonly Dictionary<string, string> NomeTarifa = new()
    {
        [TiposTarifa.Cadastro] = "tarifa de cadastro",
        [TiposTarifa.Avaliacao] = "tarifa de avaliação do bem",
        [TiposTarifa.Registro] = "despesa de registro do contrato",
        [TiposTarifa.TituloCapitalizacao] = "título de capitalização",
        [TiposTarifa.Assistencia] = "assistência 24h",
    };

    /// <summary>Sinal da análise → tarifa que ele questiona. Dois sinais da mesma tarifa viram um item só.</summary>
    public static readonly IReadOnlyDictionary<string, string> TarifaPorSinal = new Dictionary<string, string>
    {
        ["avaliacao_sem_laudo"] = TiposTarifa.Avaliacao,
        ["avaliacao_em_zero_km"] = TiposTarifa.Avaliacao,
        ["cadastro_cliente_existente"] = TiposTarifa.Cadastro,
        ["titulo_capitalizacao_embutido"] = TiposTarifa.TituloCapitalizacao,
        ["servico_acessorio_embutido"] = TiposTarifa.Assistencia,
    };

    /// <summary>Sinais de cálculo: os que pedem a revisão da conta ao banco (docs/API-FRONT.md).</summary>
    public static bool EhSinalDeCalculo(string codigo) =>
        codigo.StartsWith("cet_", StringComparison.Ordinal) || codigo == "taxa_efetiva_divergente"
        || codigo.StartsWith("iof_", StringComparison.Ordinal) || codigo.StartsWith("capitalizacao_", StringComparison.Ordinal)
        || codigo == "acima_teto_inss" || codigo.StartsWith("margem_", StringComparison.Ordinal);

    /// <summary>O que falta no pedido para montar o documento. Lista vazia = dá para gerar.</summary>
    public static IReadOnlyList<string> Validar(PedidoDocumento p)
    {
        var erros = new List<string>();
        void Precisa(bool ok, string o) { if (!ok) erros.Add($"Para gerar este documento é preciso {o}."); }
        switch (p.Tipo)
        {
            case TipoDocumento.CancelamentoSeguro:
                Precisa(p.Contrato?.Seguro is { Premio: > 0 }, "um contrato com seguro");
                break;
            case TipoDocumento.EstornoTarifa:
                Precisa(p.Contrato is not null && p.Analise is not null, "um contrato analisado");
                if (p.Contrato is not null && p.Analise is not null && TarifasQuestionadas(p.Contrato, p.Analise).Count == 0)
                    erros.Add("A análise não apontou nenhuma tarifa para pedir o estorno.");
                break;
            case TipoDocumento.ReclamacaoSac:
                Precisa(p.Contrato is not null && p.Analise is not null, "um contrato analisado");
                if (p.Analise is not null && !p.Analise.Sinais.Any(s => EhSinalDeCalculo(s.Codigo)))
                    erros.Add("A análise não apontou divergência de cálculo para pedir a revisão.");
                break;
            case TipoDocumento.ReclamacaoConsumidorGov:
                Precisa(p.Contrato is not null, "um contrato");
                break;
            case TipoDocumento.ContestacaoCartao:
                Precisa(p.Cartao is not null, "uma análise de cartão");
                if (p.Cartao is { Teto.Ultrapassou: false })
                    erros.Add("Os encargos deste cartão não passaram do teto de 100%: não há o que contestar.");
                break;
            case TipoDocumento.PlanoSuperendividamento:
                Precisa(p.Plano is not null, "um plano montado");
                break;
            default:
                erros.Add($"Tipo de documento desconhecido: {p.Tipo}.");
                break;
        }
        return erros;
    }

    public static Documento Gerar(PedidoDocumento p)
    {
        if (Validar(p) is { Count: > 0 } erros) throw new ArgumentException(string.Join(" ", erros), nameof(p));
        return p.Tipo switch
        {
            TipoDocumento.CancelamentoSeguro => CancelamentoSeguro(p.Contrato!, p.Analise),
            TipoDocumento.EstornoTarifa => EstornoTarifa(p.Contrato!, p.Analise!),
            TipoDocumento.ReclamacaoSac => ReclamacaoSac(p.Contrato!, p.Analise!),
            TipoDocumento.ReclamacaoConsumidorGov => ConsumidorGov(p.Contrato!, p.Analise),
            TipoDocumento.ContestacaoCartao => ContestacaoCartao(p.Cartao!),
            TipoDocumento.PlanoSuperendividamento => Plano(p.Plano!),
            _ => throw new ArgumentOutOfRangeException(nameof(p)),
        };
    }

    // ---------------------------------------------------------------- contrato

    private static Documento CancelamentoSeguro(ContratoExtraido c, ResultadoAnalise? a)
    {
        var seg = c.Seguro!;
        // Mesmo critério do sinal seguro_sem_opcao: sem termo apartado, não houve escolha.
        var comoFoi = seg.TermoApartado ? ""
            : " A contratação consta na própria cédula, sem termo de adesão separado e sem a opção de recusar ou de escolher outra seguradora.";

        return new(TipoDocumento.CancelamentoSeguro,
            "Pedido de cancelamento do seguro prestamista e devolução do prêmio",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                $"O contrato inclui um seguro prestamista de {Brl(seg.Premio)}{(seg.Seguradora is null ? "" : $", com a {seg.Seguradora}")}, embutido no valor financiado.{comoFoi}",
                "Pelo entendimento do Superior Tribunal de Justiça no Tema 972, o consumidor não pode ser compelido a contratar seguro com a instituição financeira ou com seguradora por ela indicada. O artigo 39, inciso I, do Código de Defesa do Consumidor também veda condicionar o fornecimento de um produto à compra de outro.",
                $"Por isso, solicito: (1) o cancelamento do seguro; (2) a devolução de {Brl(seg.Premio)}, com a correção e os juros que incidiram sobre esse valor por ele ter sido financiado; e (3) o recálculo das parcelas restantes sem o prêmio.",
                $"{PrazoResposta} Contato: {Contato}.",
            ],
            AnexoCalculo(c, a),
            OrientacoesBanco);
    }

    private static Documento EstornoTarifa(ContratoExtraido c, ResultadoAnalise a)
    {
        var tarifas = TarifasQuestionadas(c, a);
        var itens = tarifas.Select((t, k) =>
        {
            var motivos = string.Join(" ", t.Sinais.Select(s => $"{s.Explicacao} ({s.Base})"));
            return $"{k + 1}. {Maiuscula(NomeTarifa[t.Chave])} de {Brl(t.Valor)}: {motivos}";
        });
        var total = tarifas.Sum(t => t.Valor);

        return new(TipoDocumento.EstornoTarifa,
            "Pedido de estorno de tarifas e encargos",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                "Ao revisar o contrato, identifiquei as seguintes cobranças que peço que sejam reavaliadas:",
                .. itens,
                $"Solicito o estorno de {Brl(total)}, com a correção e os juros que incidiram por esses valores terem sido financiados, e o recálculo das parcelas restantes. Caso a instituição entenda que alguma cobrança é devida, peço que envie o comprovante do serviço prestado (por exemplo, o laudo de avaliação).",
                $"{PrazoResposta} Contato: {Contato}.",
            ],
            AnexoCalculo(c, a),
            OrientacoesBanco);
    }

    private static Documento ReclamacaoSac(ContratoExtraido c, ResultadoAnalise a)
    {
        var sinais = a.Sinais.Where(s => EhSinalDeCalculo(s.Codigo)).ToList();
        return new(TipoDocumento.ReclamacaoSac,
            "Pedido de esclarecimento e revisão do cálculo do contrato",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                "Recalculei o contrato a partir dos valores impressos e encontrei as divergências abaixo:",
                .. sinais.Select((s, k) => $"{k + 1}. {s.Explicacao} ({s.Base})"),
                "Solicito a planilha de cálculo completa do contrato, com a demonstração do Custo Efetivo Total, e a correção dos valores que estiverem em desacordo com o contratado e com as normas citadas, com a devolução do que foi pago a mais.",
                $"{PrazoResposta} Contato: {Contato}.",
            ],
            AnexoCalculo(c, a),
            OrientacoesBanco);
    }

    private static Documento ConsumidorGov(ContratoExtraido c, ResultadoAnalise? a)
    {
        var calculo = a is null ? ""
            : $" Recalculando com os valores do próprio contrato, a taxa efetiva é {Pct(a.Calculo.TaxaEfetivaAm)} ao mês e o CET é {Pct(a.Calculo.CetRealAa)} ao ano{(c.CetAaDeclarado is { } cet ? $", contra {Pct(cet)} declarados" : "")}.";
        // A comparação com a média do BC fica no anexo: a média é referência, não teto (REsp 1.061.530/STJ).
        var sinais = (a?.Sinais ?? []).Where(s => !s.Codigo.StartsWith("taxa_", StringComparison.Ordinal) || s.Codigo == "taxa_efetiva_divergente");

        return new(TipoDocumento.ReclamacaoConsumidorGov,
            "Reclamação para o Consumidor.gov.br",
            c.Instituicao.Nome,
            "consumidor.gov.br (a empresa deve responder em até 10 dias)",
            [
                $"Relato: contrato de {Minuscula(c.Modalidade.Nome())} de {Data(c.DataEmissao)}, {c.NumeroParcelas} parcelas de {Brl(c.ValorParcela)}.{calculo}",
                .. sinais.Select(s => $"• {s.Explicacao}"),
                "Já procurei o SAC (protocolo [número]) e a Ouvidoria (protocolo [número]) sem solução.",
                "Pedido: correção do contrato, cancelamento das cobranças indicadas e devolução dos valores pagos a mais, com o recálculo das parcelas restantes.",
            ],
            AnexoCalculo(c, a),
            [
                "Antes, passe pelo SAC e pela Ouvidoria do banco: o Consumidor.gov.br pede os protocolos.",
                "No site, escolha a empresa, o assunto \"Crédito Consignado / Pessoal / Financiamento\" e cole o relato e o pedido.",
                "Anexe o contrato e a memória de cálculo (este documento em PDF).",
                "Continue pagando as parcelas enquanto a reclamação estiver em andamento.",
            ]);
    }

    // ---------------------------------------------------------------- cartão

    private static Documento ContestacaoCartao(AnaliseCartao a)
    {
        var t = a.Teto;
        return new(TipoDocumento.ContestacaoCartao,
            "Contestação de encargos do cartão acima do teto legal",
            $"SAC e Ouvidoria de {a.Emissor}",
            "SAC do emissor do cartão; depois Ouvidoria",
            [
                $"Eu, {Nome}, CPF {Cpf}, sou titular de cartão de crédito emitido por {a.Emissor}.",
                $"Desde {(t.DesdeMes is null ? "[mês em que o saldo entrou no rotativo]" : MesExtenso(t.DesdeMes))}, um saldo de {Brl(t.ValorOriginal)} está no crédito rotativo. Somando as faturas desde então, foram cobrados {Brl(t.EncargosCobrados)} em juros, IOF e encargos de atraso.",
                $"A Lei 14.690/2023 e a Resolução CMN 5.112/2023 limitam os juros e encargos do rotativo e do parcelamento da fatura a 100% do valor original da dívida. O valor cobrado passa esse limite em {Brl(t.Excedente)}.",
                $"Solicito: (1) o estorno de {Brl(t.Excedente)}; (2) que nenhum novo encargo seja lançado sobre este saldo; e (3) uma proposta de parcelamento do saldo restante sem novos juros.",
                $"{PrazoResposta} Contato: {Contato}.",
            ],
            new("Anexo: encargos acima do teto",
            [
                ["Valor original no rotativo", Brl(t.ValorOriginal)],
                ["Encargos cobrados desde então", Brl(t.EncargosCobrados)],
                ["Limite legal (100% do valor original)", Brl(t.Limite)],
                ["Cobrado acima do limite", Brl(t.Excedente)],
            ]),
            [
                "Envie pelo SAC do emissor do cartão (telefone, chat ou e-mail) e anote o número de protocolo.",
                .. OrientacoesBanco.Skip(1),
            ]);
    }

    // ---------------------------------------------------------------- superendividamento

    private static Documento Plano(PlanoSuperendividamento pl)
    {
        var noPlano = pl.Propostas.Where(x => !x.ForaDoPlano).ToList();
        // Viável, cada credor recebe saldo ÷ prazo, que pode ser menos que o disponível: o valor proposto é a soma das parcelas.
        var mensal = pl.Viavel ? Math.Round(noPlano.Sum(x => x.ParcelaProposta), 2) : pl.DisponivelMensal;
        string[] proposta = noPlano.Count == 0 ? []
            : [$"Proponho destinar {Brl(mensal)} por mês ao pagamento das dívidas, preservando o mínimo existencial, em até {pl.PrazoMeses} meses, divididos entre os credores conforme a tabela anexa."];

        return new(TipoDocumento.PlanoSuperendividamento,
            "Proposta de plano de pagamento (Lei 14.181/2021)",
            "Procon, Defensoria Pública ou CEJUSC da sua cidade",
            "Audiência de conciliação com todos os credores",
            [
                $"Eu, {Nome}, CPF {Cpf}, peço a abertura do procedimento de repactuação de dívidas previsto na Lei 14.181/2021 (Lei do Superendividamento), com audiência de conciliação com todos os credores listados abaixo.",
                $"Minha renda mensal é de {Brl(pl.RendaMensal)} e minhas despesas essenciais (moradia, alimentação, saúde, transporte) somam {Brl(pl.DespesasEssenciais)}. Hoje as parcelas das dívidas somam {Brl(pl.ParcelasAtuaisTotal)}, {Pct(pl.ComprometimentoAtualPct, 0)} da renda, o que não permite pagar as contas básicas.",
                .. proposta,
                .. pl.Observacoes,
                $"Contato: {Contato}.",
            ],
            new("Anexo: proposta por credor", pl.Propostas.Select(d => new[]
            {
                $"{d.Credor}, {Minuscula(d.Modalidade.Nome())}, saldo {Brl(d.Saldo)}",
                d.ForaDoPlano
                    ? $"Fora do plano (garantia real): mantém {Brl(d.ParcelaAtual)}/mês"
                    : $"{Brl(d.ParcelaProposta)}/mês em {d.PrazoMeses} meses (hoje {Brl(d.ParcelaAtual)})",
            }).ToList()),
            [
                "Leve este documento, RG, CPF, comprovante de renda, comprovantes das despesas essenciais e os contratos ou extratos de cada dívida.",
                "Para ter a lista completa das suas dívidas, baixe o Registrato no site do Banco Central (é grátis, pelo gov.br).",
                "O credor que faltar à audiência sem justificativa pode ficar sujeito ao plano.",
                "Continue pagando o que conseguir enquanto o procedimento estiver em andamento.",
            ]);
    }

    // ---------------------------------------------------------------- comuns

    private static string Identificacao(ContratoExtraido c) =>
        $"Eu, {Nome}, CPF {Cpf}, sou titular do contrato de {Minuscula(c.Modalidade.Nome())} firmado com {c.Instituicao.Nome} em {Data(c.DataEmissao)}, no valor total de {Brl(c.ValorTotalFinanciado)}, em {c.NumeroParcelas} parcelas de {Brl(c.ValorParcela)}.";

    private static AnexoDocumento? AnexoCalculo(ContratoExtraido c, ResultadoAnalise? a)
    {
        if (a is null) return null;
        var linhas = new List<string[]>
        {
            new[] { "Instituição", c.Instituicao.Nome },
            new[] { "Modalidade", c.Modalidade.Nome() },
            new[] { "Data de emissão", Data(c.DataEmissao) },
            new[] { "Valor liberado", Brl(c.ValorLiberado) },
            new[] { "Valor total financiado", Brl(c.ValorTotalFinanciado) },
            new[] { "Parcelas", $"{c.NumeroParcelas} × {Brl(c.ValorParcela)}" },
            new[] { "Taxa de juros declarada", c.TaxaJurosAmDeclarada is { } tj ? $"{Pct(tj)} ao mês" : "não informada" },
            new[] { "Taxa efetiva recalculada", $"{Pct(a.Calculo.TaxaEfetivaAm)} ao mês" },
            new[] { "CET declarado", c.CetAaDeclarado is { } cet ? $"{Pct(cet)} ao ano" : "não informado" },
            new[] { "CET recalculado (Res. CMN 3.517/2007)", $"{Pct(a.Calculo.CetRealAa)} ao ano" },
        };
        if (a.Mercado is { } m)
        {
            linhas.Add([$"Taxa média do Banco Central ({MesExtenso(m.Mes)})", $"{Pct(m.MediaAm)} ao mês"]);
            linhas.Add(["Pago acima da média até o fim do contrato", Brl(m.PagoAcimaDaMediaTotalPrevisto)]);
        }
        return new("Anexo: memória de cálculo", linhas);
    }

    private sealed record TarifaQuestionada(string Chave, double Valor, IReadOnlyList<Sinal> Sinais);

    private static List<TarifaQuestionada> TarifasQuestionadas(ContratoExtraido c, ResultadoAnalise a) =>
        a.Sinais.Where(s => TarifaPorSinal.ContainsKey(s.Codigo))
            .GroupBy(s => TarifaPorSinal[s.Codigo])
            .Select(g => new TarifaQuestionada(g.Key, c.Tarifas.GetValueOrDefault(g.Key), g.ToList()))
            .Where(t => t.Valor > 0)
            .ToList();

    private static string Maiuscula(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>"Consignado INSS" → "consignado INSS": só a primeira letra, para não estragar siglas.</summary>
    private static string Minuscula(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
