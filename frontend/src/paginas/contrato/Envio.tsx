import { useEffect, useState } from 'react'
import { useNavigate } from 'react-router'
import { api, type Contrato } from '../../api'
import { Carregando, Erro, Passos, useChamada, useLeituraPdf } from '../../componentes/comuns'
import { useEstado } from '../../estado'

// Data de referência do gabarito dos contratos sintéticos (parcelas vencidas até aqui contam como pagas).
const REF_SINTETICOS = '2026-11-10'

const VITRINE: { id: string; titulo: string; desc: string }[] = [
  { id: 'CTR-002', titulo: 'Carro usado em financeira', desc: 'Seguro embutido, avaliação sem laudo e CET maior que o declarado.' },
  { id: 'CTR-003', titulo: 'Consignado INSS', desc: 'Taxa acima do teto e parcela que passa da margem.' },
  { id: 'CTR-006', titulo: 'Empréstimo de alto risco', desc: 'Taxa 2,6 vezes a média e título de capitalização embutido.' },
  { id: 'CTR-001', titulo: 'Contrato sem problemas', desc: 'Para ver como fica quando está tudo certo.' },
]

export function EnvioContrato() {
  const navegar = useNavigate()
  const { atualizar } = useEstado()
  const { carregando, erro, rodar, setErro } = useChamada()
  const [exemplos, setExemplos] = useState<string[]>([])
  const ia = useLeituraPdf('do contrato')

  useEffect(() => {
    api.exemplos().then(setExemplos).catch(() => setExemplos([]))
  }, [])

  const seguir = (contrato: Contrato, avisos: string[], dataRef?: string) => {
    atualizar({ contrato: { contrato, avisos, dataRef } })
    navegar('/contrato/conferir')
  }

  const enviar = async (f: File) => {
    if (!ia.liberado) return
    if (f.type && f.type !== 'application/pdf') return setErro('Envie o contrato em PDF.')
    const r = await rodar(() => api.extrair(f))
    if (!r) return
    if (!r.contrato) return setErro(r.avisos.join('\n') || 'Não conseguimos ler o contrato. Tente outro arquivo.')
    seguir(r.contrato, r.avisos, /CTR-\d{3}/.test(f.name) ? REF_SINTETICOS : undefined)
  }

  const usarExemplo = async (id: string) => {
    const c = await rodar(() => api.exemplo(id))
    if (c) seguir(c, ['Contrato de exemplo, com dados fictícios.'], REF_SINTETICOS)
  }

  return (
    <div className="coluna">
      <Passos atual={0} nomes={['Envie', 'Confira', 'Entenda']} />
      <h1>Raio-X do contrato</h1>
      <p className="lead">
        {ia.demonstracao
          ? 'Escolha um contrato de exemplo. Você confere os valores e a gente recalcula o custo real.'
          : 'Envie o PDF do contrato. A gente lê os valores, você confere e a gente recalcula o custo real.'}
      </p>

      <Erro erro={erro} />
      {carregando && <Carregando texto={ia.demonstracao ? 'Carregando o exemplo…' : 'Lendo o contrato…'} />}

      {ia.aviso}
      <label className={`soltar${ia.liberado ? '' : ' soltar--bloqueado'}`}>
        <input type="file" accept="application/pdf" onChange={e => e.target.files?.[0] && enviar(e.target.files[0])} disabled={carregando || !ia.liberado} />
        <strong>Escolher o PDF do contrato</strong>
        <span className="apoio">Cédula de Crédito Bancário (CCB), financiamento ou consignado.</span>
      </label>

      <section className="secao">
        <h2>Ou use um contrato de exemplo</h2>
        <div className="opcoes">
          {VITRINE.map(v => (
            <button key={v.id} className="opcao" onClick={() => usarExemplo(v.id)} disabled={carregando}>
              <strong>{v.titulo}</strong>
              <span>{v.desc}</span>
            </button>
          ))}
        </div>
        {exemplos.length > 0 && (
          <label style={{ marginTop: 16, maxWidth: 360 }}>
            Todos os {exemplos.length} contratos de teste
            <select defaultValue="" onChange={e => e.target.value && usarExemplo(e.target.value)} disabled={carregando}>
              <option value="" disabled>Escolha um contrato</option>
              {exemplos.map(id => <option key={id} value={id}>{id}</option>)}
            </select>
          </label>
        )}
      </section>
    </div>
  )
}
