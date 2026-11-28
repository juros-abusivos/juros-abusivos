import { useState } from 'react'
import { Link } from 'react-router'
import { api, NOME_MODALIDADE, type Modalidade, type ResultadoElegibilidade } from '../api'
import { Carregando, Erro, useChamada } from '../componentes/comuns'
import { NumInput } from '../componentes/NumInput'
import { useEstado } from '../estado'
import { brl, hojeIso } from '../formato'

const MODALIDADES_DESENROLA: Modalidade[] = ['cartao_rotativo', 'cartao_parcelado', 'cheque_especial', 'credito_pessoal_nao_consignado', 'aquisicao_veiculos', 'consignado_inss']

export function Saidas() {
  const { estado } = useEstado()
  const portab = estado.contrato?.portabilidade
  const { carregando, erro, rodar } = useChamada()
  const [modalidade, setModalidade] = useState<Modalidade>('cartao_rotativo')
  const [dataContratacao, setDataContratacao] = useState('2025-10-01')
  const [atraso, setAtraso] = useState<number | null>(120)
  const [renda, setRenda] = useState<number | null>(3000)
  const [resultado, setResultado] = useState<ResultadoElegibilidade | null>(null)

  const verificar = async () => {
    const r = await rodar(() => api.desenrola({ modalidade, data_contratacao: dataContratacao, dias_em_atraso: atraso ?? 0 }, renda ?? 0, hojeIso()))
    if (r) setResultado(r)
  }

  return (
    <div className="coluna">
      <h1>A saída mais barata quase nunca é um processo</h1>
      <p className="lead">Antes de pensar em ação judicial, veja as saídas que custam menos e não exigem advogado.</p>

      <section className="secao" aria-labelledby="s-portab">
        <h2 id="s-portab">Levar a dívida para um banco mais barato</h2>
        <p>
          A portabilidade transfere o saldo devedor para outra instituição com taxa menor. O banco atual não pode recusar, mas pode fazer uma
          contraproposta.
        </p>
        {portab && portab.ofertas.length > 0 ? (
          <p className="painel">
            No contrato que você analisou, a portabilidade economizaria até <strong>{brl(portab.ofertas[0].economia_total)}</strong> ({portab.ofertas[0].instituicao}).{' '}
            <Link to="/contrato/resultado">Ver a simulação</Link>
          </p>
        ) : (
          <Link className="botao botao--secundario" to="/contrato">Simular com o meu contrato</Link>
        )}
      </section>

      <section className="secao" aria-labelledby="s-desenrola">
        <h2 id="s-desenrola">Desenrola</h2>
        <p>
          <strong>Desenrola 2.0: encerrado.</strong> A adesão terminou em 31/08/2026, quando a medida provisória perdeu a validade. Abaixo você
          ainda pode ver se a sua dívida se encaixava nas regras.
        </p>
        <p>
          <strong>Desenrola 3.0: ainda sem inscrição para o consumidor.</strong> Criado em 25/09/2026 (MP 1.393), vale para dívidas de menos de
          R$ 10 mil que naquela data tinham mais de 720 e menos de 1.645 dias de atraso. Primeiro o governo compra as dívidas dos credores; a renegociação com as pessoas está prevista
          para fevereiro de 2027 e depende do Congresso. Desconfie de quem cobrar para inscrever você.{' '}
          <a href="https://www12.senado.leg.br/noticias/materias/2026/09/28/desenrola-brasil-3-0-ja-esta-em-vigor-veja-como-funciona" target="_blank" rel="noreferrer">
            Como funciona (Senado)
          </a>
        </p>
        <div className="painel">
          <div className="grade">
            <label>Tipo de dívida
              <select value={modalidade} onChange={e => setModalidade(e.target.value as Modalidade)}>
                {MODALIDADES_DESENROLA.map(m => <option key={m} value={m}>{NOME_MODALIDADE[m]}</option>)}
              </select>
            </label>
            <label>Quando foi contratada
              <input type="date" value={dataContratacao} onChange={e => setDataContratacao(e.target.value)} />
            </label>
            <label>Dias em atraso
              <NumInput valor={atraso} aoMudar={setAtraso} />
            </label>
            <label>Renda mensal (R$)
              <NumInput valor={renda} aoMudar={setRenda} />
            </label>
          </div>
          <div className="acoes"><button onClick={verificar} disabled={carregando}>Verificar</button></div>
          <Erro erro={erro} />
          {carregando && <Carregando texto="Verificando…" />}
          {resultado && (
            <div aria-live="polite" style={{ marginTop: 16 }}>
              {resultado.elegivel ? (
                <p><strong>A dívida se encaixa nas regras do Desenrola 2.0.</strong> Procure o credor ou a plataforma oficial do Desenrola para ver a oferta.</p>
              ) : (
                <>
                  <p><strong>Esta dívida não pode entrar no Desenrola 2.0:</strong></p>
                  <ul>{resultado.motivos.map(m => <li key={m}>{m}</li>)}</ul>
                </>
              )}
            </div>
          )}
        </div>
      </section>

      <section className="secao" aria-labelledby="s-super">
        <h2 id="s-super">Quando as dívidas não cabem mais na renda</h2>
        <p>
          A Lei do Superendividamento (14.181/2021) permite juntar todas as dívidas numa audiência só, no Procon ou na Defensoria, com um plano
          de até 5 anos que preserva o mínimo para viver.
        </p>
        <Link className="botao" to="/saidas/superendividamento">Montar meu plano</Link>
      </section>

      <section className="secao" aria-labelledby="s-recl">
        <h2 id="s-recl">Reclamar, na ordem certa</h2>
        <ol>
          <li><strong>SAC do banco.</strong> Anote o protocolo.</li>
          <li><strong>Ouvidoria do banco</strong>, se o SAC não resolver em 5 dias úteis.</li>
          <li><strong>Consumidor.gov.br</strong> ou <strong>Banco Central</strong> (telefone 145), com os protocolos anteriores.</li>
        </ol>
        <p className="apoio">Depois de analisar um contrato ou um cartão, a gente monta o texto de cada reclamação para você.</p>
      </section>

      <p className="apoio">
        Recebeu oferta para "revisar os juros" pagando antes? <Link to="/golpe">Confira se é golpe</Link>.
      </p>
    </div>
  )
}
