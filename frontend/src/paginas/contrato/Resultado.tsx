import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api, NOME_MODALIDADE, type TaxaInstituicao } from '../../api'
import { ListaSinais, Passos } from '../../componentes/comuns'
import { ComposicaoTotal, FaixaBancos, ParcelaVsMedia } from '../../componentes/graficos'
import { useEstado } from '../../estado'
import { brl, mesExtenso, pct, vezes } from '../../formato'

export function ResultadoContrato() {
  const { estado } = useEstado()
  const [ranking, setRanking] = useState<TaxaInstituicao[]>([])
  const atual = estado.contrato

  const c = atual?.contrato
  useEffect(() => {
    if (!c) return
    const [a, m] = c.data_emissao.split('-').map(Number)
    api.ranking(c.modalidade, a, m).then(setRanking).catch(() => setRanking([]))
  }, [c])

  if (!atual?.analise || !c)
    return (
      <div className="coluna">
        <h1>Nenhuma análise ainda</h1>
        <p>Envie um contrato para ver o raio-X.</p>
        <Link className="botao" to="/contrato">Analisar meu contrato</Link>
      </div>
    )

  const { calculo: calc, mercado: m, sinais } = atual.analise
  const portab = atual.portabilidade
  const acima = m?.pago_acima_da_media_total_previsto ?? 0
  const caro = m != null && acima > 0
  const multiplo = m?.multiplo_da_media ?? 1
  const total = calc.total_pago_previsto

  return (
    <div className="coluna">
      <Passos atual={2} nomes={['Envie', 'Confira', 'Entenda']} />

      <section className="recibo" aria-labelledby="recibo-titulo">
        <p className="recibo__origem">
          {NOME_MODALIDADE[c.modalidade]} com {c.instituicao.nome}, {c.numero_parcelas} parcelas de {brl(c.valor_parcela)}
        </p>
        <div className="recibo__linha">
          <div>
            <h1 id="recibo-titulo" className={`recibo__valor ${caro ? '' : 'recibo__valor--saida'}`}>
              {caro ? brl(acima) : pct(calc.taxa_efetiva_am)}
            </h1>
            <p className="recibo__frase">
              {caro ? (
                <>
                  é quanto você vai pagar <strong>acima da média do mercado</strong> até o fim do contrato.
                  {m!.pago_acima_da_media_ate_ref > 0 && <> Até agora, {brl(m!.pago_acima_da_media_ate_ref)} já foram pagos a mais.</>}
                </>
              ) : (
                <>ao mês é a sua taxa real, {m ? 'na média do mercado ou abaixo dela' : 'recalculada a partir do contrato'}.</>
              )}
            </p>
          </div>
          {m && (
            <p className={`carimbo ${multiplo >= 1.5 ? '' : multiplo > 1 ? 'carimbo--neutro' : 'carimbo--saida'}`} aria-label={`${vezes(multiplo)} a média`}>
              {vezes(multiplo)}
              <small>a média do BC</small>
            </p>
          )}
        </div>
      </section>

      {m && (
        <section className="secao">
          <h2>Sua parcela × parcela na média</h2>
          <ParcelaVsMedia sua={c.valor_parcela} media={m.parcela_se_fosse_media} mes={mesExtenso(m.mes)} />
        </section>
      )}

      {m && (
        <section className="secao">
          <h2>Para onde vão os {brl(total)}</h2>
          <p>
            Você recebeu {brl(c.valor_liberado)} e vai devolver {brl(total)}. Com a taxa média de {mesExtenso(m.mes)} ({pct(m.media_am)} ao
            mês), a parcela seria de {brl(m.parcela_se_fosse_media)}.
          </p>
          <ComposicaoTotal recebido={c.valor_liberado} custoMedia={Math.max(0, m.parcela_se_fosse_media * c.numero_parcelas - c.valor_liberado)} acima={Math.max(0, acima)} />
        </section>
      )}

      {ranking.length > 0 && (
        <section className="secao">
          <h2>Seu contrato entre as instituições</h2>
          {m?.posicao && (
            <p>
              Sua taxa está entre as {Math.max(1, Math.round(m.posicao.percentil_mais_caras))}% mais caras das {m.posicao.instituicoes_comparadas} instituições
              comparadas.
            </p>
          )}
          <FaixaBancos taxas={ranking.map(r => ({ nome: r.instituicao, taxa: r.taxa_am }))} sua={calc.taxa_efetiva_am} media={m?.media_am} periodo={ranking[0].periodo} />
        </section>
      )}

      <section className="secao">
        <h2>O custo real</h2>
        <dl className="numeros">
          <div><dt>Taxa real</dt><dd>{pct(calc.taxa_efetiva_am)} ao mês<small>{pct(calc.taxa_efetiva_aa)} ao ano</small></dd></div>
          <div>
            <dt>Custo total (CET)</dt>
            <dd>{pct(calc.cet_real_aa)} ao ano<small>{c.cet_aa_declarado != null ? `o contrato diz ${pct(c.cet_aa_declarado)}` : 'não declarado no contrato'}</small></dd>
          </div>
          <div><dt>IOF</dt><dd>{brl(calc.iof_cobrado)}<small>pela regra, {brl(calc.iof_correto)}</small></dd></div>
          {calc.comprometimento_renda_pct != null && (
            <div><dt>Da sua renda</dt><dd>{pct(calc.comprometimento_renda_pct, 0)}<small>vai para {c.modalidade.startsWith('consignado') ? 'consignados' : 'esta parcela'}</small></dd></div>
          )}
        </dl>
      </section>

      <section className="secao">
        <h2>Pontos de atenção</h2>
        <ListaSinais sinais={sinais} />
      </section>

      <section className="secao">
        <h2>Como pagar menos</h2>
        {portab && portab.ofertas.length > 0 ? (
          <>
            <p>
              O saldo devedor hoje é de cerca de {brl(portab.saldo_devedor)}, em {portab.parcelas_restantes} parcelas. Levando esse saldo para uma
              instituição mais barata, a economia pode chegar a <strong>{brl(portab.ofertas[0].economia_total)}</strong>.
            </p>
            <div className="tabela-rolagem">
              <table>
                <thead><tr><th>Instituição</th><th className="num">Taxa</th><th className="num">Nova parcela</th><th className="num">Economia total</th></tr></thead>
                <tbody>
                  {portab.ofertas.map((o, i) => (
                    <tr key={o.instituicao} className={i === 0 ? 'destaque' : undefined}>
                      <td>{o.instituicao}</td><td className="num">{pct(o.taxa_am)} a.m.</td><td className="num">{brl(o.nova_parcela)}</td><td className="num">{brl(o.economia_total)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <small>Simulação. A portabilidade é pedida no banco de destino, que faz a própria análise de crédito. Nada foi enviado.</small>
          </>
        ) : portab ? (
          <p>Não encontramos instituição com taxa menor para a portabilidade deste contrato.</p>
        ) : (
          <p>Não conseguimos simular a portabilidade agora. Volte em "Corrigir algum valor" e analise de novo.</p>
        )}
        <div className="acoes">
          {sinais.length > 0 && <Link className="botao" to="/documento?tipo=reclamacao_consumidor_gov">Montar reclamação para o Consumidor.gov.br</Link>}
          <Link className="botao botao--secundario" to="/saidas">Ver outras saídas</Link>
        </div>
      </section>

      <p className="apoio">{atual.analise.aviso}</p>
      {m && <small>Fonte da média: {m.fonte}</small>}
      <div className="acoes">
        <Link className="botao botao--secundario" to="/contrato/conferir">Corrigir algum valor</Link>
        <Link className="botao botao--secundario" to="/contrato">Analisar outro contrato</Link>
      </div>
    </div>
  )
}
