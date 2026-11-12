// Tipos espelham os records C# (snake_case via Json.Opcoes no backend).

export type Modalidade =
  | 'credito_pessoal_nao_consignado'
  | 'aquisicao_veiculos'
  | 'consignado_inss'
  | 'consignado_clt'
  | 'consignado_servidor_publico'
  | 'cartao_rotativo'
  | 'cartao_parcelado'
  | 'cheque_especial'

export const NOME_MODALIDADE: Record<Modalidade, string> = {
  credito_pessoal_nao_consignado: 'Crédito pessoal',
  aquisicao_veiculos: 'Financiamento de veículo',
  consignado_inss: 'Consignado INSS',
  consignado_clt: 'Consignado CLT',
  consignado_servidor_publico: 'Consignado servidor',
  cartao_rotativo: 'Rotativo do cartão',
  cartao_parcelado: 'Parcelamento da fatura',
  cheque_especial: 'Cheque especial',
}

export interface Contrato {
  instituicao: { nome: string; cnpj?: string | null }
  modalidade: Modalidade
  data_emissao: string
  primeiro_vencimento: string
  numero_parcelas: number
  valor_parcela: number
  valor_liberado: number
  valor_total_financiado: number
  iof: number
  tarifas: Record<string, number>
  seguro?: { premio: number; seguradora?: string | null; optou: boolean; termo_apartado: boolean } | null
  taxa_juros_am_declarada?: number | null
  taxa_juros_aa_declarada?: number | null
  cet_am_declarado?: number | null
  cet_aa_declarado?: number | null
  capitalizacao_mensal_pactuada?: boolean | null
  veiculo?: { descricao?: string | null; zero_km: boolean; laudo_avaliacao?: string | null } | null
  cliente: { renda_mensal?: number | null; cliente_desde?: string | null; parcelas_consignadas_existentes?: number | null }
}

export interface ResultadoExtracao {
  contrato: Contrato | null
  avisos: string[]
  metodo: string
  caracteres_lidos: number
}

export interface Sinal {
  codigo: string
  gravidade: 'baixa' | 'media' | 'alta'
  explicacao: string
  base: string
}

export interface ResultadoAnalise {
  calculo: {
    taxa_efetiva_am: number
    taxa_efetiva_aa: number
    cet_real_am: number
    cet_real_aa: number
    iof_correto: number
    iof_cobrado: number
    total_pago_previsto: number
    parcelas_vencidas_ate_ref: number
    comprometimento_renda_pct: number | null
  }
  mercado: {
    mes: string
    media_am: number
    media_aa: number
    multiplo_da_media: number
    parcela_se_fosse_media: number
    pago_acima_da_media_total_previsto: number
    pago_acima_da_media_ate_ref: number
    fonte: string
    posicao: { instituicoes_comparadas: number; percentil_mais_caras: number; periodo: string } | null
  } | null
  sinais: Sinal[]
  data_referencia: string
  aviso: string
}

export interface SimulacaoPortabilidade {
  saldo_devedor: number
  parcelas_restantes: number
  parcela_atual: number
  ofertas: { instituicao: string; taxa_am: number; nova_parcela: number; economia_total: number; economia_mensal: number }[]
  dados_mockados: boolean
}

async function json<T>(r: Response): Promise<T> {
  if (!r.ok) {
    const corpo = await r.text()
    throw new Error(`${r.status}: ${corpo.slice(0, 400)}`)
  }
  return r.json() as Promise<T>
}

const post = (url: string, body: unknown) =>
  fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })

export const api = {
  exemplos: () => fetch('/api/exemplos').then(r => json<string[]>(r)),
  exemplo: (id: string) => fetch(`/api/exemplos/${id}`).then(r => json<Contrato>(r)),
  extrair: (arquivo: File) => {
    const fd = new FormData()
    fd.append('arquivo', arquivo)
    return fetch('/api/extrair', { method: 'POST', body: fd }).then(r => json<ResultadoExtracao>(r))
  },
  analisar: (contrato: Contrato, dataReferencia?: string) =>
    post('/api/analisar', { contrato, data_referencia: dataReferencia }).then(r => json<ResultadoAnalise>(r)),
  portabilidade: (contrato: Contrato, dataReferencia?: string) =>
    post('/api/saidas/portabilidade', { contrato, data_referencia: dataReferencia }).then(r => json<SimulacaoPortabilidade>(r)),
}

export const brl = (v: number) => v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' })
export const pct = (v: number, casas = 2) => `${v.toLocaleString('pt-BR', { minimumFractionDigits: casas, maximumFractionDigits: casas })}%`
export const vezes = (v: number) => `${v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}x`
