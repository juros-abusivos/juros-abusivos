import { brl, NOME_MODALIDADE, pct, vezes, type Contrato, type ResultadoAnalise, type SimulacaoPortabilidade } from '../api'

interface Props {
  contrato: Contrato
  analise: ResultadoAnalise
  portabilidade: SimulacaoPortabilidade | null
  aoRecomecar: () => void
}

export function Resultado({ contrato, analise, portabilidade, aoRecomecar }: Props) {
  const { calculo: calc, mercado: m, sinais } = analise
  const acima = m?.pago_acima_da_media_total_previsto ?? 0

  return (
    <>
      <section className="cartao destaque">
        <p className="rotulo">{NOME_MODALIDADE[contrato.modalidade]} · {contrato.instituicao.nome}</p>
        {m && acima > 0 ? (
          <>
            <h2>Você vai pagar <span className="valor">{brl(acima)}</span> acima da média do mercado</h2>
            <p>
              Sua taxa real é <strong>{pct(calc.taxa_efetiva_am)} ao mês</strong>, <strong>{vezes(m.multiplo_da_media)}</strong> a média
              do Banco Central para essa modalidade em {m.mes.slice(5)}/{m.mes.slice(0, 4)} ({pct(m.media_am)} ao mês).
              {m.pago_acima_da_media_ate_ref > 0 && <> Até hoje, já foram {brl(m.pago_acima_da_media_ate_ref)} a mais.</>}
            </p>
            {m.posicao && (
              <p>Entre {m.posicao.instituicoes_comparadas} instituições comparadas, sua taxa está entre as{' '}
                <strong>{Math.max(1, Math.round(m.posicao.percentil_mais_caras))}% mais caras</strong>
                {m.posicao.periodo.startsWith('MOCK') && <em> (ranking fictício de demonstração)</em>}.
              </p>
            )}
          </>
        ) : (
          <h2>Sua taxa ({pct(calc.taxa_efetiva_am)} a.m.) está {m ? `em ${vezes(m.multiplo_da_media)} a média do mercado` : 'calculada'}</h2>
        )}
      </section>

      <section className="cartao">
        <h3>O custo real</h3>
        <div className="numeros">
          <div><span>Taxa efetiva</span><strong>{pct(calc.taxa_efetiva_am)} a.m.</strong><small>{pct(calc.taxa_efetiva_aa)} a.a.</small></div>
          <div><span>CET real</span><strong>{pct(calc.cet_real_aa)} a.a.</strong>
            <small>{contrato.cet_aa_declarado != null ? `contrato diz ${pct(contrato.cet_aa_declarado)}` : ''}</small></div>
          <div><span>Total a pagar</span><strong>{brl(calc.total_pago_previsto)}</strong><small>recebeu {brl(contrato.valor_liberado)}</small></div>
          {m && <div><span>Parcela se fosse a média</span><strong>{brl(m.parcela_se_fosse_media)}</strong><small>hoje: {brl(contrato.valor_parcela)}</small></div>}
        </div>
      </section>

      <section className="cartao">
        <h3>Pontos de atenção {sinais.length === 0 && '— nenhum encontrado'}</h3>
        <ul className="sinais">
          {sinais.map(s => (
            <li key={s.codigo} className={`g-${s.gravidade}`}>
              <p>{s.explicacao}</p>
              <small>{s.base}</small>
            </li>
          ))}
        </ul>
      </section>

      {portabilidade && portabilidade.ofertas.length > 0 && (
        <section className="cartao">
          <h3>Saída mais barata: portabilidade</h3>
          <p>Saldo devedor estimado de {brl(portabilidade.saldo_devedor)} em {portabilidade.parcelas_restantes} parcelas.</p>
          <table>
            <thead><tr><th>Instituição</th><th>Taxa</th><th>Nova parcela</th><th>Economia total</th></tr></thead>
            <tbody>
              {portabilidade.ofertas.map(o => (
                <tr key={o.instituicao}><td>{o.instituicao}</td><td>{pct(o.taxa_am)} a.m.</td><td>{brl(o.nova_parcela)}</td><td>{brl(o.economia_total)}</td></tr>
              ))}
            </tbody>
          </table>
          {portabilidade.dados_mockados && <small>Simulação. A portabilidade real é pedida no banco de destino; nada foi enviado.</small>}
        </section>
      )}

      <p className="aviso">{analise.aviso}</p>
      <p className="fonte">Fonte da média: {m?.fonte ?? 'indisponível'}</p>
      <div className="acoes"><button onClick={aoRecomecar}>Analisar outro contrato</button></div>
    </>
  )
}
