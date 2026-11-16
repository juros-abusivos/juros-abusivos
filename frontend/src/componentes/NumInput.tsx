import { useState } from 'react'

/** Campo numérico que aceita vírgula e permite digitar decimais (guarda o texto, publica o número). */
export function NumInput({ valor, aoMudar, placeholder }: { valor: number | null | undefined; aoMudar: (v: number | null) => void; placeholder?: string }) {
  const [texto, setTexto] = useState(valor == null ? '' : String(valor).replace('.', ','))
  return (
    <input
      inputMode="decimal"
      value={texto}
      placeholder={placeholder}
      onChange={e => {
        const t = e.target.value
        setTexto(t)
        if (t.trim() === '') return aoMudar(null)
        const n = Number(t.replace(/\./g, '').replace(',', '.'))
        if (!Number.isNaN(n)) aoMudar(n)
      }}
    />
  )
}
