// Endpoints que JÁ existem no backend (backend/src/JuroAbusivo.Api/Program.cs).
import { get, post, postForm } from './http'
import type {
  Contrato,
  DividaDesenrola,
  Modalidade,
  ResultadoAnalise,
  ResultadoElegibilidade,
  ResultadoExtracao,
  Saude,
  SimulacaoPortabilidade,
  SituacaoDesenrola,
  TaxaInstituicao,
  TaxaMedia,
} from './tipos'

export const real = {
  saude: () => get<Saude>('/api/saude'),

  exemplos: () => get<string[]>('/api/exemplos'),
  exemplo: (id: string) => get<Contrato>(`/api/exemplos/${encodeURIComponent(id)}`),

  extrair: (arquivo: File) => {
    const fd = new FormData()
    fd.append('arquivo', arquivo)
    // A tela só libera o envio com a caixa de consentimento marcada; a API confere este campo.
    fd.append('consentimento', 'true')
    return postForm<ResultadoExtracao>('/api/extrair', fd)
  },

  analisar: (contrato: Contrato, dataReferencia?: string) =>
    post<ResultadoAnalise>('/api/analisar', { contrato, data_referencia: dataReferencia }),

  portabilidade: (contrato: Contrato, dataReferencia?: string) =>
    post<SimulacaoPortabilidade>('/api/saidas/portabilidade', { contrato, data_referencia: dataReferencia }),

  situacaoDesenrola: () => get<SituacaoDesenrola>('/api/saidas/desenrola'),
  desenrola: (divida: DividaDesenrola, rendaMensal: number, hoje?: string) =>
    post<ResultadoElegibilidade>('/api/saidas/desenrola', { divida, renda_mensal: rendaMensal, hoje }),

  media: async (modalidade: Modalidade, ano: number, mes: number): Promise<TaxaMedia | null> => {
    try {
      return await get<TaxaMedia>(`/api/mercado/media?modalidade=${modalidade}&ano=${ano}&mes=${mes}`)
    } catch (e) {
      if ((e as { status?: number }).status === 404) return null
      throw e
    }
  },

  ranking: (modalidade: Modalidade, ano: number, mes: number) =>
    get<TaxaInstituicao[]>(`/api/mercado/ranking?modalidade=${modalidade}&ano=${ano}&mes=${mes}`),
}
