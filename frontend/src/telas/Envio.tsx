import { useEffect, useState } from 'react'
import { api, type Contrato } from '../api'

interface Props {
  aoExtrair: (c: Contrato, avisos: string[], dataRef?: string) => void
  rodar: <T>(f: () => Promise<T>) => Promise<T | undefined>
}

// Data de referência do gabarito dos contratos sintéticos (parcelas vencidas até aqui contam como pagas).
const REF_SINTETICOS = '2026-11-10'
const VITRINE: Record<string, string> = {
  'CTR-001': 'Empréstimo pessoal limpo (controle)',
  'CTR-002': 'Carro usado: seguro embutido e CET escondido',
  'CTR-003': 'Consignado INSS acima do teto',
}

export function Envio({ aoExtrair, rodar }: Props) {
  const [exemplos, setExemplos] = useState<string[]>([])

  useEffect(() => {
    api.exemplos().then(setExemplos).catch(() => setExemplos([]))
  }, [])

  const enviar = async (f: File) => {
    const r = await rodar(() => api.extrair(f))
    if (!r) return
    if (!r.contrato) {
      alert(r.avisos.join('\n') || 'Não foi possível ler o contrato.')
      return
    }
    // Contrato sintético enviado como arquivo: usa a mesma data de referência do gabarito.
    aoExtrair(r.contrato, r.avisos, /CTR-\d{3}/.test(f.name) ? REF_SINTETICOS : undefined)
  }

  const usarExemplo = async (id: string) => {
    const c = await rodar(() => api.exemplo(id))
    if (c) aoExtrair(c, ['Contrato sintético de demonstração (dados fictícios).'], REF_SINTETICOS)
  }

  return (
    <section className="cartao">
      <h2>Envie seu contrato</h2>
      <p>PDF da Cédula de Crédito Bancário (CCB), do financiamento ou do consignado.</p>
      <label className="soltar">
        <input type="file" accept="application/pdf" onChange={e => e.target.files?.[0] && enviar(e.target.files[0])} />
        Clique para escolher o PDF
      </label>

      <h3>Ou experimente um contrato de exemplo</h3>
      <div className="exemplos">
        {Object.entries(VITRINE).map(([id, desc]) => (
          <button key={id} onClick={() => usarExemplo(id)} className="vitrine">
            <strong>{id}</strong>
            <span>{desc}</span>
          </button>
        ))}
      </div>
      {exemplos.length > 0 && (
        <select defaultValue="" onChange={e => e.target.value && usarExemplo(e.target.value)}>
          <option value="" disabled>Outros {exemplos.length} contratos sintéticos…</option>
          {exemplos.map(id => <option key={id} value={id}>{id}</option>)}
        </select>
      )}
    </section>
  )
}
