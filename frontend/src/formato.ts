export const brl = (v: number) => v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' })

export const brlCurto = (v: number) =>
  Math.abs(v) >= 1000
    ? `R$ ${(v / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} mil`
    : brl(v)

export const pct = (v: number, casas = 2) =>
  `${v.toLocaleString('pt-BR', { minimumFractionDigits: casas, maximumFractionDigits: casas })}%`

export const vezes = (v: number) => `${v.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 })} vezes`

const MESES = ['janeiro', 'fevereiro', 'março', 'abril', 'maio', 'junho', 'julho', 'agosto', 'setembro', 'outubro', 'novembro', 'dezembro']

/** "2026-08" → "agosto de 2026" */
export const mesExtenso = (aaaamm: string) => {
  const [a, m] = aaaamm.split('-').map(Number)
  return `${MESES[m - 1]} de ${a}`
}

/** "2026-08" → "ago/26" */
export const mesCurto = (aaaamm: string) => {
  const [a, m] = aaaamm.split('-').map(Number)
  return `${MESES[m - 1].slice(0, 3)}/${String(a).slice(2)}`
}

export const data = (iso: string) => {
  const [a, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${a}`
}

/** "2026-11-03 a 2026-11-09" → "03/11/2026 a 09/11/2026" */
export const periodo = (texto: string) => texto.replace(/\d{4}-\d{2}-\d{2}/g, data)

export const hojeIso = () => {
  const d = new Date()
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

/** Parcela Price com períodos de 30 dias (mesma convenção do motor C#). */
export const parcelaPrice = (pv: number, taxaAmPct: number, n: number) => {
  const i = taxaAmPct / 100
  if (i === 0) return pv / n
  return (pv * i) / (1 - Math.pow(1 + i, -n))
}

export const r2 = (x: number) => Math.round(x * 100) / 100
