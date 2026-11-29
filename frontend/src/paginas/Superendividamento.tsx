import { useState } from 'react'
import { Link } from 'react-router'
import { api, NOME_MODALIDADE, type DividaPlano, type Modalidade } from '../api'
import { Carregando, Erro, useChamada } from '../componentes/comuns'
import { NumInput } from '../componentes/NumInput'
import { useEstado } from '../estado'
import { brl, pct } from '../formato'

const EXEMPLO: DividaPlano[] = [
  { credor: 'Banco Fictício Alfa', modalidade: 'cartao_rotativo', saldo: 6800, parcela_atual: 1020 },
  { credor: 'Financeira Fictícia Delta', modalidade: 'credito_pessoal_nao_consignado', saldo: 9400, parcela_atual: 880 },
  { credor: 'Banco Fictício Beta', modalidade: 'cheque_especial', saldo: 2100, parcela_atual: 420 },
  { credor: 'Banco Digital Fictício Zeta', modalidade: 'consignado_clt', saldo: 7300, parcela_atual: 610 },
]

const MODALIDADES = Object.keys(NOME_MODALIDADE) as Modalidade[]

/** Textos oficiais que sustentam o plano. Conferidos em 29/11/2026 (docs/DEBITO-TECNICO.md, DT-04). */
const BASES_LEGAIS = [
  {
    titulo: 'Lei 14.181/2021 (Lei do Superendividamento)',
    url: 'https://www.planalto.gov.br/ccivil_03/_ato2019-2022/2021/lei/l14181.htm',
    resumo:
      'Incluiu no Código de Defesa do Consumidor os artigos 104-A a 104-C: audiência com todos os credores, plano de até 5 anos que preserva o mínimo existencial (art. 104-A), plano imposto pelo juiz se não houver acordo (art. 104-B) e conciliação nos órgãos de defesa do consumidor, como o Procon (art. 104-C). Dívidas com garantia real, financiamento imobiliário e crédito rural ficam de fora (art. 104-A, § 1º).',
  },
  {
    titulo: 'Decreto 11.150/2022 (mínimo existencial)',
    url: 'https://www.planalto.gov.br/ccivil_03/_ato2019-2022/2022/decreto/D11150.htm',
    resumo:
      'Define o mínimo existencial e as dívidas que não entram na conta dele, e diz que a repactuação mantém as garantias e a forma de pagamento contratadas (art. 6º).',
  },
  {
    titulo: 'Decreto 11.567/2023',
    url: 'https://www.planalto.gov.br/ccivil_03/_ato2023-2026/2023/decreto/D11567.htm',
    resumo: 'Fixou o mínimo existencial em R$ 600 por mês. O valor é questionado no STF (ADPFs 1005, 1006 e 1097).',
  },
  {
    titulo: 'Registrato do Banco Central',
    url: 'https://www.bcb.gov.br/cidadaniafinanceira/registrato',
    resumo: 'Relatório grátis com todas as suas dívidas com bancos e financeiras (Empréstimos e Financiamentos, SCR). Entre com a conta gov.br.',
  },
]

function BaseLegal() {
  return (
    <details className="painel" style={{ marginTop: 24 }}>
      <summary><strong>Base legal</strong>: o que a lei garante e onde ler</summary>
      <ul style={{ marginTop: 12 }}>
        {BASES_LEGAIS.map(b => (
          <li key={b.url} style={{ marginBottom: 10 }}>
            <a href={b.url} target="_blank" rel="noopener noreferrer">{b.titulo}</a>
            <br />
            <span className="apoio">{b.resumo}</span>
          </li>
        ))}
      </ul>
      <p className="apoio" style={{ margin: 0 }}>
        Ler que o financiamento de veículo fica fora do plano é interpretação: a lei exclui as dívidas com garantia real, e o carro financiado fica
        alienado ao banco até a quitação.
      </p>
    </details>
  )
}

export function Superendividamento() {
  const { estado, atualizar } = useEstado()
  const { carregando, erro, rodar } = useChamada()
  const [renda, setRenda] = useState<number | null>(3800)
  const [despesas, setDespesas] = useState<number | null>(2350)
  const [dividas, setDividas] = useState<DividaPlano[]>(EXEMPLO)
  const plano = estado.plano

  const mudar = (i: number, d: Partial<DividaPlano>) => setDividas(ds => ds.map((x, k) => (k === i ? { ...x, ...d } : x)))

  const montar = async () => {
    const p = await rodar(() => api.montarPlano({ renda_mensal: renda ?? 0, despesas_essenciais: despesas ?? 0, dividas: dividas.filter(d => d.saldo > 0) }))
    if (p) atualizar({ plano: p })
  }

  return (
    <div className="coluna">
      <h1>Plano de superendividamento</h1>
      <p className="lead">
        Liste a renda, as despesas essenciais e cada dívida. A gente monta a proposta de pagamento para levar ao Procon ou à Defensoria.
      </p>

      <div className="painel">
        <h3>Renda e despesas</h3>
        <div className="grade">
          <label>Renda mensal líquida (R$)<NumInput valor={renda} aoMudar={setRenda} /></label>
          <label>Despesas essenciais por mês (R$)<NumInput valor={despesas} aoMudar={setDespesas} /></label>
        </div>
        <small>Despesas essenciais: aluguel, contas de casa, alimentação, saúde, transporte e escola.</small>
      </div>

      <div className="painel">
        <h3>Dívidas</h3>
        <div className="tabela-rolagem">
          <table>
            <thead><tr><th>Credor</th><th>Tipo</th><th className="num">Saldo (R$)</th><th className="num">Parcela hoje (R$)</th><th><span className="visualmente-oculto">Remover</span></th></tr></thead>
            <tbody>
              {dividas.map((d, i) => (
                <tr key={i}>
                  <td><input aria-label="Credor" value={d.credor} onChange={e => mudar(i, { credor: e.target.value })} /></td>
                  <td>
                    <select aria-label="Tipo" value={d.modalidade} onChange={e => mudar(i, { modalidade: e.target.value as Modalidade })}>
                      {MODALIDADES.map(m => <option key={m} value={m}>{NOME_MODALIDADE[m]}</option>)}
                    </select>
                  </td>
                  <td><NumInput valor={d.saldo} aoMudar={v => mudar(i, { saldo: v ?? 0 })} /></td>
                  <td><NumInput valor={d.parcela_atual} aoMudar={v => mudar(i, { parcela_atual: v ?? 0 })} /></td>
                  <td><button className="secundario" onClick={() => setDividas(ds => ds.filter((_, k) => k !== i))} aria-label={`Remover ${d.credor}`}>Remover</button></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className="acoes">
          <button className="secundario" onClick={() => setDividas(ds => [...ds, { credor: '', modalidade: 'credito_pessoal_nao_consignado', saldo: 0, parcela_atual: 0 }])}>Adicionar dívida</button>
          <button onClick={montar} disabled={carregando || dividas.length === 0}>Montar o plano</button>
        </div>
        <small>Para ver todas as suas dívidas, baixe o Registrato no site do Banco Central (grátis, pelo gov.br).</small>
      </div>

      <Erro erro={erro} />
      {carregando && <Carregando texto="Montando o plano…" />}

      {plano && (
        <section className="secao" aria-live="polite">
          <section className="recibo">
            <p className="recibo__origem">Renda de {brl(plano.renda_mensal)}, despesas essenciais de {brl(plano.despesas_essenciais)}</p>
            <div className="recibo__linha">
              <div>
                <h2 className={`recibo__valor ${plano.viavel ? 'recibo__valor--saida' : ''}`}>{brl(plano.disponivel_mensal)}</h2>
                <p className="recibo__frase">por mês para todas as dívidas, em {plano.prazo_meses} meses. Hoje as parcelas somam {brl(plano.parcelas_atuais_total)}.</p>
              </div>
              <p className={`carimbo ${plano.comprometimento_atual_pct >= 30 ? '' : 'carimbo--neutro'}`}>
                {pct(plano.comprometimento_atual_pct, 0)}<small>da renda vai para dívidas hoje</small>
              </p>
            </div>
          </section>
          <div className="tabela-rolagem">
            <table>
              <thead><tr><th>Credor</th><th className="num">Saldo</th><th className="num">Parcela hoje</th><th className="num">Parcela proposta</th></tr></thead>
              <tbody>
                {plano.propostas.map(p => (
                  <tr key={p.credor}><td>{p.credor}<br /><small>{NOME_MODALIDADE[p.modalidade]}</small></td><td className="num">{brl(p.saldo)}</td><td className="num">{brl(p.parcela_atual)}</td><td className="num">{brl(p.parcela_proposta)}{p.fora_do_plano && <><br /><small>fora do plano (garantia real)</small></>}</td></tr>
                ))}
              </tbody>
            </table>
          </div>
          {plano.observacoes.map(o => <p key={o} className="apoio">{o}</p>)}
          <small>Mínimo existencial preservado: {brl(plano.minimo_existencial)} (Decreto 11.150/2022, art. 3º, com a redação do Decreto 11.567/2023).</small>
          <div className="acoes">
            <Link className="botao" to="/documento?tipo=plano_superendividamento">Gerar o documento do plano</Link>
          </div>
          <BaseLegal />
        </section>
      )}
      {!plano && (
        <section className="secao">
          <BaseLegal />
        </section>
      )}
    </div>
  )
}
