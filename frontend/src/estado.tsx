import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import type { AnaliseCartao, Contrato, FaturaExtraida, PlanoSuperendividamento, ResultadoAnalise, SimulacaoPortabilidade } from './api'

/** O que o usuário já fez nesta sessão. Fica no sessionStorage para sobreviver a um F5 (some ao fechar a aba). */
export interface Estado {
  contrato: {
    contrato: Contrato
    avisos: string[]
    dataRef?: string
    analise?: ResultadoAnalise
    portabilidade?: SimulacaoPortabilidade | null
  } | null
  cartao: {
    emissor: string
    rendaMensal?: number
    faturas: FaturaExtraida[]
    avisos: string[]
    analise?: AnaliseCartao
  } | null
  plano: PlanoSuperendividamento | null
}

const VAZIO: Estado = { contrato: null, cartao: null, plano: null }
const CHAVE = 'juro-abusivo:estado'

function carregar(): Estado {
  try {
    const s = sessionStorage.getItem(CHAVE)
    return s ? { ...VAZIO, ...JSON.parse(s) } : VAZIO
  } catch {
    return VAZIO
  }
}

interface Ctx {
  estado: Estado
  atualizar: (parcial: Partial<Estado>) => void
}

const Contexto = createContext<Ctx | null>(null)

export function ProvedorEstado({ children }: { children: ReactNode }) {
  const [estado, setEstado] = useState<Estado>(carregar)

  useEffect(() => {
    try {
      sessionStorage.setItem(CHAVE, JSON.stringify(estado))
    } catch {
      /* modo privado ou cota cheia: segue só em memória */
    }
  }, [estado])

  const atualizar = (parcial: Partial<Estado>) => setEstado(e => ({ ...e, ...parcial }))
  return <Contexto.Provider value={{ estado, atualizar }}>{children}</Contexto.Provider>
}

export function useEstado() {
  const c = useContext(Contexto)
  if (!c) throw new Error('useEstado fora do ProvedorEstado')
  return c
}
