/** Erro da API com mensagem já pronta para a tela. */
export class ErroApi extends Error {
  readonly status?: number
  constructor(message: string, status?: number) {
    super(message)
    this.status = status
  }
}

// Quem usa o produto não sabe o que é a API. A dica técnica só aparece em desenvolvimento.
const DICA_DEV = import.meta.env.DEV ? ' (dev: confira se a API está rodando em http://localhost:5080)' : ''
const FORA_DO_AR = `Não conseguimos falar com o servidor. Confira sua internet e tente de novo.${DICA_DEV}`
const FALHOU = 'Algo deu errado do nosso lado. Tente de novo em instantes.'

async function ler<T>(r: Response): Promise<T> {
  if (!r.ok) {
    const corpo = await r.text()
    let detalhe = ''
    try {
      const j = JSON.parse(corpo)
      detalhe = j.erros?.join(' ') ?? j.erro ?? ''
    } catch {
      /* corpo não é JSON */
    }
    // Só mostra o texto que a própria API escreveu para o usuário (erro/erros). O resto vira mensagem genérica.
    throw new ErroApi(r.status >= 500 ? `${FALHOU}${DICA_DEV}` : detalhe || 'Não foi possível concluir. Confira os dados e tente de novo.', r.status)
  }
  return r.json() as Promise<T>
}

async function chamar<T>(input: string, init?: RequestInit): Promise<T> {
  let r: Response
  try {
    r = await fetch(input, init)
  } catch {
    throw new ErroApi(FORA_DO_AR)
  }
  if (r.status === 502 || r.status === 504)
    throw new ErroApi(FORA_DO_AR, r.status)
  return ler<T>(r)
}

export const get = <T>(url: string) => chamar<T>(url)

export const post = <T>(url: string, body: unknown) =>
  chamar<T>(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })

export const postForm = <T>(url: string, fd: FormData) => chamar<T>(url, { method: 'POST', body: fd })

// ---------------------------------------------------------------- mocks

/**
 * Todos os endpoints existem no backend. Estes grupos também têm um mock no navegador, para mexer na tela sem
 * depender da API. Só liga quando pedido:
 *   VITE_APIS_MOCK=cartao,golpe npm run dev    (ou VITE_APIS_MOCK=todas)
 */
export type GrupoMock = 'cartao' | 'documentos' | 'superendividamento' | 'golpe'

const mocks = new Set(
  String(import.meta.env.VITE_APIS_MOCK ?? '')
    .split(',')
    .map(s => s.trim())
    .filter(Boolean),
)

export const usaMock = (grupo: GrupoMock) => mocks.has('todas') || mocks.has(grupo)

/** Latência artificial para a tela de carregamento aparecer como apareceria de verdade. */
export const esperar = (ms = 450) => new Promise(r => setTimeout(r, ms))
