// Tipos da API. Espelham os records C# (JSON em snake_case via Json.Opcoes no backend).
// O contrato de cada endpoint está em docs/API-FRONT.md.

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
  consignado_servidor_publico: 'Consignado de servidor',
  cartao_rotativo: 'Rotativo do cartão',
  cartao_parcelado: 'Parcelamento da fatura',
  cheque_especial: 'Cheque especial',
}

// ---------------------------------------------------------------- contrato (existe no backend)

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

export type Gravidade = 'baixa' | 'media' | 'alta'

export interface Sinal {
  codigo: string
  gravidade: Gravidade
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

export interface TaxaMedia {
  modalidade: Modalidade
  ano: number
  mes: number
  taxa_am: number
  fonte: string
}

export interface TaxaInstituicao {
  instituicao: string
  cnpj8: string | null
  taxa_am: number
  taxa_aa: number
  posicao: number
  periodo: string
}

export interface DividaDesenrola {
  modalidade: Modalidade
  data_contratacao: string
  dias_em_atraso: number
}

export interface Saude {
  ok: boolean
  modo_extracao: string
  usar_apis_bcb: boolean
  /** O texto do PDF vai para um provedor de IA fora do servidor: a tela avisa e pede consentimento. */
  llm_externo: boolean
  provedor_llm: string | null
}

export interface SituacaoDesenrola {
  aberto: boolean
  prazo_adesao: string
  verificado_em: string
}

export interface ResultadoElegibilidade {
  elegivel: boolean
  motivos: string[]
}

// ---------------------------------------------------------------- cartão (E3)

export interface FaturaExtraida {
  /** Mês de referência, "AAAA-MM". */
  mes: string
  vencimento: string
  total: number
  pagamento_minimo: number
  valor_pago: number
  /** Parte da fatura que não foi paga e entrou no rotativo. */
  saldo_rotativo: number
  juros_rotativo: number
  iof: number
  multa_mora: number
  juros_mora: number
  parcelamento_fatura: { parcela: number; numero: number; de: number } | null
  taxa_rotativo_am: number
  taxa_parcelamento_am: number | null
}

export interface ConjuntoFaturas {
  id: string
  titulo: string
  descricao: string
  emissor: string
  renda_mensal: number
  faturas: FaturaExtraida[]
}

export interface ResultadoExtracaoFaturas {
  emissor: string
  faturas: FaturaExtraida[]
  avisos: string[]
  /** Como as faturas foram lidas: "llm", "llm_imagem" (PDF escaneado) ou "gabarito". */
  metodo?: string
}

export interface SaidaCartao {
  codigo: 'ficar_no_rotativo' | 'continuar_parcelamento' | 'parcelamento_fatura' | 'credito_pessoal' | 'portabilidade' | 'consignado_clt'
  nome: string
  taxa_am: number
  prazo_meses: number
  parcela: number
  custo_total: number
  economia: number
  observacao: string
  recomendada: boolean
}

export interface AnaliseCartao {
  emissor: string
  saldo_atual: number
  teto: {
    valor_original: number
    encargos_cobrados: number
    limite: number
    excedente: number
    ultrapassou: boolean
    desde_mes: string | null
  }
  vulnerabilidade: {
    padrao: boolean
    faturas_com_credito_caro: number
    janela: number
    minimo: number
    meses_com_credito_caro: string[]
  }
  /** O que acontece se nada mudar (continuar no rotativo ou no parcelamento). Base da economia das saídas. */
  referencia: SaidaCartao | null
  /** Alternativas para quitar o saldo, da mais barata para a mais cara. */
  saidas: SaidaCartao[]
  sinais: Sinal[]
}

// ---------------------------------------------------------------- documentos (E4)

export type TipoDocumento =
  | 'cancelamento_seguro'
  | 'estorno_tarifa'
  | 'reclamacao_sac'
  | 'reclamacao_consumidor_gov'
  | 'contestacao_cartao'
  | 'plano_superendividamento'

export interface PedidoDocumento {
  tipo: TipoDocumento
  contrato?: Contrato | null
  analise?: ResultadoAnalise | null
  cartao?: AnaliseCartao | null
  plano?: PlanoSuperendividamento | null
}

export interface Documento {
  tipo: TipoDocumento
  titulo: string
  destinatario: string
  canal: string
  paragrafos: string[]
  anexo: { titulo: string; linhas: [string, string][] } | null
  orientacoes: string[]
}

// ---------------------------------------------------------------- superendividamento (E4)

export interface DividaPlano {
  credor: string
  modalidade: Modalidade
  saldo: number
  parcela_atual: number
}

export interface PedidoPlano {
  renda_mensal: number
  despesas_essenciais: number
  dividas: DividaPlano[]
  prazo_max_meses?: number
}

export interface PlanoSuperendividamento {
  renda_mensal: number
  despesas_essenciais: number
  minimo_existencial: number
  disponivel_mensal: number
  parcelas_atuais_total: number
  comprometimento_atual_pct: number
  prazo_meses: number
  viavel: boolean
  /** fora_do_plano: dívida com garantia real (veículo), que a lei deixa fora da repactuação; mantém a parcela atual. */
  propostas: { credor: string; modalidade: Modalidade; saldo: number; parcela_atual: number; parcela_proposta: number; prazo_meses: number; fora_do_plano?: boolean }[]
  observacoes: string[]
}

// ---------------------------------------------------------------- detector de golpe (E5)

export interface AnaliseGolpe {
  risco: 'alto' | 'medio' | 'baixo'
  /** Golpe mais provável, quando os sinais formam um padrão conhecido. */
  tipo: { codigo: string; nome: string; como_funciona: string } | null
  alertas: { codigo: string; trecho: string; explicacao: string; gravidade: Gravidade; o_que_fazer: string }[]
  /** Do mais urgente para o mais geral. */
  recomendacoes: string[]
  /** Passos para quem já pagou ou passou dados (vazio sem sinal de alerta). */
  se_ja_pagou: string[]
}

// ---------------------------------------------------------------- Mapa do Juro (E6)

export interface LinhaMapa {
  instituicao: string
  taxa_am: number
  posicao_taxa: number
  /** Índice oficial por milhão de clientes no trimestre informado, quando publicado. */
  indice_reclamacoes: number | null
  conglomerado_reclamacoes: string | null
}

export interface MapaJuro {
  modalidade: Modalidade
  periodo: string | null
  media_am: number | null
  periodo_media: string | null
  periodo_reclamacoes: string | null
  fonte_reclamacoes: string | null
  linhas: LinhaMapa[]
}
