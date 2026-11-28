// MOCK do espaço E3 (cartão). O backend ainda não tem estes endpoints.
// A lógica segue as regras reais para a demo ser crível, mas é simplificada:
// o backend deve reimplementar em C# usando JuroAbusivo.Financeiro.Cartao (VerificarTeto, PadraoVulnerabilidade).
import { parcelaPrice, r2, brl, mesExtenso } from '../../formato'
import { esperar } from '../http'
import type { AnaliseCartao, ConjuntoFaturas, FaturaExtraida, ResultadoExtracaoFaturas, SaidaCartao, Sinal } from '../tipos'

// Taxas médias PF de set/2026 (BC), as mesmas da pesquisa de mercado.
const TAXAS = { rotativo: 15.29, parcelamento: 9.37, pessoal: 6.42, pessoalBarato: 4.2, consignadoClt: 3.75 }
const IOF_MES = 0.0038 + 0.000082 * 30

interface Mes {
  compras: number
  /** Quanto a pessoa pagou: 'total', 'minimo' ou um valor. */
  paga: 'total' | 'minimo' | number
  parcelar?: { de: number }
}

/** Gera faturas mês a mês aplicando juros, IOF e mora como uma fatura real faria. */
function gerar(inicio: string, meses: Mes[]): FaturaExtraida[] {
  const [a0, m0] = inicio.split('-').map(Number)
  let rotativo = 0
  let parc: { parcela: number; numero: number; de: number } | null = null
  return meses.map((m, k) => {
    const d = new Date(a0, m0 - 1 + k, 10)
    const mes = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`
    const juros = r2(rotativo * (TAXAS.rotativo / 100))
    const iof = r2(rotativo * IOF_MES)
    const parcelaMes = parc ? parc.parcela : 0
    const total = r2(m.compras + rotativo + juros + iof + parcelaMes)
    const minimo = r2(Math.max(total * 0.15, Math.min(total, 50)))
    let pago = m.paga === 'total' ? total : m.paga === 'minimo' ? minimo : m.paga
    let multa = 0
    let mora = 0
    if (pago < minimo) {
      multa = r2((minimo - pago) * 0.02)
      mora = r2((minimo - pago) * 0.01)
    }
    let restante = r2(total - pago + multa + mora)
    let novoParc = parc ? { ...parc, numero: parc.numero + 1 } : null
    if (novoParc && novoParc.numero > novoParc.de) novoParc = null
    if (m.parcelar && restante > 0) {
      novoParc = { parcela: r2(parcelaPrice(restante, TAXAS.parcelamento, m.parcelar.de)), numero: 1, de: m.parcelar.de }
      restante = 0
      pago = r2(total)
    }
    const fatura: FaturaExtraida = {
      mes,
      vencimento: `${mes}-10`,
      total,
      pagamento_minimo: minimo,
      valor_pago: r2(pago),
      saldo_rotativo: restante,
      juros_rotativo: juros,
      iof,
      multa_mora: multa,
      juros_mora: mora,
      parcelamento_fatura: parc ? { ...parc } : null,
      taxa_rotativo_am: TAXAS.rotativo,
      taxa_parcelamento_am: parc ? TAXAS.parcelamento : null,
    }
    rotativo = restante
    parc = novoParc
    return fatura
  })
}

export const CONJUNTOS: ConjuntoFaturas[] = [
  {
    id: 'rotativo-longo',
    titulo: 'Pagando o mínimo há 8 meses',
    descricao: 'Uma compra grande em março; desde então, só o pagamento mínimo. Os encargos já passaram do valor original.',
    emissor: 'Banco Fictício Alfa',
    renda_mensal: 3200,
    faturas: gerar('2026-03', [
      { compras: 3400, paga: 600 },
      { compras: 180, paga: 'minimo' },
      { compras: 220, paga: 'minimo' },
      { compras: 150, paga: 300 },
      { compras: 260, paga: 'minimo' },
      { compras: 140, paga: 'minimo' },
      { compras: 190, paga: 'minimo' },
      { compras: 210, paga: 'minimo' },
    ]),
  },
  {
    id: 'tres-em-seis',
    titulo: 'Rotativo em 4 de 6 faturas',
    descricao: 'Entra e sai do rotativo. Ainda longe do teto, mas já no padrão de risco da Res. BCB 602.',
    emissor: 'Banco Digital Fictício Zeta',
    renda_mensal: 4500,
    faturas: gerar('2026-05', [
      { compras: 2100, paga: 1500 },
      { compras: 1800, paga: 'total' },
      { compras: 2300, paga: 1700 },
      { compras: 1900, paga: 'total' },
      { compras: 2600, paga: 1900 },
      { compras: 2000, paga: 2200 },
    ]),
  },
  {
    id: 'parcelou',
    titulo: 'Parcelou a fatura uma vez',
    descricao: 'Parcelou uma fatura em 10 vezes e paga o resto em dia. Nenhum sinal grave.',
    emissor: 'Cooperativa Fictícia Gama',
    renda_mensal: 5200,
    faturas: gerar('2026-05', [
      { compras: 1600, paga: 'total' },
      { compras: 3900, paga: 900, parcelar: { de: 10 } },
      { compras: 1400, paga: 'total' },
      { compras: 1700, paga: 'total' },
      { compras: 1500, paga: 'total' },
      { compras: 1650, paga: 'total' },
    ]),
  },
]

export async function exemplosFaturas(): Promise<ConjuntoFaturas[]> {
  await esperar(150)
  return CONJUNTOS
}

/** Mock de POST /api/cartao/extrair: devolve o primeiro conjunto de exemplo. */
export async function extrairFaturas(arquivos: File[]): Promise<ResultadoExtracaoFaturas> {
  await esperar(900)
  const c = CONJUNTOS[0]
  return {
    emissor: c.emissor,
    faturas: c.faturas,
    avisos: [`Leitura simulada: ${arquivos.length} arquivo(s) recebido(s); mostrando faturas de exemplo.`],
    simulado: true,
  }
}

export async function analisarCartao(emissor: string, faturas: FaturaExtraida[]): Promise<AnaliseCartao> {
  await esperar()
  const fs = [...faturas].sort((a, b) => a.mes.localeCompare(b.mes))
  const ultima = fs[fs.length - 1]

  // Teto de 100%: encargos desde que a dívida entrou no rotativo, contra o valor que entrou.
  const k = fs.findIndex(f => f.saldo_rotativo > 0)
  const valorOriginal = k >= 0 ? fs[k].saldo_rotativo : 0
  const encargos = k >= 0 ? r2(fs.slice(k + 1).reduce((s, f) => s + f.juros_rotativo + f.iof + f.multa_mora + f.juros_mora, 0)) : 0
  const excedente = r2(Math.max(0, encargos - valorOriginal))

  // Padrão da Res. BCB 602: crédito caro em 3+ das últimas 6 faturas.
  // Conta a fatura que foi para o rotativo ou em que um parcelamento foi contratado (parcela 1),
  // não cada mês de um parcelamento já em curso.
  const janela = fs.slice(-6)
  const caras = janela.filter(f => f.saldo_rotativo > 0 || f.parcelamento_fatura?.numero === 1)
  const padrao = caras.length >= 3

  // Saldo do parcelamento = valor presente das parcelas que faltam (o que se quita hoje), não a soma delas.
  const pf = ultima.parcelamento_fatura
  const faltam = pf ? pf.de - pf.numero : 0
  const ip = TAXAS.parcelamento / 100
  const saldoParcelado = pf && faltam > 0 ? r2((pf.parcela * (1 - Math.pow(1 + ip, -faltam))) / ip) : 0
  const saldo = r2(ultima.saldo_rotativo + saldoParcelado)

  const sinais: Sinal[] = []
  if (excedente > 0)
    sinais.push({
      codigo: 'teto_rotativo_ultrapassado',
      gravidade: 'alta',
      explicacao: `Desde ${mesExtenso(fs[k].mes)}, os juros e encargos somam ${brl(encargos)}, acima do valor original de ${brl(valorOriginal)}. Os ${brl(excedente)} a mais passam do teto legal.`,
      base: 'Lei 14.690/2023 e Res. CMN 5.112/2023: juros e encargos do rotativo e do parcelamento limitados a 100% do valor original',
    })
  if (padrao)
    sinais.push({
      codigo: 'padrao_vulnerabilidade',
      gravidade: 'media',
      explicacao: `Você usou rotativo ou parcelamento em ${caras.length} das últimas ${janela.length} faturas. A partir de 31/03/2027, o banco só poderá te oferecer renegociação, portabilidade ou troca por crédito mais barato.`,
      base: 'Res. BCB 602/2026 (cliente em situação de vulnerabilidade)',
    })

  const saidas: SaidaCartao[] = []
  let referencia: SaidaCartao | null = null
  if (saldo > 0) {
    const soParcelamento = ultima.saldo_rotativo === 0 && ultima.parcelamento_fatura !== null
    const n = soParcelamento ? ultima.parcelamento_fatura!.de - ultima.parcelamento_fatura!.numero : 12
    if (soParcelamento) {
      const p = ultima.parcelamento_fatura!
      referencia = {
        codigo: 'continuar_parcelamento', nome: 'Continuar no parcelamento', taxa_am: TAXAS.parcelamento, prazo_meses: n,
        parcela: p.parcela, custo_total: r2(p.parcela * n), economia: 0, recomendada: false,
        observacao: `Faltam ${n} parcelas de ${brl(p.parcela)}.`,
      }
    } else {
      const folgaTeto = Math.max(0, valorOriginal - encargos)
      const juros = r2(Math.min(saldo * (Math.pow(1 + TAXAS.rotativo / 100, n) - 1), folgaTeto))
      referencia = {
        codigo: 'ficar_no_rotativo', nome: 'Continuar no rotativo', taxa_am: TAXAS.rotativo, prazo_meses: n,
        parcela: r2((saldo + juros) / n), custo_total: r2(saldo + juros), economia: 0, recomendada: false,
        observacao: excedente > 0
          ? `O teto já foi atingido: novos encargos sobre esta dívida são indevidos. Conteste os ${brl(excedente)} cobrados a mais.`
          : `O teto de 100% limita os encargos que ainda podem ser cobrados a ${brl(folgaTeto)}.`,
      }
    }
    const base = referencia.custo_total
    const opcao = (codigo: SaidaCartao['codigo'], nome: string, taxa: number, observacao: string): SaidaCartao => {
      const parcela = r2(parcelaPrice(saldo, taxa, n))
      const custo = r2(parcela * n)
      return { codigo, nome, taxa_am: taxa, prazo_meses: n, parcela, custo_total: custo, economia: r2(base - custo), observacao, recomendada: false }
    }
    if (!soParcelamento) saidas.push(opcao('parcelamento_fatura', 'Parcelamento da fatura', TAXAS.parcelamento, 'Oferecido pelo próprio emissor do cartão.'))
    saidas.push(opcao('credito_pessoal', 'Crédito pessoal (média do mercado)', TAXAS.pessoal, 'Taxa média do mercado; seu banco pode cobrar mais ou menos.'))
    saidas.push(opcao('portabilidade', 'Crédito pessoal em banco mais barato', TAXAS.pessoalBarato, 'Taxa de um banco entre os 25% mais baratos que atendem perfis como o seu.'))
    saidas.push(opcao('consignado_clt', 'Consignado CLT', TAXAS.consignadoClt, 'Só para quem tem carteira assinada. A parcela é descontada do salário.'))
    // Mesma regra do backend: só recomenda se economizar (DT-02).
    const candidatas = saidas.filter(s => s.codigo !== 'consignado_clt' && s.economia > 0)
    const melhor = candidatas.reduce<SaidaCartao | null>((a, b) => (a === null || b.custo_total < a.custo_total ? b : a), null)
    if (melhor) melhor.recomendada = true
    saidas.sort((a, b) => a.custo_total - b.custo_total)
  }

  return {
    emissor,
    saldo_atual: saldo,
    teto: {
      valor_original: valorOriginal,
      encargos_cobrados: encargos,
      limite: valorOriginal,
      excedente,
      ultrapassou: excedente > 0,
      desde_mes: k >= 0 ? fs[k].mes : null,
    },
    vulnerabilidade: { padrao, faturas_com_credito_caro: caras.length, janela: janela.length, minimo: 3, meses_com_credito_caro: caras.map(f => f.mes) },
    referencia,
    saidas,
    sinais,
    simulado: true,
  }
}
