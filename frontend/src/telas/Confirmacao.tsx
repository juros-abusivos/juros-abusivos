import { useState } from 'react'
import { NOME_MODALIDADE, type Contrato, type Modalidade } from '../api'
import { NumInput } from './NumInput'

const NOME_TARIFA: Record<string, string> = {
  cadastro: 'Tarifa de cadastro', avaliacao: 'Tarifa de avaliação do bem', registro: 'Registro do contrato',
  titulo_capitalizacao: 'Título de capitalização', assistencia: 'Assistência 24h',
}

interface Props {
  contrato: Contrato
  avisos: string[]
  aoConfirmar: (c: Contrato) => void
  aoVoltar: () => void
}

type CampoNum = 'valor_liberado' | 'valor_total_financiado' | 'valor_parcela' | 'numero_parcelas' | 'iof'
  | 'taxa_juros_am_declarada' | 'cet_am_declarado' | 'cet_aa_declarado'

const CAMPOS: { chave: CampoNum; rotulo: string; dica?: string }[] = [
  { chave: 'valor_liberado', rotulo: 'Valor que você recebeu (R$)', dica: 'Ou que foi pago à loja, no caso de veículo' },
  { chave: 'valor_total_financiado', rotulo: 'Valor total do crédito (R$)', dica: 'Inclui tarifas, seguro e IOF' },
  { chave: 'valor_parcela', rotulo: 'Valor da parcela (R$)' },
  { chave: 'numero_parcelas', rotulo: 'Número de parcelas' },
  { chave: 'iof', rotulo: 'IOF (R$)' },
  { chave: 'taxa_juros_am_declarada', rotulo: 'Taxa de juros declarada (% ao mês)' },
  { chave: 'cet_am_declarado', rotulo: 'CET declarado (% ao mês)' },
  { chave: 'cet_aa_declarado', rotulo: 'CET declarado (% ao ano)' },
]

/**
 * O usuário confere campo a campo o que a extração leu. Nada é analisado sem essa confirmação:
 * é o que protege o resultado de erro de OCR/LLM.
 */
export function Confirmacao({ contrato, avisos, aoConfirmar, aoVoltar }: Props) {
  const [c, setC] = useState<Contrato>(contrato)
  const set = <K extends keyof Contrato>(k: K, v: Contrato[K]) => setC(prev => ({ ...prev, [k]: v }))

  return (
    <section className="cartao">
      <h2>Confira o que lemos do contrato</h2>
      {avisos.length > 0 && <ul className="avisos">{avisos.map(a => <li key={a}>{a}</li>)}</ul>}

      <div className="grade">
        <label>Instituição
          <input value={c.instituicao.nome} onChange={e => set('instituicao', { ...c.instituicao, nome: e.target.value })} />
        </label>
        <label>Modalidade
          <select value={c.modalidade} onChange={e => set('modalidade', e.target.value as Modalidade)}>
            {Object.entries(NOME_MODALIDADE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
        </label>
        <label>Data de emissão
          <input type="date" value={c.data_emissao} onChange={e => set('data_emissao', e.target.value)} />
        </label>
        <label>1º vencimento
          <input type="date" value={c.primeiro_vencimento} onChange={e => set('primeiro_vencimento', e.target.value)} />
        </label>
        {CAMPOS.map(({ chave, rotulo, dica }) => (
          <label key={chave} title={dica}>{rotulo}
            <NumInput valor={c[chave]} aoMudar={v => set(chave, v as never)} />
          </label>
        ))}
      </div>

      <h3>Encargos</h3>
      <div className="grade">
        {Object.entries(c.tarifas).map(([k, v]) => (
          <label key={k}>{NOME_TARIFA[k] ?? k.replace(/_/g, ' ')} (R$)
            <NumInput valor={v} aoMudar={n => set('tarifas', { ...c.tarifas, [k]: n ?? 0 })} />
          </label>
        ))}
        {c.seguro && (
          <>
            <label>Seguro prestamista (R$)
              <NumInput valor={c.seguro.premio} aoMudar={n => set('seguro', { ...c.seguro!, premio: n ?? 0 })} />
            </label>
            <label className="check">
              <input type="checkbox" checked={c.seguro.termo_apartado} onChange={e => set('seguro', { ...c.seguro!, termo_apartado: e.target.checked })} />
              O seguro veio em termo separado, com opção de recusar
            </label>
          </>
        )}
        {c.veiculo && (
          <label>Laudo de avaliação do veículo
            <input value={c.veiculo.laudo_avaliacao ?? ''} placeholder="não encontrado"
              onChange={e => set('veiculo', { ...c.veiculo!, laudo_avaliacao: e.target.value || null })} />
          </label>
        )}
        <label>Sua renda mensal (R$)
          <NumInput valor={c.cliente.renda_mensal} aoMudar={n => set('cliente', { ...c.cliente, renda_mensal: n })} />
        </label>
      </div>

      <div className="acoes">
        <button className="secundario" onClick={aoVoltar}>Voltar</button>
        <button onClick={() => aoConfirmar(c)}>Está certo, analisar</button>
      </div>
    </section>
  )
}
