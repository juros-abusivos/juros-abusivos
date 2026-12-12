// Ponto único de acesso à API. As telas importam só daqui.
// Os endpoints básicos ficam em real.ts; os de cartão, documentos, plano, golpe e mapa, aqui.
// O contrato de cada um está em docs/API-FRONT.md.
import { get, post, postForm } from './http'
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
  exemplosFaturas: () => get<ConjuntoFaturas[]>('/api/cartao/exemplos'),
  extrairFaturas: (arquivos: File[]) => {
    const fd = new FormData()
    arquivos.forEach(a => fd.append('arquivos', a))
    // A tela só libera o envio com a caixa de consentimento marcada; a API confere este campo.
    fd.append('consentimento', 'true')
    return postForm<ResultadoExtracaoFaturas>('/api/cartao/extrair', fd)
  },
  analisarCartao: (emissor: string, faturas: FaturaExtraida[]) =>
    post<AnaliseCartao>('/api/cartao/analisar', { emissor, faturas }),

  // E4 — documentos e superendividamento
  gerarDocumento: (p: PedidoDocumento) => post<Documento>('/api/documentos', p),
  montarPlano: (p: PedidoPlano) =>
    post<PlanoSuperendividamento>('/api/superendividamento/plano', p),

  // E5 — golpe
  analisarGolpe: (mensagem: string) => post<AnaliseGolpe>('/api/golpe/analisar', { mensagem }),

  // E6 — Mapa do Juro
  mapa: (modalidade: Modalidade, ano: number, mes: number) =>
    get<MapaJuro>(`/api/mapa?modalidade=${modalidade}&ano=${ano}&mes=${mes}`),
}

export * from './tipos'
export { ErroApi } from './http'
