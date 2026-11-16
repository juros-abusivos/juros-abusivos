// Ponto único de acesso à API. As telas importam só daqui.
// Endpoints que já existem → real.ts. Os demais → mocks/, até o backend implementar
// (o contrato de cada um está em docs/API-FRONT.md). Para usar o backend real num grupo:
//   VITE_APIS_REAIS=cartao,documentos npm run dev      (ou VITE_APIS_REAIS=todas)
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
    usaMock('mapa') ? outros.mapaDoJuro(modalidade, ano, mes) : get<MapaJuro>(`/api/mapa?modalidade=${modalidade}&ano=${ano}&mes=${mes}`),
}

export { EXEMPLOS_GOLPE } from './mocks/outros'
export * from './tipos'
export { ErroApi } from './http'
