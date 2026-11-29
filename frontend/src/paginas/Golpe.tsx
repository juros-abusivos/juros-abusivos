import { useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { api, type AnaliseGolpe } from '../api'
import { Carregando, Erro, useChamada } from '../componentes/comuns'

/** Mensagens de exemplo para testar a tela (a terceira não é golpe). */
const EXEMPLOS_GOLPE = [
  'Olá! Consta em nosso sistema um processo de busca e apreensão do seu veículo. Nosso escritório consegue reduzir sua parcela em 50% com 100% de garantia. Para liberar a revisão é só pagar a taxa de abertura de R$ 380 via PIX hoje. Chama no WhatsApp!',
  'Pare de pagar o banco agora! Com a nossa revisão de juros você quita seu financiamento pela metade. Últimas vagas desta semana.',
  'Prezado cliente, sua proposta de portabilidade foi registrada sob o protocolo 2026110301. Acompanhe pelo aplicativo oficial do banco ou pelo SAC 0800 que consta no seu contrato.',
  'Central de segurança do banco: identificamos uma compra suspeita de R$ 2.390 no seu cartão. Para cancelar, me passe o código que chegou por SMS e não desligue.',
  'Desenrola 2.0: sua dívida de cartão tem 90% de desconto. Pague a taxa de cadastro do acordo de R$ 79 pela chave Pix 11 98765-4321 até hoje.',
  'Compro seu carro financiado! Pago o ágio à vista e assumo as parcelas, sem precisar passar no banco. É só me entregar a chave.',
]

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
          {analise.tipo && (
            <div className="painel" style={{ marginTop: 20 }}>
              <p className="apoio" style={{ margin: 0 }}>Parece o golpe:</p>
              <h3 style={{ margin: '2px 0 6px' }}>{analise.tipo.nome}</h3>
              <p style={{ margin: 0 }}>{analise.tipo.como_funciona}</p>
            </div>
          )}
          {analise.alertas.length > 0 && (
            <ul className="sinais">
              {analise.alertas.map(a => (
                <li key={a.codigo} className={`sinal sinal--${a.gravidade}`}>
                  <h3><mark>“{a.trecho}”</mark></h3>
                  <p>{a.explicacao}</p>
                  <p className="acao"><strong>O que fazer:</strong> {a.o_que_fazer}</p>
                </li>
              ))}
            </ul>
          )}
          <h3 style={{ marginTop: 28 }}>O que fazer agora</h3>
          <ol>{analise.recomendacoes.map(r => <li key={r}>{r}</li>)}</ol>
          {analise.se_ja_pagou.length > 0 && (
            <details className="painel" style={{ marginTop: 20 }}>
              <summary><strong>Já pagou ou passou seus dados?</strong> Veja o que fazer, na ordem.</summary>
              <ol style={{ marginTop: 12 }}>{analise.se_ja_pagou.map(p => <li key={p}>{p}</li>)}</ol>
            </details>
          )}
          <div className="acoes">
            <Link className="botao" to="/contrato">Analisar meu contrato de graça</Link>
          </div>
        </section>
      )}
    </div>
  )
}
