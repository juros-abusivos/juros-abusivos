/** Erro da API com mensagem já pronta para a tela. */
export class ErroApi extends Error {
  readonly status?: number
  constructor(message: string, status?: number) {
    super(message)
    this.status = status
  }
}

async function ler<T>(r: Response): Promise<T> {
  if (!r.ok) {
    const corpo = await r.text()
    let detalhe = corpo.slice(0, 300)
    try {
      const j = JSON.parse(corpo)
      detalhe = j.erros?.join('; ') ?? j.erro ?? j.title ?? detalhe
    } catch {
      /* corpo não é JSON */
    }
    throw new ErroApi(r.status >= 500 || r.status === 404 ? `A API respondeu ${r.status}. ${detalhe}` : detalhe, r.status)
  }
  return r.json() as Promise<T>
}

async function chamar<T>(input: string, init?: RequestInit): Promise<T> {
  let r: Response
  try {
    r = await fetch(input, init)
  } catch {
    throw new ErroApi('A API não respondeu. Confira se ela está rodando: dotnet run --project backend/src/JuroAbusivo.Api')
  }
  if (r.status === 502 || r.status === 504)
    throw new ErroApi('A API não respondeu. Confira se ela está rodando: dotnet run --project backend/src/JuroAbusivo.Api', r.status)
  return ler<T>(r)
}

export const get = <T>(url: string) => chamar<T>(url)

export const post = <T>(url: string, body: unknown) =>
  chamar<T>(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) })

export const postForm = <T>(url: string, fd: FormData) => chamar<T>(url, { method: 'POST', body: fd })

// ---------------------------------------------------------------- mocks

/**
 * Grupos de endpoints que ainda não existem no backend.
 * Para trocar um grupo pelo backend real quando ele ficar pronto:
 *   VITE_APIS_REAIS=cartao,documentos npm run dev
 */
export type GrupoMock = 'cartao' | 'documentos' | 'superendividamento' | 'golpe' | 'mapa'

const reais = new Set(
  String(import.meta.env.VITE_APIS_REAIS ?? '')
    .split(',')
    .map(s => s.trim())
    .filter(Boolean),
)

export const usaMock = (grupo: GrupoMock) => !reais.has(grupo) && !reais.has('todas')

/** Latência artificial para a tela de carregamento aparecer como apareceria de verdade. */
export const esperar = (ms = 450) => new Promise(r => setTimeout(r, ms))
