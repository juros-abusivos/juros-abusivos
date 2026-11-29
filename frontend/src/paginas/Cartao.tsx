import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { api, type ConjuntoFaturas, type FaturaExtraida } from '../api'
import { Avisos, Carregando, Erro, Passos, useChamada, useLeituraPdf } from '../componentes/comuns'
import { useEstado } from '../estado'
import { brl, mesCurto } from '../formato'

export function Cartao() {
  const { estado, atualizar } = useEstado()
  const navegar = useNavigate()
  const { carregando, erro, rodar } = useChamada()
  const [exemplos, setExemplos] = useState<ConjuntoFaturas[]>([])
  const atual = estado.cartao
  const ia = useLeituraPdf('das faturas')

  useEffect(() => {
    api.exemplosFaturas().then(setExemplos).catch(() => setExemplos([]))
  }, [])

  const usar = (emissor: string, faturas: FaturaExtraida[], avisos: string[], rendaMensal?: number) =>
    atualizar({ cartao: { emissor, faturas, avisos, rendaMensal } })

  const enviar = async (arquivos: File[]) => {
    const r = await rodar(() => api.extrairFaturas(arquivos))
    if (!r) return
    const escaneada = 'Pelo menos uma fatura é escaneada e foi lida como imagem. Confira os valores com mais atenção.'
    usar(r.emissor, r.faturas, r.metodo === 'llm_imagem' ? [escaneada, ...r.avisos] : r.avisos)
  }

  const analisar = async () => {
    if (!atual) return
    const analise = await rodar(() => api.analisarCartao(atual.emissor, atual.faturas))
    if (!analise) return
    atualizar({ cartao: { ...atual, analise } })
    navegar('/cartao/resultado')
  }

  return (
    <div className="coluna">
      <Passos atual={atual ? 1 : 0} nomes={['Envie as faturas', 'Confira', 'Entenda']} />
      <h1>Cartão sem armadilha</h1>
      <p className="lead">
        {ia.demonstracao ? 'Escolha um conjunto de faturas de exemplo.' : 'Envie as faturas dos últimos 6 meses.'} A gente verifica se os
        juros do rotativo passaram do teto legal e mostra o jeito mais barato de sair.
      </p>

      <Erro erro={erro} />
      {carregando && <Carregando texto={ia.demonstracao ? 'Carregando o exemplo…' : 'Lendo as faturas…'} />}

      {!atual && (
        <>
          {ia.aviso}
          <label className={`soltar${ia.liberado ? '' : ' soltar--bloqueado'}`}>
            <input type="file" accept="application/pdf" multiple onChange={e => e.target.files?.length && enviar([...e.target.files])} disabled={carregando || !ia.liberado} />
            <strong>Escolher as faturas em PDF</strong>
            <span className="apoio">Pode selecionar várias de uma vez. Os arquivos não são guardados.</span>
          </label>
          <section className="secao">
            <h2>Ou use um exemplo</h2>
            <div className="opcoes">
              {exemplos.map(x => (
                <button key={x.id} className="opcao" onClick={() => usar(x.emissor, x.faturas, ['Faturas de exemplo, com dados fictícios.'], x.renda_mensal)}>
                  <strong>{x.titulo}</strong>
                  <span>{x.descricao}</span>
                </button>
              ))}
            </div>
          </section>
        </>
      )}

      {atual && (
        <section className="secao">
          <h2>Confira as faturas de {atual.emissor}</h2>
          <Avisos avisos={atual.avisos} />
          <div className="tabela-rolagem">
            <table>
              <thead>
                <tr>
                  <th>Fatura</th><th className="num">Total</th><th className="num">Mínimo</th><th className="num">Pago</th>
                  <th className="num">Foi para o rotativo</th><th className="num">Juros e encargos</th><th>Parcelamento</th>
                </tr>
              </thead>
              <tbody>
                {atual.faturas.map(f => (
                  <tr key={f.mes}>
                    <td>{mesCurto(f.mes)}</td>
                    <td className="num">{brl(f.total)}</td>
                    <td className="num">{brl(f.pagamento_minimo)}</td>
                    <td className="num">{brl(f.valor_pago)}</td>
                    <td className="num">{f.saldo_rotativo > 0 ? brl(f.saldo_rotativo) : '—'}</td>
                    <td className="num">{brl(f.juros_rotativo + f.iof + f.multa_mora + f.juros_mora)}</td>
                    <td>{f.parcelamento_fatura ? `${f.parcelamento_fatura.numero} de ${f.parcelamento_fatura.de}` : '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="acoes acoes--fim">
            <button className="secundario" onClick={() => atualizar({ cartao: null })}>Trocar faturas</button>
            <button onClick={analisar} disabled={carregando}>Está certo, analisar</button>
          </div>
        </section>
      )}
    </div>
  )
}
