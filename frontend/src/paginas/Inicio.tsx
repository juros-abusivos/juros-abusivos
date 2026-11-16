import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api, NOME_MODALIDADE, type Modalidade, type TaxaMedia } from '../api'
import { NumInput } from '../componentes/NumInput'
import { mesExtenso, pct, vezes } from '../formato'

const MODALIDADES: Modalidade[] = [
  'credito_pessoal_nao_consignado',
  'aquisicao_veiculos',
  'consignado_inss',
  'consignado_clt',
  'consignado_servidor_publico',
]

const FERRAMENTAS = [
  { para: '/contrato', nome: 'Raio-X do contrato', desc: 'Envie a CCB, o financiamento ou o consignado. Recalculamos a taxa real e o custo total e comparamos com o mercado.' },
  { para: '/cartao', nome: 'Cartão sem armadilha', desc: 'Veja se os juros do rotativo já passaram do teto legal e qual é a forma mais barata de sair dele.' },
  { para: '/saidas', nome: 'Saídas fora da Justiça', desc: 'Portabilidade, Desenrola, plano de superendividamento e reclamação, com o documento pronto.' },
  { para: '/golpe', nome: 'É golpe?', desc: 'Recebeu oferta de "revisão de juros"? Cole a mensagem e veja os sinais de alerta.' },
  { para: '/mapa', nome: 'Mapa do Juro', desc: 'Quem cobra mais caro e quem é mais reclamado, por modalidade.' },
]

export function Inicio() {
  const [modalidade, setModalidade] = useState<Modalidade>('credito_pessoal_nao_consignado')
  const [taxa, setTaxa] = useState<number | null>(null)
  const [media, setMedia] = useState<TaxaMedia | null>(null)
  const [falhou, setFalhou] = useState(false)

  useEffect(() => {
    const hoje = new Date()
    let vivo = true
    api
      .media(modalidade, hoje.getFullYear(), hoje.getMonth() + 1)
      .then(m => vivo && (setMedia(m), setFalhou(false)))
      .catch(() => vivo && (setMedia(null), setFalhou(true)))
    return () => {
      vivo = false
    }
  }, [modalidade])

  const multiplo = taxa && media ? taxa / media.taxa_am : null
  const mesMedia = media ? `${media.ano}-${String(media.mes).padStart(2, '0')}` : null

  return (
    <>
      <section className="hero coluna" aria-labelledby="hero-titulo">
        <h1 id="hero-titulo">Quanto o seu banco cobra a mais?</h1>
        <p className="lead">Digite a taxa do seu contrato. A gente compara com a média que o Banco Central publica.</p>

        <div className="painel consulta">
          <div className="grade grade--2">
            <label>
              Tipo de crédito
              <select value={modalidade} onChange={e => setModalidade(e.target.value as Modalidade)}>
                {MODALIDADES.map(m => <option key={m} value={m}>{NOME_MODALIDADE[m]}</option>)}
              </select>
            </label>
            <label>
              Taxa de juros do contrato (% ao mês)
              <NumInput valor={taxa} aoMudar={setTaxa} placeholder="ex.: 3,89" />
            </label>
          </div>

          <div className="consulta__resposta" aria-live="polite">
            {falhou && <p className="apoio">Não conseguimos buscar a média agora. Confira se a API está rodando.</p>}
            {multiplo != null && media && (
              <>
                <p className={`consulta__numero ${multiplo >= 1.5 ? 'consulta__numero--alto' : multiplo <= 1 ? 'consulta__numero--ok' : ''}`}>
                  {vezes(multiplo)}
                </p>
                <p>
                  a média do Banco Central para {NOME_MODALIDADE[modalidade].toLowerCase()} ({pct(media.taxa_am)} ao mês
                  {mesMedia ? `, ${mesExtenso(mesMedia)}` : ''}).
                  {multiplo >= 1.5 && ' Vale olhar o contrato inteiro: tarifas e seguro embutidos encarecem ainda mais.'}
                  {multiplo < 1.5 && multiplo > 1 && ' Um pouco acima da média. Tarifas e seguro podem pesar mais do que a taxa.'}
                  {multiplo <= 1 && ' Na média ou abaixo. Mesmo assim, encargos embutidos podem aumentar o custo total.'}
                </p>
              </>
            )}
            {multiplo == null && !falhou && <p className="apoio">A taxa ao mês aparece no quadro-resumo do contrato, perto do CET.</p>}
          </div>

          <div className="acoes">
            <Link className="botao" to="/contrato">Analisar o contrato completo</Link>
          </div>
        </div>
      </section>

      <section className="secao" aria-labelledby="ferramentas-titulo">
        <h2 id="ferramentas-titulo">O que dá para fazer aqui</h2>
        <ul className="ferramentas">
          {FERRAMENTAS.map(f => (
            <li key={f.para}>
              <Link to={f.para}>
                <strong>{f.nome}</strong>
                <span>{f.desc}</span>
              </Link>
            </li>
          ))}
        </ul>
      </section>

      <section className="secao coluna">
        <h2>Por que isso existe</h2>
        <p>
          A dúvida mais comum contra bancos no Consumidor.gov.br é sobre cálculo de juros e saldo devedor. O contrato espalha a
          taxa, o CET, as tarifas e o seguro em várias páginas, e quase ninguém compara com o mercado.
        </p>
        <p className="apoio">Não somos escritório de advocacia, não indicamos advogado e não ganhamos comissão.</p>
      </section>
    </>
  )
}
