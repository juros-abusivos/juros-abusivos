using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Saidas;

public enum TipoDocumento
{
    CancelamentoSeguro,
    EstornoTarifa,
    ReclamacaoSac,
    ReclamacaoConsumidorGov,
    ContestacaoCartao,
    PlanoSuperendividamento,
}

public sealed record PedidoDocumento(
    TipoDocumento Tipo,
    ContratoExtraido? Contrato = null,
    ResultadoAnalise? Analise = null,
    AnaliseCartao? Cartao = null,
    PlanoSuperendividamento? Plano = null);

/// <param name="Linhas">Pares [rótulo, valor]; no JSON, um array de dois elementos (como em tipos.ts).</param>
public sealed record AnexoDocumento(string Titulo, IReadOnlyList<string[]> Linhas);

/// <summary>Formato de Documento em frontend/src/api/tipos.ts. O PDF é gerado pelo navegador (window.print).</summary>
public sealed record Documento(
    TipoDocumento Tipo,
    string Titulo,
    string Destinatario,
    string Canal,
    IReadOnlyList<string> Paragrafos,
    AnexoDocumento? Anexo,
    IReadOnlyList<string> Orientacoes);

/// <summary>
/// E4 — documento pronto para o consumidor enviar ao SAC, à Ouvidoria, ao Consumidor.gov.br ou ao Procon.
/// Regras de redação: o documento é do próprio consumidor, não é petição; nunca diz "abusivo" nem "ilegal";
/// cita a norma; pede resposta em 10 dias; lembra de continuar pagando; deixa entre colchetes os campos
/// pessoais. A tela transforma cada marcador distinto ("[seu CPF]") num campo de formulário e substitui
/// todas as ocorrências; por isso dois dados diferentes nunca podem usar o mesmo marcador. Os números vêm do contrato e da análise; nada é calculado aqui
/// além de somas de valores já impressos.
/// </summary>
public static class Documentos
{
    private const string NomeCliente = "[seu nome completo]";
    private const string Cpf = "[seu CPF]";
    private const string Contato = "[seu telefone e e-mail]";

    private static readonly string[] OrientacoesBanco =
    [
        "Envie pelo SAC do banco (telefone, chat ou e-mail) e anote o número de protocolo.",
        "Sem resposta em 5 dias úteis, ou com resposta insatisfatória, envie o mesmo texto à Ouvidoria, informando o protocolo do SAC.",
        "Se a Ouvidoria não resolver em 10 dias úteis, registre no Consumidor.gov.br ou no Banco Central (bcb.gov.br/acessoinformacao/registrarreclamacao).",
        "Continue pagando as parcelas enquanto a reclamação estiver em andamento.",
    ];

    private static readonly Dictionary<string, string> NomesTarifa = new()
    {
        [TiposTarifa.Cadastro] = "tarifa de cadastro",
        [TiposTarifa.Avaliacao] = "tarifa de avaliação do bem",
        [TiposTarifa.Registro] = "despesa de registro do contrato",
        [TiposTarifa.TituloCapitalizacao] = "título de capitalização",
        [TiposTarifa.Assistencia] = "assistência 24h",
    };

    /// <summary>Sinal de tarifa → chave da tarifa no contrato.</summary>
    public static readonly IReadOnlyDictionary<string, string> TarifaPorSinal = new Dictionary<string, string>
    {
        ["avaliacao_sem_laudo"] = TiposTarifa.Avaliacao,
        ["avaliacao_em_zero_km"] = TiposTarifa.Avaliacao,
        ["cadastro_cliente_existente"] = TiposTarifa.Cadastro,
        ["titulo_capitalizacao_embutido"] = TiposTarifa.TituloCapitalizacao,
        ["servico_acessorio_embutido"] = TiposTarifa.Assistencia,
    };

    public static readonly IReadOnlyList<string> SinaisDeCalculo =
    [
        "cet_declarado_menor_que_real", "taxa_efetiva_divergente", "iof_acima_do_legal",
        "capitalizacao_nao_pactuada", "acima_teto_inss", "margem_consignavel_excedida",
    ];

    /// <summary>O que falta no pedido para gerar o documento. Lista vazia = pode gerar.</summary>
    public static IReadOnlyList<string> Validar(PedidoDocumento p)
    {
        string? falta = p.Tipo switch
        {
            TipoDocumento.CancelamentoSeguro when p.Contrato?.Seguro is not { Premio: > 0 } => "um contrato com seguro",
            TipoDocumento.EstornoTarifa or TipoDocumento.ReclamacaoSac when p.Contrato is null || p.Analise is null => "um contrato analisado",
            TipoDocumento.ReclamacaoConsumidorGov when p.Contrato is null => "um contrato",
            TipoDocumento.ContestacaoCartao when p.Cartao is null => "uma análise de cartão",
            TipoDocumento.PlanoSuperendividamento when p.Plano is null => "um plano montado",
            _ => null,
        };
        if (falta is not null) return [$"Para gerar este documento é preciso {falta}."];

        if (p.Tipo == TipoDocumento.EstornoTarifa && SinaisTarifa(p).Count == 0)
            return ["A análise não aponta nenhuma tarifa para pedir estorno."];
        if (p.Tipo == TipoDocumento.ReclamacaoSac && Filtrar(p, SinaisDeCalculo).Count == 0)
            return ["A análise não aponta nenhuma divergência de cálculo para reclamar."];
        if (p.Tipo == TipoDocumento.ContestacaoCartao && p.Cartao is { Teto.Ultrapassou: false })
            return ["Os encargos do cartão não passam do teto de 100% do valor original."];
        return [];
    }

    public static Documento Gerar(PedidoDocumento p)
    {
        if (Validar(p) is { Count: > 0 } erros) throw new ArgumentException(string.Join(" ", erros), nameof(p));
        return p.Tipo switch
        {
            TipoDocumento.CancelamentoSeguro => CancelamentoSeguro(p),
            TipoDocumento.EstornoTarifa => EstornoTarifa(p),
            TipoDocumento.ReclamacaoSac => ReclamacaoSac(p),
            TipoDocumento.ReclamacaoConsumidorGov => ConsumidorGov(p),
            TipoDocumento.ContestacaoCartao => ContestacaoCartao(p),
            TipoDocumento.PlanoSuperendividamento => Plano(p),
            _ => throw new ArgumentOutOfRangeException(nameof(p), p.Tipo, "Tipo de documento desconhecido."),
        };
    }

    // ---------------------------------------------------------------- tipos

    private static Documento CancelamentoSeguro(PedidoDocumento p)
    {
        var c = p.Contrato!;
        var s = c.Seguro!;
        var seguradora = string.IsNullOrWhiteSpace(s.Seguradora) ? "" : $", com a {s.Seguradora}";
        // Mesmo critério do sinal seguro_sem_opcao: só afirma que não houve escolha quando não há termo apartado.
        var comoFoi = s.TermoApartado ? ""
            : " A contratação consta na própria cédula, sem termo de adesão separado e sem a opção de recusar ou de escolher outra seguradora.";
        return new Documento(
            p.Tipo,
            "Pedido de cancelamento do seguro prestamista e devolução do prêmio",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                $"O contrato inclui um seguro prestamista de {Formato.Brl(s.Premio)}{seguradora}, embutido no valor financiado.{comoFoi}",
                "Pelo entendimento do Superior Tribunal de Justiça no Tema 972, o consumidor não pode ser compelido a contratar seguro com a instituição financeira ou com seguradora por ela indicada. O artigo 39, inciso I, do Código de Defesa do Consumidor também veda condicionar o fornecimento de um produto à compra de outro.",
                $"Por isso, solicito: (1) o cancelamento do seguro; (2) a devolução de {Formato.Brl(s.Premio)}, com a correção e os juros que incidiram sobre esse valor por ele ter sido financiado; e (3) o recálculo das parcelas restantes sem o prêmio.",
                PedidoResposta(),
            ],
            AnexoCalculo(p),
            OrientacoesBanco);
    }

    private static Documento EstornoTarifa(PedidoDocumento p)
    {
        var c = p.Contrato!;
        var sinais = SinaisTarifa(p);
        // Um item por tarifa: dois sinais sobre a mesma tarifa (sem laudo e em carro 0 km) viram um item só.
        var itens = sinais.GroupBy(s => TarifaPorSinal[s.Codigo]).Select((g, k) =>
        {
            var motivos = string.Join(" ", g.Select(s => $"{s.Explicacao} ({s.Base})"));
            var texto = $"{NomesTarifa[g.Key]} de {Formato.Brl(c.Tarifas.GetValueOrDefault(g.Key))}: {motivos}";
            return $"{k + 1}. {char.ToUpperInvariant(texto[0])}{texto[1..]}";
        });
        // Dois sinais podem apontar a mesma tarifa: soma cada tarifa uma vez só.
        var total = sinais.Select(s => TarifaPorSinal[s.Codigo]).Distinct().Sum(t => c.Tarifas.GetValueOrDefault(t));
        return new Documento(
            p.Tipo,
            "Pedido de estorno de tarifas e encargos",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                "Ao revisar o contrato, identifiquei as seguintes cobranças que peço que sejam reavaliadas:",
                .. itens,
                $"Solicito o estorno de {Formato.Brl(total)}, com a correção e os juros que incidiram por esses valores terem sido financiados, e o recálculo das parcelas restantes. Caso a instituição entenda que alguma cobrança é devida, peço que envie o comprovante do serviço prestado (por exemplo, o laudo de avaliação).",
                PedidoResposta(),
            ],
            AnexoCalculo(p),
            OrientacoesBanco);
    }

    private static Documento ReclamacaoSac(PedidoDocumento p)
    {
        var c = p.Contrato!;
        var sinais = Filtrar(p, SinaisDeCalculo);
        return new Documento(
            p.Tipo,
            "Pedido de esclarecimento e revisão do cálculo do contrato",
            $"SAC e Ouvidoria de {c.Instituicao.Nome}",
            "SAC do banco; depois Ouvidoria",
            [
                Identificacao(c),
                "Recalculei o contrato a partir dos valores impressos e encontrei as divergências abaixo:",
                .. sinais.Select((s, k) => $"{k + 1}. {s.Explicacao} ({s.Base})"),
                "Solicito a planilha de cálculo completa do contrato, com a demonstração do Custo Efetivo Total, e a correção dos valores que estiverem em desacordo com o contratado e com as normas citadas, com a devolução do que foi pago a mais.",
                PedidoResposta(),
            ],
            AnexoCalculo(p),
            OrientacoesBanco);
    }

    private static Documento ConsumidorGov(PedidoDocumento p)
    {
        var c = p.Contrato!;
        var a = p.Analise;
        var taxa = a is null ? "—" : Formato.Pct(a.Calculo.TaxaEfetivaAm);
        var cet = a is null ? "—" : Formato.Pct(a.Calculo.CetRealAa);
        var declarado = c.CetAaDeclarado is { } d ? $", contra {Formato.Pct(d)} declarados" : "";
        // Sinais de taxa de mercado (ex.: acima da média) não entram: a média é referência, não teto.
        var sinais = (a?.Sinais ?? []).Where(s => !s.Codigo.StartsWith("taxa_", StringComparison.Ordinal) || s.Codigo == "taxa_efetiva_divergente");
        return new Documento(
            p.Tipo,
            "Reclamação para o Consumidor.gov.br",
            c.Instituicao.Nome,
            "consumidor.gov.br (empresa deve responder em até 10 dias)",
            [
                $"Relato: contrato de {Minuscula(c.Modalidade.Nome())} de {Formato.Data(c.DataEmissao)}, {c.NumeroParcelas} parcelas de {Formato.Brl(c.ValorParcela)}. Recalculando com os valores do próprio contrato, a taxa efetiva é {taxa} ao mês e o CET é {cet} ao ano{declarado}.",
                .. sinais.Select(s => $"• {s.Explicacao}"),
                "Já procurei o SAC (protocolo [protocolo do SAC]) e a Ouvidoria (protocolo [protocolo da Ouvidoria]) sem solução.",
                "Pedido: correção do contrato, cancelamento das cobranças indicadas e devolução dos valores pagos a mais, com o recálculo das parcelas restantes.",
            ],
            AnexoCalculo(p),
            [
                "Antes, passe pelo SAC e pela Ouvidoria do banco: o Consumidor.gov.br pede os protocolos.",
                "No site, escolha a empresa, o assunto \"Crédito Consignado / Pessoal / Financiamento\" e cole o relato e o pedido.",
                "Anexe o contrato e a memória de cálculo (este documento em PDF).",
                "Continue pagando as parcelas enquanto a reclamação estiver em andamento.",
            ]);
    }

    private static Documento ContestacaoCartao(PedidoDocumento p)
    {
        var a = p.Cartao!;
        var t = a.Teto;
        var desde = t.DesdeMes is { Length: 7 } m ? Formato.MesExtenso(m) : "—";
        return new Documento(
            p.Tipo,
            "Contestação de encargos do cartão acima do teto legal",
            $"SAC e Ouvidoria de {a.Emissor}",
            "SAC do emissor do cartão; depois Ouvidoria",
            [
                $"Eu, {NomeCliente}, CPF {Cpf}, sou titular de cartão de crédito emitido por {a.Emissor}.",
                $"Desde {desde}, um saldo de {Formato.Brl(t.ValorOriginal)} está no crédito rotativo. Somando as faturas desde então, foram cobrados {Formato.Brl(t.EncargosCobrados)} em juros, IOF e encargos de atraso.",
                $"A Lei 14.690/2023 e a Resolução CMN 5.112/2023 limitam os juros e encargos do rotativo e do parcelamento da fatura a 100% do valor original da dívida. O valor cobrado passa esse limite em {Formato.Brl(t.Excedente)}.",
                $"Solicito: (1) o estorno de {Formato.Brl(t.Excedente)}; (2) que nenhum novo encargo seja lançado sobre este saldo; e (3) uma proposta de parcelamento do saldo restante sem novos juros.",
                PedidoResposta(),
            ],
            new AnexoDocumento("Anexo: encargos do cartão",
            [
                ["Valor original no rotativo", Formato.Brl(t.ValorOriginal)],
                ["Encargos cobrados desde então", Formato.Brl(t.EncargosCobrados)],
                ["Limite legal (100% do valor original)", Formato.Brl(t.Limite)],
                ["Cobrado acima do limite", Formato.Brl(t.Excedente)],
            ]),
            [
                "Envie pelo SAC do emissor do cartão (telefone, chat ou e-mail) e anote o número de protocolo.",
                .. OrientacoesBanco.Skip(1).SkipLast(1),
                "Continue pagando ao menos o mínimo da fatura enquanto a contestação estiver em andamento.",
            ]);
    }

    private static Documento Plano(PedidoDocumento p)
    {
        var pl = p.Plano!;
        var noPlano = pl.Propostas.Where(d => !d.ForaDoPlano).ToList();
        var fora = pl.Propostas.Where(d => d.ForaDoPlano).ToList();
        // Viável, cada credor recebe saldo ÷ prazo, que pode ser menos que o disponível: propõe a soma das parcelas,
        // para bater com a observação "As parcelas somam..." do próprio plano.
        var mensal = pl.Viavel ? Math.Round(noPlano.Sum(d => d.ParcelaProposta), 2) : pl.DisponivelMensal;
        var paragrafos = new List<string>
        {
            $"Eu, {NomeCliente}, CPF {Cpf}, peço a abertura do procedimento de repactuação de dívidas previsto nos artigos 104-A a 104-C do Código de Defesa do Consumidor, incluídos pela Lei 14.181/2021 (Lei do Superendividamento), com audiência de conciliação com todos os credores listados abaixo e plano de pagamento de até 5 anos que preserve o mínimo existencial.",
            $"Minha renda mensal é de {Formato.Brl(pl.RendaMensal)} e minhas despesas essenciais (moradia, alimentação, saúde, transporte) somam {Formato.Brl(pl.DespesasEssenciais)}. Hoje as parcelas das dívidas somam {Formato.Brl(pl.ParcelasAtuaisTotal)}, {Formato.Pct(pl.ComprometimentoAtualPct, 0)} da renda, o que não permite pagar as contas básicas.",
            $"Proponho destinar {Formato.Brl(mensal)} por mês ao pagamento das dívidas, preservando o mínimo existencial, em até {pl.PrazoMeses} meses, divididos entre os credores conforme a tabela anexa.",
        };
        if (fora.Count > 0)
            paragrafos.Add($"Ficam fora da repactuação, e seguem com a parcela atual, as dívidas com garantia real (CDC, art. 104-A, § 1º): {string.Join("; ", fora.Select(d => $"{d.Credor} ({d.Modalidade.Nome()})"))}.");
        paragrafos.AddRange(pl.Observacoes);
        paragrafos.Add($"Contato: {Contato}.");

        return new Documento(
            p.Tipo,
            "Proposta de plano de pagamento (Lei 14.181/2021)",
            "Procon, Defensoria Pública ou CEJUSC da sua cidade",
            "Audiência de conciliação com todos os credores",
            paragrafos,
            new AnexoDocumento("Anexo: proposta por credor",
                [.. noPlano.Concat(fora).Select(d => new[]
                {
                    $"{d.Credor} ({d.Modalidade.Nome()}), saldo {Formato.Brl(d.Saldo)}",
                    d.ForaDoPlano
                        ? $"fora do plano: segue com {Formato.Brl(d.ParcelaAtual)}/mês"
                        : $"{Formato.Brl(d.ParcelaProposta)}/mês em {d.PrazoMeses} meses (hoje {Formato.Brl(d.ParcelaAtual)})",
                })]),
            [
                "Leve este documento, RG, CPF, comprovante de renda, comprovantes das despesas essenciais e os contratos ou extratos de cada dívida.",
                "Para ter a lista completa das suas dívidas, gere o relatório de Empréstimos e Financiamentos (SCR) no Registrato do Banco Central: bcb.gov.br/cidadaniafinanceira/registrato. É grátis e usa a sua conta gov.br (nível prata ou ouro).",
                "O credor que faltar à audiência sem justificativa tem a cobrança suspensa e os juros de atraso interrompidos. Se o valor da dívida for certo e conhecido, ele fica sujeito ao plano e só recebe depois dos credores presentes (CDC, art. 104-A, § 2º).",
                "Continue pagando o que conseguir enquanto o procedimento estiver em andamento.",
                "Base legal: Lei 14.181/2021, que incluiu os artigos 104-A a 104-C no CDC (planalto.gov.br/ccivil_03/_ato2019-2022/2021/lei/l14181.htm), e Decreto 11.150/2022, com o mínimo existencial de R$ 600 dado pelo Decreto 11.567/2023 (planalto.gov.br/ccivil_03/_ato2019-2022/2022/decreto/D11150.htm).",
            ]);
    }

    // ---------------------------------------------------------------- partes comuns

    private static string Identificacao(ContratoExtraido c) =>
        $"Eu, {NomeCliente}, CPF {Cpf}, sou titular do contrato de {Minuscula(c.Modalidade.Nome())} firmado com {c.Instituicao.Nome} em {Formato.Data(c.DataEmissao)}, no valor total de {Formato.Brl(c.ValorTotalFinanciado)}, em {c.NumeroParcelas} parcelas de {Formato.Brl(c.ValorParcela)}.";

    /// <summary>"Consignado INSS" → "consignado INSS": só a primeira letra, para não estragar siglas.</summary>
    private static string Minuscula(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    private static string PedidoResposta() => $"Peço resposta por escrito em até 10 dias. Contato: {Contato}.";

    private static List<Sinal> Filtrar(PedidoDocumento p, IEnumerable<string> codigos)
    {
        var set = codigos.ToHashSet();
        return [.. (p.Analise?.Sinais ?? []).Where(s => set.Contains(s.Codigo))];
    }

    private static List<Sinal> SinaisTarifa(PedidoDocumento p) =>
        Filtrar(p, TarifaPorSinal.Keys).Where(s => p.Contrato!.Tarifas.GetValueOrDefault(TarifaPorSinal[s.Codigo]) > 0).ToList();

    /// <summary>Memória de cálculo: valores do contrato e do recálculo, para o banco conferir.</summary>
    private static AnexoDocumento? AnexoCalculo(PedidoDocumento p)
    {
        if (p.Contrato is not { } c || p.Analise is not { } a) return null;
        var linhas = new List<string[]>
        {
            new[] { "Instituição", c.Instituicao.Nome },
            new[] { "Modalidade", c.Modalidade.Nome() },
            new[] { "Data de emissão", Formato.Data(c.DataEmissao) },
            new[] { "Valor liberado", Formato.Brl(c.ValorLiberado) },
            new[] { "Valor total financiado", Formato.Brl(c.ValorTotalFinanciado) },
            new[] { "Parcelas", $"{c.NumeroParcelas} × {Formato.Brl(c.ValorParcela)}" },
            new[] { "Taxa de juros declarada", c.TaxaJurosAmDeclarada is { } t ? $"{Formato.Pct(t)} ao mês" : "não informada" },
            new[] { "Taxa efetiva recalculada", $"{Formato.Pct(a.Calculo.TaxaEfetivaAm)} ao mês" },
            new[] { "CET declarado", c.CetAaDeclarado is { } cet ? $"{Formato.Pct(cet)} ao ano" : "não informado" },
            new[] { "CET recalculado (Res. CMN 3.517/2007)", $"{Formato.Pct(a.Calculo.CetRealAa)} ao ano" },
        };
        if (a.Calculo.IofCobrado > a.Calculo.IofCorreto + 0.01)
            linhas.Add(["IOF cobrado / IOF pelo Decreto 6.306/2007", $"{Formato.Brl(a.Calculo.IofCobrado)} / {Formato.Brl(a.Calculo.IofCorreto)}"]);
        if (a.Mercado is { } m)
        {
            linhas.Add([$"Taxa média do Banco Central ({Formato.MesExtenso(m.Mes)})", $"{Formato.Pct(m.MediaAm)} ao mês"]);
            linhas.Add(["Pago acima da média até o fim do contrato", Formato.Brl(m.PagoAcimaDaMediaTotalPrevisto)]);
        }
        return new AnexoDocumento("Anexo: memória de cálculo", linhas);
    }
}
