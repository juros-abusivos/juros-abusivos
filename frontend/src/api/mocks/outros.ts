// MOCKS de superendividamento (E4), detector de golpe (E5) e Mapa do Juro (E6).
import { r2 } from '../../formato'
import { esperar } from '../http'
import { real } from '../real'
import type { AnaliseGolpe, Gravidade, MapaJuro, Modalidade, PedidoPlano, PlanoSuperendividamento } from '../tipos'

// ---------------------------------------------------------------- superendividamento

/** Mínimo existencial do Decreto 11.567/2023 (valor contestado; configurável no backend). */
const MINIMO_EXISTENCIAL = 600

export async function montarPlano(p: PedidoPlano): Promise<PlanoSuperendividamento> {
  await esperar()
  const prazoMax = p.prazo_max_meses ?? 60
  const totalSaldo = p.dividas.reduce((s, d) => s + d.saldo, 0)
  const parcelasAtuais = p.dividas.reduce((s, d) => s + d.parcela_atual, 0)
  const preservado = Math.max(p.despesas_essenciais, MINIMO_EXISTENCIAL)
  const disponivel = r2(Math.max(0, p.renda_mensal - preservado))
  const prazoNecessario = disponivel > 0 ? Math.ceil(totalSaldo / disponivel) : Infinity
  const viavel = prazoNecessario <= prazoMax
  const prazo = viavel ? Math.max(1, prazoNecessario) : prazoMax
  const pagavel = disponivel * prazo

  const observacoes: string[] = [
    'Os valores propostos não incluem novos juros remuneratórios: a correção de cada dívida é negociada na audiência.',
  ]
  if (!viavel && disponivel > 0)
    observacoes.push(
      `Mesmo em ${prazoMax} meses, a renda disponível cobre ${Math.round((pagavel / totalSaldo) * 100)}% do saldo total. Proponho que o restante seja tratado na audiência, com redução de juros e encargos já cobrados.`,
    )
  if (disponivel === 0) observacoes.push('A renda não cobre as despesas essenciais. Procure a Defensoria Pública para orientação antes da audiência.')

  return {
    renda_mensal: p.renda_mensal,
    despesas_essenciais: p.despesas_essenciais,
    minimo_existencial: MINIMO_EXISTENCIAL,
    disponivel_mensal: disponivel,
    parcelas_atuais_total: r2(parcelasAtuais),
    comprometimento_atual_pct: p.renda_mensal > 0 ? (parcelasAtuais / p.renda_mensal) * 100 : 0,
    prazo_meses: prazo,
    viavel,
    propostas: p.dividas.map(d => ({
      credor: d.credor,
      modalidade: d.modalidade,
      saldo: d.saldo,
      parcela_atual: d.parcela_atual,
      parcela_proposta: totalSaldo > 0 ? r2((disponivel * d.saldo) / totalSaldo) : 0,
      prazo_meses: prazo,
    })),
    observacoes,
    simulado: true,
  }
}

// ---------------------------------------------------------------- golpe

const REGRAS: { codigo: string; re: RegExp; gravidade: Gravidade; explicacao: string }[] = [
  {
    codigo: 'pagamento_antecipado',
    re: /(taxa|pagamento|dep[oó]sito|pix|boleto)[^.!?\n]{0,50}(antecipad|adiantad|libera[çc][aã]o|antes d|para liberar|de abertura)/i,
    gravidade: 'alta',
    explicacao: 'Pedido de pagamento antes do serviço. Banco e advogado sério não cobram para "liberar" acordo ou revisão.',
  },
  {
    codigo: 'pare_de_pagar',
    re: /(pare|parar|suspend\w*|deix\w* de|n[aã]o (precisa )?pag)[^.!?\n]{0,15}pag/i,
    gravidade: 'alta',
    explicacao: 'Orientação para parar de pagar. No financiamento de veículo, isso leva à busca e apreensão do carro.',
  },
  {
    codigo: 'promessa_resultado',
    re: /(garant\w*|100 ?%|certeza|reduz\w*[^.!?\n]{0,25}\d{2} ?%|quita\w* (com|por)|limp\w* (o )?(seu )?nome)/i,
    gravidade: 'alta',
    explicacao: 'Promessa de resultado. Ninguém pode garantir o resultado de uma revisão; a OAB proíbe esse tipo de promessa.',
  },
  {
    codigo: 'contato_por_processo',
    re: /(processo|busca e apreens[aã]o|a[çc][aã]o judicial|consta (em|um) )/i,
    gravidade: 'media',
    explicacao: 'Contato a partir de um processo. Golpistas copiam dados de processos públicos para parecer oficiais.',
  },
  {
    codigo: 'urgencia',
    re: /(hoje|[uú]ltim[ao]s? (dia|vaga|chance)|urgente|imediat\w*|s[oó] at[eé] amanh[aã]|prazo final)/i,
    gravidade: 'media',
    explicacao: 'Pressa artificial para você decidir sem pesquisar.',
  },
  {
    codigo: 'canal_informal',
    re: /(whats\s?app|zap\b|wa\.me|telegram)/i,
    gravidade: 'baixa',
    explicacao: 'Contato só por aplicativo de mensagem, sem canal oficial verificável.',
  },
]

export async function analisarGolpe(mensagem: string): Promise<AnaliseGolpe> {
  await esperar()
  const alertas = REGRAS.flatMap(r => {
    const m = mensagem.match(r.re)
    return m ? [{ codigo: r.codigo, trecho: m[0].trim(), explicacao: r.explicacao, gravidade: r.gravidade }] : []
  })
  if (/advogad|escrit[oó]rio|dr\.|dra\./i.test(mensagem) && !/OAB\s*\/?\s*[A-Z]{2}\s*[\d.]+/i.test(mensagem))
    alertas.push({
      codigo: 'sem_oab',
      trecho: (mensagem.match(/advogad\w*|escrit[oó]rio|dra?\./i) ?? [''])[0],
      explicacao: 'Fala em advogado ou escritório, mas não informa o número da OAB. Peça o número e confira no Cadastro Nacional dos Advogados.',
      gravidade: 'media',
    })
  const altas = alertas.filter(a => a.gravidade === 'alta').length
  const risco = altas >= 2 || (altas >= 1 && alertas.length >= 3) ? 'alto' : alertas.length >= 1 ? 'medio' : 'baixo'
  return {
    risco,
    alertas,
    recomendacoes: [
      'Não faça nenhum pagamento antecipado e não envie fotos de documentos.',
      'Continue pagando as parcelas do contrato.',
      'Confira o advogado no Cadastro Nacional dos Advogados (cna.oab.org.br) antes de qualquer conversa.',
      'Você pode ver de graça, aqui, quanto paga acima da média e quais saídas existem fora da Justiça.',
    ],
    simulado: true,
  }
}

export const EXEMPLOS_GOLPE = [
  'Olá! Consta em nosso sistema um processo de busca e apreensão do seu veículo. Nosso escritório consegue reduzir sua parcela em 50% com 100% de garantia. Para liberar a revisão é só pagar a taxa de abertura de R$ 380 via PIX hoje. Chama no WhatsApp!',
  'Pare de pagar o banco agora! Com a nossa revisão de juros você quita seu financiamento pela metade. Últimas vagas desta semana.',
  'Prezado cliente, sua proposta de portabilidade foi registrada sob o protocolo 2026110301. Acompanhe pelo aplicativo oficial do banco ou pelo SAC 0800 que consta no seu contrato.',
]

// ---------------------------------------------------------------- Mapa do Juro

/** Índice de reclamações determinístico por nome (mock até integrarmos o Ranking de Reclamações do BC). */
function indiceFicticio(nome: string, taxa: number) {
  let h = 0
  for (const ch of nome) h = (h * 31 + ch.charCodeAt(0)) >>> 0
  const ruido = (h % 1000) / 1000
  return Math.round((4 + taxa * 2.2 + ruido * 18) * 10) / 10
}

export async function mapaDoJuro(modalidade: Modalidade, ano: number, mes: number): Promise<MapaJuro> {
  // As taxas vêm do endpoint real (/api/mercado/ranking); só o índice de reclamações é simulado.
  const [ranking, media] = await Promise.all([real.ranking(modalidade, ano, mes), real.media(modalidade, ano, mes)])
  return {
    modalidade,
    periodo: ranking[0]?.periodo ?? `${String(mes).padStart(2, '0')}/${ano}`,
    media_am: media?.taxa_am ?? null,
    linhas: ranking.map(r => ({
      instituicao: r.instituicao,
      taxa_am: r.taxa_am,
      posicao_taxa: r.posicao,
      indice_reclamacoes: indiceFicticio(r.instituicao, r.taxa_am),
    })),
    simulado: true,
  }
}

