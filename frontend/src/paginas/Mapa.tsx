import { useEffect, useState } from 'react'
import { api, NOME_MODALIDADE, type MapaJuro, type Modalidade } from '../api'
import { Carregando, Erro, Simulado, useChamada } from '../componentes/comuns'
import { Dispersao } from '../componentes/graficos'
import { pct } from '../formato'

const MODALIDADES: Modalidade[] = ['credito_pessoal_nao_consignado', 'aquisicao_veiculos', 'consignado_inss', 'consignado_clt', 'consignado_servidor_publico']

type Ordem = 'taxa' | 'reclamacoes'

export function Mapa() {
  const { carregando, erro, rodar } = useChamada()
  const [modalidade, setModalidade] = useState<Modalidade>('credito_pessoal_nao_consignado')
  const [mapa, setMapa] = useState<MapaJuro | null>(null)
  const [ordem, setOrdem] = useState<Ordem>('taxa')

  useEffect(() => {
    const hoje = new Date()
    rodar(() => api.mapa(modalidade, hoje.getFullYear(), hoje.getMonth() + 1)).then(m => m && setMapa(m))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [modalidade])

  const linhas = mapa
    ? [...mapa.linhas].sort((a, b) => (ordem === 'taxa' ? b.taxa_am - a.taxa_am : b.indice_reclamacoes - a.indice_reclamacoes))
    : []
  const piores = mapa ? [...mapa.linhas].sort((a, b) => b.taxa_am * b.indice_reclamacoes - a.taxa_am * a.indice_reclamacoes).slice(0, 3) : []

  return (
    <div className="coluna" style={{ maxWidth: 900 }}>
      <h1>Mapa do Juro</h1>
      <p className="lead">Quem cobra mais caro e quem é mais reclamado. As instituições no canto de cima, à direita, são as duas coisas.</p>

      <label style={{ maxWidth: 360, marginBottom: 20 }}>
        Tipo de crédito
        <select value={modalidade} onChange={e => setModalidade(e.target.value as Modalidade)}>
          {MODALIDADES.map(m => <option key={m} value={m}>{NOME_MODALIDADE[m]}</option>)}
        </select>
      </label>

      <Erro erro={erro} />
      {carregando && <Carregando texto="Carregando o mapa…" />}

      {mapa && mapa.linhas.length > 0 && (
        <>
          <Simulado simulado={mapa.simulado} />
          {piores.length > 0 && (
            <p>
              Em {NOME_MODALIDADE[modalidade].toLowerCase()}, as combinações mais caras de taxa e reclamação são{' '}
              {piores.map(p => p.instituicao).join(', ').replace(/, ([^,]*)$/, ' e $1')}.
            </p>
          )}
          <Dispersao pontos={mapa.linhas.map(l => ({ nome: l.instituicao, x: l.taxa_am, y: l.indice_reclamacoes }))} media={mapa.media_am} />
          <small>Período das taxas: {mapa.periodo}. Reclamações procedentes no Banco Central por milhão de clientes, no último trimestre.</small>

          <section className="secao">
            <div className="recibo__linha" style={{ alignItems: 'end' }}>
              <h2 style={{ margin: 0 }}>Todas as instituições</h2>
              <label style={{ minWidth: 220 }}>
                Ordenar por
                <select value={ordem} onChange={e => setOrdem(e.target.value as Ordem)}>
                  <option value="taxa">Taxa mais alta</option>
                  <option value="reclamacoes">Mais reclamadas</option>
                </select>
              </label>
            </div>
            <div className="tabela-rolagem">
              <table>
                <thead><tr><th>Instituição</th><th className="num">Taxa ao mês</th><th className="num">Reclamações por milhão</th></tr></thead>
                <tbody>
                  {linhas.map(l => (
                    <tr key={l.instituicao}><td>{l.instituicao}</td><td className="num">{pct(l.taxa_am)}</td><td className="num">{l.indice_reclamacoes.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })}</td></tr>
                  ))}
                </tbody>
              </table>
            </div>
          </section>
        </>
      )}
      {mapa && mapa.linhas.length === 0 && <p>Ainda não há dados por instituição para esta modalidade neste mês.</p>}
    </div>
  )
}
