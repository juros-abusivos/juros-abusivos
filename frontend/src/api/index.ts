// Ponto único de acesso à API. As telas importam só daqui.
// Tudo vai para o backend (contrato de cada endpoint em docs/API-FRONT.md). Alguns grupos têm mock, só sob pedido:
//   VITE_APIS_MOCK=cartao,golpe npm run dev    (ou VITE_APIS_MOCK=todas)
import { get, post, postForm, usaMock } from './http'
import * as cartao from './mocks/cartao'
import * as docs from './mocks/documentos'
import * as outros from './mocks/outros'
import { real } from './real'
import type {
  AnaliseCartao,
  AnaliseGolpe,
  ConjuntoFaturas,
  Documento,
  FaturaExtraida,
  MapaJuro,
  Modalidade,
  PedidoDocumento,
  PedidoPlano,
  PlanoSuperendividamento,
  ResultadoExtracaoFaturas,
} from './tipos'

export const api = {
  ...real,

  // E3 — cartão
  exemplosFaturas: () => (usaMock('cartao') ? cartao.exemplosFaturas() : get<ConjuntoFaturas[]>('/api/cartao/exemplos')),
  extrairFaturas: (arquivos: File[]) => {
    if (usaMock('cartao')) return cartao.extrairFaturas(arquivos)
    const fd = new FormData()
    arquivos.forEach(a => fd.append('arquivos', a))
    return postForm<ResultadoExtracaoFaturas>('/api/cartao/extrair', fd)
  },
  analisarCartao: (emissor: string, faturas: FaturaExtraida[]) =>
    usaMock('cartao') ? cartao.analisarCartao(emissor, faturas) : post<AnaliseCartao>('/api/cartao/analisar', { emissor, faturas }),

  // E4 — documentos e superendividamento
  gerarDocumento: (p: PedidoDocumento) => (usaMock('documentos') ? docs.gerarDocumento(p) : post<Documento>('/api/documentos', p)),
  montarPlano: (p: PedidoPlano) =>
    usaMock('superendividamento') ? outros.montarPlano(p) : post<PlanoSuperendividamento>('/api/superendividamento/plano', p),

  // E5 — golpe
  analisarGolpe: (mensagem: string) => (usaMock('golpe') ? outros.analisarGolpe(mensagem) : post<AnaliseGolpe>('/api/golpe/analisar', { mensagem })),

  // E6 — Mapa do Juro
  mapa: (modalidade: Modalidade, ano: number, mes: number) =>
    get<MapaJuro>(`/api/mapa?modalidade=${modalidade}&ano=${ano}&mes=${mes}`),
}

export { EXEMPLOS_GOLPE } from './mocks/outros'
export * from './tipos'
export { ErroApi } from './http'
