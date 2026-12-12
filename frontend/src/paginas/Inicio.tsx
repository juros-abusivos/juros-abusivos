import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api, NOME_MODALIDADE, type Modalidade, type TaxaMedia } from '../api'
import { NumInput } from '../componentes/NumInput'
import { Perguntas } from '../componentes/Perguntas'
import { arquivoAvaliacao, fontes, repositorio } from '../fontes'
import { mesExtenso, pct, vezes } from '../formato'

const MODALIDADES: Modalidade[] = [
  'credito_pessoal_nao_consignado',
  'aquisicao_veiculos',
  'consignado_inss',
  'consignado_clt',
  'consignado_servidor_publico',
]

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
          Compare os juros do seu financiamento, empréstimo ou consignado com a média do Banco Central.
          Digite a taxa para uma consulta rápida ou analise o contrato completo para ver a diferença em reais.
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
        <p>A média do Banco Central é uma referência, não um teto legal. A análise oferece informação e cálculo, não orientação jurídica.</p>
        <Link to="/metodologia">Veja como calculamos a diferença em reais</Link>
      </section>

      <section className="secao painel privacidade-inicio" aria-labelledby="privacidade-titulo">
        <h2 id="privacidade-titulo">Sua privacidade importa</h2>
        <p>
          Só enviamos dados à IA externa com sua autorização. Antes do envio, tentamos ocultar dados pessoais no texto.
          Alguns dados podem continuar visíveis. <strong>Em PDFs escaneados, o arquivo inteiro pode ser enviado sem mascaramento.</strong>
        </p>
        <p>
          A Anthropic armazena dados nos Estados Unidos e pode processá-los em outros países.
          A retenção padrão é de até 30 dias, com exceções.
        </p>
        <p><Link to="/contrato">Use um exemplo sem enviar seu PDF</Link> ou consulte a <Link to="/privacidade">Política de Privacidade</Link>.</p>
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

      <section className="secao" aria-labelledby="contexto-titulo">
        <h2 id="contexto-titulo">Por que isso existe</h2>
        <div className="dado-consumidor">
          <strong>18,35%</strong>
          <div>
            <p>
              das reclamações sobre bancos, financeiras e administradoras de cartão no Consumidor.gov.br em 2025
              envolviam cálculo de juros ou saldo devedor. Foi o problema mais frequente nesse segmento.
            </p>
            <a href={fontes.boletim}>Ministério da Justiça e Segurança Pública · Boletim Consumidor.gov.br 2025 (PDF, p. 12)</a>
          </div>
        </div>
        <p>Juros, tarifas e seguros podem aparecer em páginas diferentes do contrato. Reunimos esses valores para você entender o custo do crédito e comparar alternativas.</p>
        <p className="apoio">Não somos escritório de advocacia, não indicamos advogado e não ganhamos comissão.</p>
      </section>

      <section className="secao" aria-labelledby="testes-titulo">
        <h2 id="testes-titulo">Resultados dos nossos testes</h2>
        <p>
          Em <time dateTime="2026-11">novembro de 2026</time>, avaliamos 30 contratos fictícios e versões escaneadas de cinco deles.
          Os resultados valem para essa base de teste e podem variar em contratos reais.
        </p>
        <ul className="indicadores">
          <li><strong>593 de 593</strong> campos lidos corretamente em 30 contratos</li>
          <li><strong>102 de 102</strong> campos lidos corretamente em 5 PDFs escaneados</li>
          <li><strong>28 de 28</strong> pontos de atenção identificados, sem falsos alarmes</li>
        </ul>
        <p>
          Consulte os relatórios de <a href={`${arquivoAvaliacao}/docs/avaliacao-extracao.md`}>leitura de contratos</a>,{' '}
          <a href={`${arquivoAvaliacao}/docs/avaliacao-escaneados.md`}>PDFs escaneados</a> e{' '}
          <a href={`${arquivoAvaliacao}/docs/avaliacao.md`}>cálculos e pontos de atenção</a>.
        </p>
        <p>
          <strong>Testes do código.</strong> A versão de novembro tinha 498 testes automatizados.
          Confira as <a href={`${repositorio}/actions/workflows/ci.yml`}>execuções mais recentes no GitHub Actions</a>.
        </p>
        <div className="acoes">
          <a className="botao botao--secundario" href="https://www.youtube.com/watch?v=yTHp99Fu7i4">Ver demonstração</a>
          <a className="botao botao--secundario" href={repositorio}>Ver código no GitHub</a>
        </div>
      </section>

      <Perguntas />
    </>
  )
}
