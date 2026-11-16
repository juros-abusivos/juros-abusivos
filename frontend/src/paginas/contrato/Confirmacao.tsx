import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { api, NOME_MODALIDADE, type Contrato, type Modalidade } from '../../api'
import { Avisos, Carregando, Erro, Passos, useChamada } from '../../componentes/comuns'
import { NumInput } from '../../componentes/NumInput'
import { useEstado } from '../../estado'

type CampoNum = 'valor_liberado' | 'valor_total_financiado' | 'valor_parcela' | 'numero_parcelas' | 'iof'
  | 'taxa_juros_am_declarada' | 'cet_am_declarado' | 'cet_aa_declarado'

const CAMPOS: { chave: CampoNum; rotulo: string }[] = [
  { chave: 'valor_liberado', rotulo: 'Valor que você recebeu (R$)' },
  { chave: 'valor_total_financiado', rotulo: 'Valor total do crédito (R$)' },
  { chave: 'valor_parcela', rotulo: 'Valor da parcela (R$)' },
  { chave: 'numero_parcelas', rotulo: 'Número de parcelas' },
  { chave: 'iof', rotulo: 'IOF (R$)' },
  { chave: 'taxa_juros_am_declarada', rotulo: 'Taxa de juros declarada (% ao mês)' },
  { chave: 'cet_am_declarado', rotulo: 'CET declarado (% ao mês)' },
  { chave: 'cet_aa_declarado', rotulo: 'CET declarado (% ao ano)' },
]

const NOME_TARIFA: Record<string, string> = {
  cadastro: 'Tarifa de cadastro',
  avaliacao: 'Tarifa de avaliação do bem',
  registro: 'Registro do contrato',
  titulo_capitalizacao: 'Título de capitalização',
  assistencia: 'Assistência 24h',
}

/** O usuário confere campo a campo o que foi lido. Nada é analisado sem essa confirmação. */
export function ConfirmacaoContrato() {
  const { estado, atualizar } = useEstado()
  const navegar = useNavigate()
  const { carregando, erro, rodar } = useChamada()
  const [c, setC] = useState<Contrato | null>(estado.contrato?.contrato ?? null)

  if (!estado.contrato || !c)
    return (
      <div className="coluna">
        <h1>Nenhum contrato para conferir</h1>
        <p>Envie um contrato ou escolha um exemplo para começar.</p>
        <Link className="botao" to="/contrato">Enviar contrato</Link>
      </div>
    )

  const set = <K extends keyof Contrato>(k: K, v: Contrato[K]) => setC(prev => (prev ? { ...prev, [k]: v } : prev))
  const ref = estado.contrato.dataRef

  const analisar = async () => {
    const r = await rodar(async () => {
      const [analise, portabilidade] = await Promise.all([api.analisar(c, ref), api.portabilidade(c, ref).catch(() => null)])
      return { analise, portabilidade }
    })
    if (!r) return
    atualizar({ contrato: { ...estado.contrato!, contrato: c, analise: r.analise, portabilidade: r.portabilidade } })
    navegar('/contrato/resultado')
  }

  return (
    <div className="coluna">
      <Passos atual={1} nomes={['Envie', 'Confira', 'Entenda']} />
      <h1>Confira o que lemos</h1>
      <p className="lead">Corrija o que estiver diferente do contrato. O cálculo usa exatamente estes valores.</p>
      <Avisos avisos={estado.contrato.avisos} />

      <div className="painel">
        <h3>Contrato</h3>
        <div className="grade">
          <label>Instituição
            <input value={c.instituicao.nome} onChange={e => set('instituicao', { ...c.instituicao, nome: e.target.value })} />
          </label>
          <label>Tipo de crédito
            <select value={c.modalidade} onChange={e => set('modalidade', e.target.value as Modalidade)}>
              {Object.entries(NOME_MODALIDADE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
          </label>
          <label>Data de emissão
            <input type="date" value={c.data_emissao} onChange={e => set('data_emissao', e.target.value)} />
          </label>
          <label>Primeiro vencimento
            <input type="date" value={c.primeiro_vencimento} onChange={e => set('primeiro_vencimento', e.target.value)} />
          </label>
          {CAMPOS.map(({ chave, rotulo }) => (
            <label key={chave}>{rotulo}
              <NumInput valor={c[chave]} aoMudar={v => set(chave, v as never)} />
            </label>
          ))}
        </div>
      </div>

      <div className="painel">
        <h3>Tarifas, seguro e garantia</h3>
        <div className="grade">
          {Object.entries(c.tarifas).map(([k, v]) => (
            <label key={k}>{NOME_TARIFA[k] ?? k.replace(/_/g, ' ')} (R$)
              <NumInput valor={v} aoMudar={n => set('tarifas', { ...c.tarifas, [k]: n ?? 0 })} />
            </label>
          ))}
          {Object.keys(c.tarifas).length === 0 && <p className="apoio">Nenhuma tarifa encontrada no contrato.</p>}
          {c.seguro && (
            <label>Seguro prestamista (R$)
              <NumInput valor={c.seguro.premio} aoMudar={n => set('seguro', { ...c.seguro!, premio: n ?? 0 })} />
            </label>
          )}
          {c.veiculo && (
            <label>Número do laudo de avaliação
              <input value={c.veiculo.laudo_avaliacao ?? ''} placeholder="não encontrado"
                onChange={e => set('veiculo', { ...c.veiculo!, laudo_avaliacao: e.target.value || null })} />
            </label>
          )}
        </div>
        {c.seguro && (
          <label className="marcar" style={{ marginTop: 16 }}>
            <input type="checkbox" checked={c.seguro.termo_apartado} onChange={e => set('seguro', { ...c.seguro!, termo_apartado: e.target.checked })} />
            O seguro veio num termo separado, com a opção de recusar
          </label>
        )}
        {c.capitalizacao_mensal_pactuada != null && (
          <label className="marcar" style={{ marginTop: 12 }}>
            <input type="checkbox" checked={c.capitalizacao_mensal_pactuada} onChange={e => set('capitalizacao_mensal_pactuada', e.target.checked)} />
            O contrato diz que os juros são capitalizados mensalmente
          </label>
        )}
      </div>

      <div className="painel">
        <h3>Sobre você</h3>
        <p className="apoio">Usado só para calcular quanto da renda vai para a parcela.</p>
        <div className="grade">
          <label>Renda mensal (R$)
            <NumInput valor={c.cliente.renda_mensal} aoMudar={n => set('cliente', { ...c.cliente, renda_mensal: n })} />
          </label>
          {c.modalidade.startsWith('consignado') && (
            <label>Outros consignados já descontados (R$/mês)
              <NumInput valor={c.cliente.parcelas_consignadas_existentes} aoMudar={n => set('cliente', { ...c.cliente, parcelas_consignadas_existentes: n })} />
            </label>
          )}
        </div>
      </div>

      <Erro erro={erro} />
      {carregando && <Carregando texto="Recalculando o contrato…" />}
      <div className="acoes acoes--fim">
        <Link className="botao botao--secundario" to="/contrato">Voltar</Link>
        <button onClick={analisar} disabled={carregando}>Está certo, analisar</button>
      </div>
    </div>
  )
}
