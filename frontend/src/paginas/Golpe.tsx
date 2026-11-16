import { useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { api, EXEMPLOS_GOLPE, type AnaliseGolpe } from '../api'
import { Carregando, Erro, Simulado, useChamada } from '../componentes/comuns'

/** Grifa na mensagem os trechos que dispararam alerta. */
function grifar(texto: string, trechos: string[]): ReactNode[] {
  const validos = trechos.filter(Boolean)
  if (validos.length === 0) return [texto]
  const re = new RegExp(`(${validos.map(t => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|')})`, 'gi')
  return texto.split(re).map((parte, i) => (i % 2 === 1 ? <mark key={i}>{parte}</mark> : parte))
}

const RISCO = {
  alto: { titulo: 'Muito provavelmente é golpe', classe: '' },
  medio: { titulo: 'Tem sinais de alerta', classe: 'carimbo--neutro' },
  baixo: { titulo: 'Nenhum sinal de alerta encontrado', classe: 'carimbo--saida' },
}

export function Golpe() {
  const { carregando, erro, rodar } = useChamada()
  const [mensagem, setMensagem] = useState('')
  const [analise, setAnalise] = useState<AnaliseGolpe | null>(null)
  const [analisada, setAnalisada] = useState('')

  const analisar = async () => {
    const r = await rodar(() => api.analisarGolpe(mensagem))
    if (r) {
      setAnalise(r)
      setAnalisada(mensagem)
    }
  }

  return (
    <div className="coluna">
      <h1>É golpe?</h1>
      <p className="lead">Recebeu oferta de "revisão de juros", "limpar o nome" ou "baixar a parcela"? Cole a mensagem aqui.</p>

      <label>
        Mensagem recebida
        <textarea value={mensagem} onChange={e => setMensagem(e.target.value)} placeholder="Cole aqui o texto do WhatsApp, SMS, e-mail ou anúncio" />
      </label>
      <div className="acoes">
        <button onClick={analisar} disabled={carregando || mensagem.trim().length < 10}>Verificar a mensagem</button>
      </div>
      <p className="apoio">Exemplos:</p>
      <div className="opcoes">
        {EXEMPLOS_GOLPE.map((ex, i) => (
          <button key={i} className="opcao" onClick={() => setMensagem(ex)}>
            <span>{ex.slice(0, 110)}…</span>
          </button>
        ))}
      </div>

      <Erro erro={erro} />
      {carregando && <Carregando texto="Verificando…" />}

      {analise && (
        <section className="secao" aria-live="polite">
          <Simulado simulado={analise.simulado} />
          <div className="recibo">
            <div className="recibo__linha">
              <h2 className="recibo__frase" style={{ fontFamily: 'var(--f-titulo)', fontSize: 'var(--t-6)', fontWeight: 760, fontStretch: '78%' }}>
                {RISCO[analise.risco].titulo}
              </h2>
              <p className={`carimbo ${RISCO[analise.risco].classe}`}>
                {analise.alertas.length}<small>{analise.alertas.length === 1 ? 'sinal de alerta' : 'sinais de alerta'}</small>
              </p>
            </div>
            <blockquote className="citacao">{grifar(analisada, analise.alertas.map(a => a.trecho))}</blockquote>
          </div>
          {analise.alertas.length > 0 && (
            <ul className="sinais">
              {analise.alertas.map(a => (
                <li key={a.codigo} className={`sinal sinal--${a.gravidade}`}>
                  <h3><mark>“{a.trecho}”</mark></h3>
                  <p>{a.explicacao}</p>
                </li>
              ))}
            </ul>
          )}
          <h3 style={{ marginTop: 28 }}>O que fazer</h3>
          <ul>{analise.recomendacoes.map(r => <li key={r}>{r}</li>)}</ul>
          <div className="acoes">
            <Link className="botao" to="/contrato">Analisar meu contrato de graça</Link>
          </div>
        </section>
      )}
    </div>
  )
}
