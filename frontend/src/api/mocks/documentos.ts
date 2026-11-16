// MOCK de POST /api/documentos. Gera o texto do documento a partir do contrato, da análise ou do plano.
// Regras de redação (valem também para o backend): o documento é do próprio consumidor, não é petição;
// nunca diz "abusivo" nem "ilegal"; nunca orienta parar de pagar; deixa campos pessoais para o usuário preencher.
import { brl, data, mesExtenso, pct } from '../../formato'
import { esperar } from '../http'
import { NOME_MODALIDADE, type Documento, type PedidoDocumento, type Sinal } from '../tipos'

const NOME = '[seu nome completo]'
const CPF = '[seu CPF]'
const CONTATO = '[seu telefone e e-mail]'

const ORIENTACOES_BANCO = [
  'Envie pelo SAC do banco (telefone, chat ou e-mail) e anote o número de protocolo.',
  'Sem resposta em 5 dias úteis, ou com resposta insatisfatória, envie o mesmo texto à Ouvidoria, informando o protocolo do SAC.',
  'Se a Ouvidoria não resolver em 10 dias úteis, registre no Consumidor.gov.br ou no Banco Central (bcb.gov.br/acessoinformacao/registrarreclamacao).',
  'Continue pagando as parcelas enquanto a reclamação estiver em andamento.',
]

const TARIFAS: Record<string, string> = {
  cadastro: 'tarifa de cadastro',
  avaliacao: 'tarifa de avaliação do bem',
  registro: 'despesa de registro do contrato',
  titulo_capitalizacao: 'título de capitalização',
  assistencia: 'assistência 24h',
}

const TARIFA_POR_SINAL: Record<string, string> = {
  avaliacao_sem_laudo: 'avaliacao',
  avaliacao_em_zero_km: 'avaliacao',
  cadastro_cliente_existente: 'cadastro',
  titulo_capitalizacao_embutido: 'titulo_capitalizacao',
  servico_acessorio_embutido: 'assistencia',
}

function anexoCalculo(p: PedidoDocumento): Documento['anexo'] {
  const c = p.contrato
  const a = p.analise
  if (!c || !a) return null
  const linhas: [string, string][] = [
    ['Instituição', c.instituicao.nome],
    ['Modalidade', NOME_MODALIDADE[c.modalidade]],
    ['Data de emissão', data(c.data_emissao)],
    ['Valor liberado', brl(c.valor_liberado)],
    ['Valor total financiado', brl(c.valor_total_financiado)],
    ['Parcelas', `${c.numero_parcelas} × ${brl(c.valor_parcela)}`],
    ['Taxa de juros declarada', c.taxa_juros_am_declarada != null ? `${pct(c.taxa_juros_am_declarada)} ao mês` : 'não informada'],
    ['Taxa efetiva recalculada', `${pct(a.calculo.taxa_efetiva_am)} ao mês`],
    ['CET declarado', c.cet_aa_declarado != null ? `${pct(c.cet_aa_declarado)} ao ano` : 'não informado'],
    ['CET recalculado (Res. CMN 3.517/2007)', `${pct(a.calculo.cet_real_aa)} ao ano`],
  ]
  if (a.mercado)
    linhas.push(
      [`Taxa média do Banco Central (${mesExtenso(a.mercado.mes)})`, `${pct(a.mercado.media_am)} ao mês`],
      ['Pago acima da média até o fim do contrato', brl(a.mercado.pago_acima_da_media_total_previsto)],
    )
  return { titulo: 'Anexo: memória de cálculo', linhas }
}

function identificacao(p: PedidoDocumento) {
  const c = p.contrato!
  return `Eu, ${NOME}, CPF ${CPF}, sou titular do contrato de ${NOME_MODALIDADE[c.modalidade].toLowerCase()} firmado com ${c.instituicao.nome} em ${data(c.data_emissao)}, no valor total de ${brl(c.valor_total_financiado)}, em ${c.numero_parcelas} parcelas de ${brl(c.valor_parcela)}.`
}

const sinaisDe = (p: PedidoDocumento, codigos: string[]): Sinal[] => (p.analise?.sinais ?? []).filter(s => codigos.includes(s.codigo))

function cancelamentoSeguro(p: PedidoDocumento): Documento {
  const c = p.contrato!
  const premio = c.seguro?.premio ?? 0
  return {
    tipo: p.tipo,
    titulo: 'Pedido de cancelamento do seguro prestamista e devolução do prêmio',
    destinatario: `SAC e Ouvidoria de ${c.instituicao.nome}`,
    canal: 'SAC do banco; depois Ouvidoria',
    paragrafos: [
      identificacao(p),
      `O contrato inclui um seguro prestamista de ${brl(premio)}${c.seguro?.seguradora ? `, com a ${c.seguro.seguradora}` : ''}, embutido no valor financiado. A contratação consta na própria cédula, sem termo de adesão separado e sem a opção de recusar ou de escolher outra seguradora.`,
      'Pelo entendimento do Superior Tribunal de Justiça no Tema 972, o consumidor não pode ser compelido a contratar seguro com a instituição financeira ou com seguradora por ela indicada. O artigo 39, inciso I, do Código de Defesa do Consumidor também veda condicionar o fornecimento de um produto à compra de outro.',
      `Por isso, solicito: (1) o cancelamento do seguro; (2) a devolução de ${brl(premio)}, com a correção e os juros que incidiram sobre esse valor por ele ter sido financiado; e (3) o recálculo das parcelas restantes sem o prêmio.`,
      `Peço resposta por escrito em até 10 dias. Contato: ${CONTATO}.`,
    ],
    anexo: anexoCalculo(p),
    orientacoes: ORIENTACOES_BANCO,
  }
}

function estornoTarifa(p: PedidoDocumento): Documento {
  const c = p.contrato!
  const sinais = sinaisDe(p, Object.keys(TARIFA_POR_SINAL))
  const itens = sinais.map(s => {
    const chave = TARIFA_POR_SINAL[s.codigo]
    return `${TARIFAS[chave]} de ${brl(c.tarifas[chave] ?? 0)}: ${s.explicacao} (${s.base})`
  })
  const total = sinais.reduce((t, s) => t + (c.tarifas[TARIFA_POR_SINAL[s.codigo]] ?? 0), 0)
  return {
    tipo: p.tipo,
    titulo: 'Pedido de estorno de tarifas e encargos',
    destinatario: `SAC e Ouvidoria de ${c.instituicao.nome}`,
    canal: 'SAC do banco; depois Ouvidoria',
    paragrafos: [
      identificacao(p),
      `Ao revisar o contrato, identifiquei as seguintes cobranças que peço que sejam reavaliadas:`,
      ...itens.map((t, k) => `${k + 1}. ${t[0].toUpperCase()}${t.slice(1)}`),
      `Solicito o estorno de ${brl(total)}, com a correção e os juros que incidiram por esses valores terem sido financiados, e o recálculo das parcelas restantes. Caso a instituição entenda que alguma cobrança é devida, peço que envie o comprovante do serviço prestado (por exemplo, o laudo de avaliação).`,
      `Peço resposta por escrito em até 10 dias. Contato: ${CONTATO}.`,
    ],
    anexo: anexoCalculo(p),
    orientacoes: ORIENTACOES_BANCO,
  }
}

function reclamacaoSac(p: PedidoDocumento): Documento {
  const c = p.contrato!
  const sinais = sinaisDe(p, ['cet_declarado_menor_que_real', 'taxa_efetiva_divergente', 'iof_acima_do_legal', 'capitalizacao_nao_pactuada', 'acima_teto_inss', 'margem_consignavel_excedida'])
  return {
    tipo: p.tipo,
    titulo: 'Pedido de esclarecimento e revisão do cálculo do contrato',
    destinatario: `SAC e Ouvidoria de ${c.instituicao.nome}`,
    canal: 'SAC do banco; depois Ouvidoria',
    paragrafos: [
      identificacao(p),
      'Recalculei o contrato a partir dos valores impressos e encontrei as divergências abaixo:',
      ...sinais.map((s, k) => `${k + 1}. ${s.explicacao} (${s.base})`),
      'Solicito a planilha de cálculo completa do contrato, com a demonstração do Custo Efetivo Total, e a correção dos valores que estiverem em desacordo com o contratado e com as normas citadas, com a devolução do que foi pago a mais.',
      `Peço resposta por escrito em até 10 dias. Contato: ${CONTATO}.`,
    ],
    anexo: anexoCalculo(p),
    orientacoes: ORIENTACOES_BANCO,
  }
}

function consumidorGov(p: PedidoDocumento): Documento {
  const c = p.contrato!
  const a = p.analise
  const sinais = a?.sinais ?? []
  return {
    tipo: p.tipo,
    titulo: 'Reclamação para o Consumidor.gov.br',
    destinatario: c.instituicao.nome,
    canal: 'consumidor.gov.br (empresa deve responder em até 10 dias)',
    paragrafos: [
      `Relato: contrato de ${NOME_MODALIDADE[c.modalidade].toLowerCase()} de ${data(c.data_emissao)}, ${c.numero_parcelas} parcelas de ${brl(c.valor_parcela)}. Recalculando com os valores do próprio contrato, a taxa efetiva é ${a ? pct(a.calculo.taxa_efetiva_am) : '—'} ao mês e o CET é ${a ? pct(a.calculo.cet_real_aa) : '—'} ao ano${c.cet_aa_declarado != null ? `, contra ${pct(c.cet_aa_declarado)} declarados` : ''}.`,
      ...sinais.filter(s => !s.codigo.startsWith('taxa_') || s.codigo === 'taxa_efetiva_divergente').map(s => `• ${s.explicacao}`),
      'Já procurei o SAC (protocolo [número]) e a Ouvidoria (protocolo [número]) sem solução.',
      'Pedido: correção do contrato, cancelamento das cobranças indicadas e devolução dos valores pagos a mais, com o recálculo das parcelas restantes.',
    ],
    anexo: anexoCalculo(p),
    orientacoes: [
      'Antes, passe pelo SAC e pela Ouvidoria do banco: o Consumidor.gov.br pede os protocolos.',
      'No site, escolha a empresa, o assunto "Crédito Consignado / Pessoal / Financiamento" e cole o relato e o pedido.',
      'Anexe o contrato e a memória de cálculo (este documento em PDF).',
      'Continue pagando as parcelas enquanto a reclamação estiver em andamento.',
    ],
  }
}

function contestacaoCartao(p: PedidoDocumento): Documento {
  const a = p.cartao!
  const t = a.teto
  return {
    tipo: p.tipo,
    titulo: 'Contestação de encargos do cartão acima do teto legal',
    destinatario: `SAC e Ouvidoria de ${a.emissor}`,
    canal: 'SAC do emissor do cartão; depois Ouvidoria',
    paragrafos: [
      `Eu, ${NOME}, CPF ${CPF}, sou titular de cartão de crédito emitido por ${a.emissor}.`,
      `Desde ${t.desde_mes ? mesExtenso(t.desde_mes) : '—'}, um saldo de ${brl(t.valor_original)} está no crédito rotativo. Somando as faturas desde então, foram cobrados ${brl(t.encargos_cobrados)} em juros, IOF e encargos de atraso.`,
      `A Lei 14.690/2023 e a Resolução CMN 5.112/2023 limitam os juros e encargos do rotativo e do parcelamento da fatura a 100% do valor original da dívida. O valor cobrado passa esse limite em ${brl(t.excedente)}.`,
      `Solicito: (1) o estorno de ${brl(t.excedente)}; (2) que nenhum novo encargo seja lançado sobre este saldo; e (3) uma proposta de parcelamento do saldo restante sem novos juros.`,
      `Peço resposta por escrito em até 10 dias. Contato: ${CONTATO}.`,
    ],
    anexo: {
      titulo: 'Anexo: encargos por fatura',
      linhas: [
        ['Valor original no rotativo', brl(t.valor_original)],
        ['Encargos cobrados desde então', brl(t.encargos_cobrados)],
        ['Limite legal (100% do valor original)', brl(t.limite)],
        ['Cobrado acima do limite', brl(t.excedente)],
      ],
    },
    orientacoes: ORIENTACOES_BANCO,
  }
}

function planoSuperendividamento(p: PedidoDocumento): Documento {
  const pl = p.plano!
  return {
    tipo: p.tipo,
    titulo: 'Proposta de plano de pagamento (Lei 14.181/2021)',
    destinatario: 'Procon, Defensoria Pública ou CEJUSC da sua cidade',
    canal: 'Audiência de conciliação com todos os credores',
    paragrafos: [
      `Eu, ${NOME}, CPF ${CPF}, peço a abertura do procedimento de repactuação de dívidas previsto na Lei 14.181/2021 (Lei do Superendividamento), com audiência de conciliação com todos os credores listados abaixo.`,
      `Minha renda mensal é de ${brl(pl.renda_mensal)} e minhas despesas essenciais (moradia, alimentação, saúde, transporte) somam ${brl(pl.despesas_essenciais)}. Hoje as parcelas das dívidas somam ${brl(pl.parcelas_atuais_total)}, ${pct(pl.comprometimento_atual_pct, 0)} da renda, o que não permite pagar as contas básicas.`,
      `Proponho destinar ${brl(pl.disponivel_mensal)} por mês ao pagamento das dívidas, preservando o mínimo existencial, em até ${pl.prazo_meses} meses, divididos entre os credores conforme a tabela anexa.`,
      ...pl.observacoes,
      `Contato: ${CONTATO}.`,
    ],
    anexo: {
      titulo: 'Anexo: proposta por credor',
      linhas: pl.propostas.map(d => [
        `${d.credor} (${NOME_MODALIDADE[d.modalidade]}), saldo ${brl(d.saldo)}`,
        `${brl(d.parcela_proposta)}/mês em ${d.prazo_meses} meses (hoje ${brl(d.parcela_atual)})`,
      ]),
    },
    orientacoes: [
      'Leve este documento, RG, CPF, comprovante de renda, comprovantes das despesas essenciais e os contratos ou extratos de cada dívida.',
      'Para ter a lista completa das suas dívidas, baixe o Registrato no site do Banco Central (é grátis, pelo gov.br).',
      'O credor que faltar à audiência sem justificativa pode ficar sujeito ao plano.',
      'Continue pagando o que conseguir enquanto o procedimento estiver em andamento.',
    ],
  }
}

export async function gerarDocumento(p: PedidoDocumento): Promise<Documento> {
  await esperar(600)
  const precisa = (cond: unknown, o: string) => {
    if (!cond) throw new Error(`Para gerar este documento é preciso ${o}.`)
  }
  let d: Documento
  switch (p.tipo) {
    case 'cancelamento_seguro':
      precisa(p.contrato?.seguro, 'um contrato com seguro')
      d = cancelamentoSeguro(p)
      break
    case 'estorno_tarifa':
      precisa(p.contrato && p.analise, 'um contrato analisado')
      d = estornoTarifa(p)
      break
    case 'reclamacao_sac':
      precisa(p.contrato && p.analise, 'um contrato analisado')
      d = reclamacaoSac(p)
      break
    case 'reclamacao_consumidor_gov':
      precisa(p.contrato, 'um contrato')
      d = consumidorGov(p)
      break
    case 'contestacao_cartao':
      precisa(p.cartao, 'uma análise de cartão')
      d = contestacaoCartao(p)
      break
    case 'plano_superendividamento':
      precisa(p.plano, 'um plano montado')
      d = planoSuperendividamento(p)
      break
  }
  return { ...d, simulado: true }
}
