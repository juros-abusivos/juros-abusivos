import { Link } from 'react-router'
import { ListaSinais, Passos, Simulado } from '../componentes/comuns'
import { BarrasCusto, ColunasFaturas } from '../componentes/graficos'
import { useEstado } from '../estado'
import { brl, mesExtenso, pct } from '../formato'

export function ResultadoCartao() {
  const { estado } = useEstado()
  const atual = estado.cartao
  const a = atual?.analise

  if (!atual || !a)
    return (
      <div className="coluna">
        <h1>Nenhuma análise de cartão ainda</h1>
        <p>Envie as faturas ou use um exemplo.</p>
        <Link className="botao" to="/cartao">Analisar meu cartão</Link>
      </div>
    )

  const { teto, vulnerabilidade: v, referencia, saidas } = a
  const melhor = saidas.find(s => s.recomendada)
  const fs = [...atual.faturas].sort((x, y) => x.mes.localeCompare(y.mes))
  const meses = new Set(v.meses_com_credito_caro)

  return (
    <div className="coluna">
      <Passos atual={2} nomes={['Envie as faturas', 'Confira', 'Entenda']} />
      <Simulado simulado={a.simulado} />

      <section className="recibo" aria-labelledby="recibo-titulo">
        <p className="recibo__origem">Cartão {a.emissor}, {fs.length} faturas de {mesExtenso(fs[0].mes)} a {mesExtenso(fs[fs.length - 1].mes)}</p>
        <div className="recibo__linha">
          <div>
            {teto.ultrapassou ? (
              <>
                <h1 id="recibo-titulo" className="recibo__valor">{brl(teto.excedente)}</h1>
                <p className="recibo__frase">foram cobrados <strong>acima do teto legal</strong> de juros do rotativo. Você pode contestar esse valor.</p>
              </>
            ) : melhor && melhor.economia > 0 ? (
              <>
                <h1 id="recibo-titulo" className="recibo__valor recibo__valor--saida">{brl(melhor.economia)}</h1>
                <p className="recibo__frase">é quanto você economiza trocando o {referencia?.codigo === 'continuar_parcelamento' ? 'parcelamento' : 'rotativo'} por <strong>{melhor.nome.toLowerCase()}</strong>.</p>
              </>
            ) : (
              <>
                <h1 id="recibo-titulo" className="recibo__valor recibo__valor--saida">Sem dívida cara</h1>
                <p className="recibo__frase">Nenhum saldo no rotativo ou no parcelamento nas faturas enviadas.</p>
              </>
            )}
          </div>
          {teto.ultrapassou ? (
            <p className="carimbo">Acima do teto<small>Lei 14.690/2023</small></p>
          ) : v.padrao ? (
            <p className="carimbo carimbo--neutro">{v.faturas_com_credito_caro} de {v.janela} faturas<small>com crédito caro</small></p>
          ) : null}
        </div>
      </section>

      <section className="secao">
        <h2>Quanto foi para o rotativo a cada mês</h2>
        <p>
          {v.padrao
            ? `Em ${v.faturas_com_credito_caro} das últimas ${v.janela} faturas você usou rotativo ou parcelamento. A partir de 31/03/2027, isso obriga o banco a te oferecer só renegociação, portabilidade ou crédito mais barato.`
            : `Você usou crédito caro em ${v.faturas_com_credito_caro} das últimas ${v.janela} faturas.`}
        </p>
        <ColunasFaturas meses={fs.map(f => ({ mes: f.mes, valor: f.saldo_rotativo, caro: meses.has(f.mes) }))} />
      </section>

      {teto.valor_original > 0 && (
        <section className="secao">
          <h2>O teto de 100%</h2>
          <p>
            Os juros e encargos do rotativo não podem passar do valor que entrou nele. Desde {teto.desde_mes ? mesExtenso(teto.desde_mes) : '—'},
            entraram {brl(teto.valor_original)} e foram cobrados {brl(teto.encargos_cobrados)} de encargos.
          </p>
          <dl className="numeros">
            <div><dt>Valor original</dt><dd>{brl(teto.valor_original)}</dd></div>
            <div><dt>Encargos cobrados</dt><dd>{brl(teto.encargos_cobrados)}</dd></div>
            <div><dt>{teto.ultrapassou ? 'Acima do teto' : 'Ainda cabem até o teto'}</dt><dd>{brl(teto.ultrapassou ? teto.excedente : teto.limite - teto.encargos_cobrados)}</dd></div>
          </dl>
        </section>
      )}

      <section className="secao">
        <h2>Pontos de atenção</h2>
        <ListaSinais sinais={a.sinais} />
      </section>

      {referencia && saidas.length > 0 && (
        <section className="secao">
          <h2>Quanto custa sair de cada jeito</h2>
          <p>
            Para quitar o saldo de {brl(a.saldo_atual)} em {referencia.prazo_meses} meses. A linha tracejada é o que você pagaria se nada
            mudasse. {referencia.observacao}
          </p>
          {/* Sem saída que economize, não há recomendação (DT-02): a mensagem vem antes do gráfico, não depois. */}
          {!melhor && (
            <p className="painel">
              {teto.ultrapassou ? (
                <>
                  <strong>Trocar de dívida não compensa agora.</strong> Com o teto atingido, nenhum encargo novo pode ser cobrado: quitar o saldo
                  de {brl(a.saldo_atual)} sai mais barato que qualquer opção abaixo. O caminho é{' '}
                  <Link to="/documento?tipo=contestacao_cartao">contestar os {brl(teto.excedente)} cobrados a mais</Link> e pedir o
                  parcelamento do saldo sem juros.
                </>
              ) : (
                <><strong>Nenhuma das opções abaixo sai mais barata</strong> do que continuar como está.</>
              )}
            </p>
          )}
          <BarrasCusto
            barras={saidas.map(s => ({ nome: s.nome, valor: s.custo_total, destaque: s.recomendada, detalhe: `${pct(s.taxa_am)} a.m., ${s.prazo_meses}x de ${brl(s.parcela)}` }))}
            referencia={{ nome: referencia.nome, valor: referencia.custo_total }}
          />
          <div className="tabela-rolagem">
            <table>
              <thead><tr><th>Opção</th><th className="num">Taxa</th><th className="num">Parcela</th><th className="num">Total</th><th className="num">Diferença</th></tr></thead>
              <tbody>
                {saidas.map(s => (
                  <tr key={s.codigo} className={s.recomendada ? 'destaque' : undefined}>
                    <td>{s.nome}<br /><small>{s.observacao}</small></td>
                    <td className="num">{pct(s.taxa_am)}</td>
                    <td className="num">{s.prazo_meses}x {brl(s.parcela)}</td>
                    <td className="num">{brl(s.custo_total)}</td>
                    <td className="num">{s.economia >= 0 ? `economiza ${brl(s.economia)}` : `custa ${brl(-s.economia)} a mais`}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      <div className="acoes">
        {teto.ultrapassou && <Link className="botao" to="/documento?tipo=contestacao_cartao">Montar a contestação</Link>}
        <Link className="botao botao--secundario" to="/saidas">Ver outras saídas</Link>
        <Link className="botao botao--secundario" to="/cartao">Analisar outras faturas</Link>
      </div>
    </div>
  )
}
