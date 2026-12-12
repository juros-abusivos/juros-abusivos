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

const REPOSITORIO = 'https://github.com/juros-abusivos/juros-abusivos'

const FERRAMENTAS = [
  { para: '/contrato', nome: 'Raio-X do contrato', desc: 'Confira a taxa real e o custo total do seu financiamento ou empréstimo.' },
  { para: '/contrato', nome: 'Pontos de atenção', desc: 'Veja quais tarifas, seguros e outras cobranças do contrato merecem uma revisão.' },
  { para: '/saidas', nome: 'Saídas fora da Justiça', desc: 'Conheça as opções para renegociar a dívida ou transferi-la para outro banco.' },
  { para: '/cartao', nome: 'Cartão de crédito', desc: 'Confira nas faturas se os juros do rotativo passaram do teto legal.' },
  { para: '/golpe', nome: 'É golpe?', desc: 'Recebeu oferta de "revisão de juros"? Cole a mensagem e veja os sinais de alerta.' },
  { para: '/saidas/superendividamento', nome: 'Superendividamento', desc: 'Monte um plano de pagamento que leve em conta sua renda e suas despesas essenciais.' },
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
        <p className="lead">
          Analise seu financiamento, empréstimo ou consignado. Compare os juros com a média do Banco Central e descubra, em reais, quanto você paga a mais.
        </p>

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
            {falhou && <p className="apoio">Não conseguimos buscar a média agora. Tente de novo em instantes.</p>}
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

      <section className="secao" aria-labelledby="passos-titulo">
        <h2 id="passos-titulo">Como funciona</h2>
        <ol className="inicio-passos">
          <li><strong>Envie</strong> Selecione seu contrato em PDF ou use um exemplo.</li>
          <li><strong>Confira</strong> Revise os valores que a inteligência artificial (IA) leu no contrato.</li>
          <li><strong>Entenda</strong> Veja o custo real, a comparação com o mercado e as alternativas disponíveis.</li>
        </ol>
        <p className="apoio">A IA só extrai os dados. Depois da sua conferência, o sistema faz os cálculos com código testado e dados oficiais do Banco Central.</p>
      </section>

      <section className="secao" aria-labelledby="ferramentas-titulo">
        <h2 id="ferramentas-titulo">O que dá para fazer aqui</h2>
        <ul className="ferramentas">
          {FERRAMENTAS.map(f => (
            <li key={f.nome}>
              <Link to={f.para}>
                <strong>{f.nome}</strong>
                <span>{f.desc}</span>
              </Link>
            </li>
          ))}
        </ul>
      </section>

      <section className="secao" aria-labelledby="testes-titulo">
        <h2 id="testes-titulo">Resultados dos nossos testes</h2>
        <p>Em 30/11/2026, avaliamos a ferramenta com contratos fictícios. Os resultados valem para essa base de teste e podem variar em contratos reais.</p>
        <ul className="indicadores">
          <li><strong>593 de 593</strong> campos lidos corretamente em 30 contratos</li>
          <li><strong>102 de 102</strong> campos lidos corretamente em 5 PDFs escaneados</li>
          <li><strong>28 de 28</strong> pontos de atenção identificados, sem falsos alarmes</li>
          <li><strong>498</strong> testes automatizados</li>
        </ul>
        <p>
          Consulte os relatórios de <a href={`${REPOSITORIO}/blob/main/docs/avaliacao-extracao.md`}>leitura de contratos</a>,{' '}
          <a href={`${REPOSITORIO}/blob/main/docs/avaliacao-escaneados.md`}>PDFs escaneados</a> e{' '}
          <a href={`${REPOSITORIO}/blob/main/docs/avaliacao.md`}>cálculos e pontos de atenção</a>.
        </p>
        <div className="acoes">
          <a className="botao botao--secundario" href="https://www.youtube.com/watch?v=yTHp99Fu7i4">Ver demonstração</a>
          <a className="botao botao--secundario" href={REPOSITORIO}>Ver código no GitHub</a>
        </div>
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
