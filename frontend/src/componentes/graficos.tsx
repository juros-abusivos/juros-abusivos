// Gráficos em SVG puro, sem biblioteca. Paleta validada (scripts/validate_palette.js do skill dataviz):
// recebido #C29A4A · custo na média #4E73B0 · acima da média #B42318 — passa CVD e normal-vision;
// o ocre fica abaixo de 3:1 de contraste, por isso todo gráfico tem rótulo direto e tabela.
import { useLayoutEffect, useRef, useState, type ReactNode, type RefObject } from 'react'
import { brl, brlCurto, mesCurto, pct, periodo as formatarPeriodo } from '../formato'

export const COR = {
  recebido: '#C29A4A',
  custo: '#4E73B0',
  acima: '#B42318',
  saida: '#0B6E5B',
  neutro: '#9AA3B2',
  tinta: '#172033',
  grade: '#E3E6EB',
}

/** Marcas de eixo "redondas" (1, 2, 2,5, 5 × 10^n) cobrindo [0, max]. */
function marcas(max: number, alvo = 5) {
  const bruto = max / alvo
  const mag = Math.pow(10, Math.floor(Math.log10(bruto)))
  const passo = [1, 2, 2.5, 5, 10].map(f => f * mag).find(p => p >= bruto) ?? 10 * mag
  const n = Math.ceil(max / passo)
  return { passo, fim: n * passo, lista: Array.from({ length: n + 1 }, (_, i) => r(i * passo)) }
}
const r = (x: number) => Math.round(x * 1e6) / 1e6

/** Largura real do contêiner: o SVG é desenhado em pixels de tela, então o texto não encolhe no celular. */
function useLargura(ref: RefObject<HTMLElement | null>, padrao = 720) {
  const [l, setL] = useState(padrao)
  useLayoutEffect(() => {
    const el = ref.current
    if (!el) return
    const medir = () => setL(Math.max(280, Math.round(el.clientWidth)))
    medir()
    const ro = new ResizeObserver(medir)
    ro.observe(el)
    return () => ro.disconnect()
  }, [ref])
  return l
}

function useDica() {
  const ref = useRef<HTMLDivElement>(null)
  const [dica, setDica] = useState<{ x: number; y: number; texto: ReactNode } | null>(null)
  const mostrar = (e: React.PointerEvent | React.FocusEvent, texto: ReactNode) => {
    const caixa = ref.current?.getBoundingClientRect()
    const alvo = (e.target as Element).getBoundingClientRect()
    if (!caixa) return
    setDica({ x: alvo.left + alvo.width / 2 - caixa.left, y: alvo.top - caixa.top, texto })
  }
  const elemento = dica && (
    <div className="dica" style={{ left: dica.x, top: dica.y }} role="status">
      {dica.texto}
    </div>
  )
  return { ref, mostrar, esconder: () => setDica(null), elemento }
}

// ---------------------------------------------------------------- composição do total a pagar

export function ComposicaoTotal({ recebido, custoMedia, acima }: { recebido: number; custoMedia: number; acima: number }) {
  const { ref, mostrar, esconder, elemento } = useDica()
  const total = recebido + custoMedia + acima
  const L = useLargura(ref)
  const H = 28
  const gap = 2
  const partes = [
    { nome: 'Você recebeu', valor: recebido, cor: COR.recebido },
    { nome: 'Juros e encargos na média do mercado', valor: custoMedia, cor: COR.custo },
    { nome: 'Acima da média', valor: acima, cor: COR.acima },
  ].filter(p => p.valor > 0)
  let x = 0
  const barras = partes.map((p, i) => {
    const w = Math.max(2, (p.valor / total) * L - (i < partes.length - 1 ? gap : 0))
    const b = { ...p, x, w }
    x += w + gap
    return b
  })
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg viewBox={`0 0 ${L} ${H + 44}`} role="img" aria-label={`Total a pagar de ${brl(total)}: ${partes.map(p => `${p.nome} ${brl(p.valor)}`).join('; ')}`}>
        {barras.map((b, i) => (
          <g key={b.nome}>
            <rect
              x={b.x} y={0} width={b.w} height={H}
              rx={i === 0 || i === barras.length - 1 ? 4 : 0}
              fill={b.cor}
              tabIndex={0}
              onPointerEnter={e => mostrar(e, `${b.nome}: ${brl(b.valor)} (${pct((b.valor / total) * 100, 0)})`)}
              onFocus={e => mostrar(e, `${b.nome}: ${brl(b.valor)}`)}
              onPointerLeave={esconder}
              onBlur={esconder}
            />
            <text x={b.w > 70 ? b.x : b.x + b.w} y={H + 20} textAnchor={b.w > 70 ? 'start' : 'end'} className="rotulo-forte">
              {brlCurto(b.valor)}
            </text>
          </g>
        ))}
        <text x={L} y={H + 40} textAnchor="end">Total: {brl(total)}</text>
      </svg>
      <ul className="legenda">
        {partes.map(p => (
          <li key={p.nome}><i style={{ background: p.cor }} />{p.nome}</li>
        ))}
      </ul>
      {elemento}
      <details className="dados">
        <summary>Ver em tabela</summary>
        <table>
          <tbody>
            {partes.map(p => <tr key={p.nome}><td>{p.nome}</td><td className="num">{brl(p.valor)}</td></tr>)}
            <tr><th>Total a pagar</th><th className="num">{brl(total)}</th></tr>
          </tbody>
        </table>
      </details>
    </figure>
  )
}

// ---------------------------------------------------------------- faixa: você entre os bancos

export function FaixaBancos({ taxas, sua, media, periodo }: { taxas: { nome: string; taxa: number }[]; sua: number; media?: number; periodo: string }) {
  const { ref, mostrar, esconder, elemento } = useDica()
  const L = useLargura(ref)
  const H = 92
  const pad = 16
  const max = Math.max(sua, ...taxas.map(t => t.taxa)) * 1.08
  const xs = (v: number) => pad + (v / max) * (L - 2 * pad)
  const passo = max > 10 ? 2 : max > 4 ? 1 : 0.5
  const ticks = Array.from({ length: Math.floor(max / passo) + 1 }, (_, i) => i * passo)
  const yLinha = 46
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg viewBox={`0 0 ${L} ${H}`} role="img" aria-label={`Taxas de ${taxas.length} instituições; a sua é ${pct(sua)} ao mês`}>
        <line x1={pad} x2={L - pad} y1={yLinha} y2={yLinha} stroke={COR.grade} strokeWidth={2} />
        {ticks.map(t => (
          <text key={t} x={xs(t)} y={H - 4} textAnchor="middle">{pct(t, t % 1 ? 1 : 0)}</text>
        ))}
        {media != null && (
          <g>
            <line x1={xs(media)} x2={xs(media)} y1={yLinha - 22} y2={yLinha + 16} stroke={COR.tinta} strokeDasharray="3 3" strokeWidth={1.5} />
            <text x={xs(media)} y={yLinha + 30} textAnchor="middle">Média BC {pct(media)}</text>
          </g>
        )}
        {taxas.map(t => (
          <circle
            key={t.nome} cx={xs(t.taxa)} cy={yLinha} r={6}
            fill={COR.custo} fillOpacity={0.75} stroke="#fff" strokeWidth={2}
            tabIndex={0}
            onPointerEnter={e => mostrar(e, `${t.nome}: ${pct(t.taxa)} a.m.`)}
            onFocus={e => mostrar(e, `${t.nome}: ${pct(t.taxa)} a.m.`)}
            onPointerLeave={esconder}
            onBlur={esconder}
          />
        ))}
        <g>
          <circle cx={xs(sua)} cy={yLinha} r={9} fill={COR.acima} stroke="#fff" strokeWidth={2} />
          <text x={xs(sua)} y={yLinha - 18} textAnchor={xs(sua) > L - 90 ? 'end' : 'middle'} className="rotulo-forte">
            Seu contrato {pct(sua)}
          </text>
        </g>
      </svg>
      {elemento}
      <small>Cada ponto é uma instituição ({formatarPeriodo(periodo)}). Taxa ao mês.</small>
      <details className="dados">
        <summary>Ver em tabela</summary>
        <table>
          <tbody>
            {[...taxas].sort((a, b) => a.taxa - b.taxa).map(t => <tr key={t.nome}><td>{t.nome}</td><td className="num">{pct(t.taxa)}</td></tr>)}
          </tbody>
        </table>
      </details>
    </figure>
  )
}

// ---------------------------------------------------------------- barras horizontais de custo total

export interface BarraCusto { nome: string; valor: number; destaque?: boolean; detalhe?: string }

export function BarrasCusto({ barras, referencia }: { barras: BarraCusto[]; referencia?: { nome: string; valor: number } }) {
  const { ref, mostrar, esconder, elemento } = useDica()
  const L = useLargura(ref)
  const rotulo = Math.min(250, Math.round(L * 0.4))
  const alt = 30
  const gap = 12
  const max = Math.max(...barras.map(b => b.valor), referencia?.valor ?? 0) * 1.12
  const w = (v: number) => (v / max) * (L - rotulo - 10)
  const H = barras.length * (alt + gap) + 24
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg viewBox={`0 0 ${L} ${H}`} role="img" aria-label={`Custo total de cada opção: ${barras.map(b => `${b.nome} ${brl(b.valor)}`).join('; ')}`}>
        {barras.map((b, i) => {
          const y = i * (alt + gap)
          return (
            <g key={b.nome}>
              <text x={0} y={y + alt / 2 + 5} className={b.destaque ? 'rotulo-forte' : undefined}>{b.nome}</text>
              <rect
                x={rotulo} y={y} width={Math.max(4, w(b.valor))} height={alt} rx={4}
                fill={b.destaque ? COR.saida : COR.custo}
                tabIndex={0}
                onPointerEnter={e => mostrar(e, `${b.nome}: ${brl(b.valor)}${b.detalhe ? ` · ${b.detalhe}` : ''}`)}
                onFocus={e => mostrar(e, `${b.nome}: ${brl(b.valor)}`)}
                onPointerLeave={esconder}
                onBlur={esconder}
              />
              <text x={rotulo + w(b.valor) + 8} y={y + alt / 2 + 5} className="rotulo-forte">{brlCurto(b.valor)}</text>
            </g>
          )
        })}
        {referencia && (
          <g>
            <line x1={rotulo + w(referencia.valor)} x2={rotulo + w(referencia.valor)} y1={-4} y2={H - 20} stroke={COR.acima} strokeWidth={2} strokeDasharray="4 3" />
            <text x={rotulo + w(referencia.valor)} y={H - 4} textAnchor="middle" fill={COR.acima}>{referencia.nome}: {brlCurto(referencia.valor)}</text>
          </g>
        )}
      </svg>
      {elemento}
    </figure>
  )
}

// ---------------------------------------------------------------- sua parcela × parcela na média

/** Duas barras com rótulo direto e a diferença por mês em destaque. */
export function ParcelaVsMedia({ sua, media, mes }: { sua: number; media: number; mes: string }) {
  const ref = useRef<HTMLDivElement>(null)
  const L = useLargura(ref)
  const rotulo = Math.min(170, Math.round(L * 0.34))
  const valorW = 92
  const alt = 34
  const gap = 14
  const max = Math.max(sua, media)
  const w = (v: number) => Math.max(4, (v / max) * (L - rotulo - valorW))
  const dif = sua - media
  const barras = [
    { nome: 'Sua parcela', valor: sua, cor: dif > 0 ? COR.acima : COR.saida },
    { nome: `Na taxa média (${mes})`, valor: media, cor: COR.custo },
  ]
  const H = barras.length * (alt + gap) - gap + 4
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg
        viewBox={`0 0 ${L} ${H}`}
        role="img"
        aria-label={`Sua parcela: ${brl(sua)}. Na taxa média: ${brl(media)}. ${dif > 0 ? `${brl(dif)} a mais por mês` : 'na média ou abaixo'}.`}
      >
        {barras.map((b, i) => {
          const y = i * (alt + gap)
          return (
            <g key={b.nome}>
              <text x={0} y={y + alt / 2 + 5} className={i === 0 ? 'rotulo-forte' : undefined}>{b.nome}</text>
              <rect x={rotulo} y={y} width={w(b.valor)} height={alt} rx={4} fill={b.cor} />
              <text x={rotulo + w(b.valor) + 8} y={y + alt / 2 + 5} className="rotulo-forte">{brl(b.valor)}</text>
            </g>
          )
        })}
      </svg>
      <figcaption className="apoio" style={{ marginTop: 8 }}>
        {dif > 0.005
          ? <><strong style={{ color: COR.acima }}>{brl(dif)} a mais por mês</strong> do que na taxa média do Banco Central.</>
          : <>Sua parcela está na média do mercado ou abaixo dela.</>}
      </figcaption>
    </figure>
  )
}

// ---------------------------------------------------------------- colunas por fatura

export function ColunasFaturas({ meses }: { meses: { mes: string; valor: number; caro: boolean }[] }) {
  const { ref, mostrar, esconder, elemento } = useDica()
  const L = useLargura(ref)
  const H = 170
  const base = H - 24
  const max = Math.max(1, ...meses.map(m => m.valor)) * 1.15
  const passo = L / meses.length
  const larg = Math.min(56, passo - 14)
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg viewBox={`0 0 ${L} ${H}`} role="img" aria-label={`Saldo que foi para o rotativo em cada fatura: ${meses.map(m => `${mesCurto(m.mes)} ${brl(m.valor)}`).join('; ')}`}>
        <line x1={0} x2={L} y1={base} y2={base} stroke={COR.grade} strokeWidth={2} />
        {meses.map((m, i) => {
          const h = (m.valor / max) * (base - 22)
          const x = i * passo + (passo - larg) / 2
          return (
            <g key={m.mes}>
              {m.valor > 0 && (
                <path
                  d={`M${x},${base} v${-(h - 4)} q0,-4 4,-4 h${larg - 8} q4,0 4,4 v${h - 4} z`}
                  fill={m.caro ? COR.acima : COR.neutro}
                  tabIndex={0}
                  onPointerEnter={e => mostrar(e, `${mesCurto(m.mes)}: ${brl(m.valor)} no rotativo`)}
                  onFocus={e => mostrar(e, `${mesCurto(m.mes)}: ${brl(m.valor)}`)}
                  onPointerLeave={esconder}
                  onBlur={esconder}
                />
              )}
              {m.valor > 0 && (passo >= 72 || i === meses.length - 1) && (
                <text x={x + larg / 2} y={base - h - 6} textAnchor={passo >= 72 ? 'middle' : 'end'} className="rotulo-forte">{brlCurto(m.valor)}</text>
              )}
              <text x={x + larg / 2} y={H - 4} textAnchor="middle">{mesCurto(m.mes)}</text>
            </g>
          )
        })}
      </svg>
      <ul className="legenda">
        <li><i style={{ background: COR.acima }} />Conta para a Res. BCB 602 (últimas 6 faturas)</li>
        {meses.some(m => m.valor > 0 && !m.caro) && <li><i style={{ background: COR.neutro }} />Rotativo em fatura mais antiga</li>}
      </ul>
      {elemento}
    </figure>
  )
}

// ---------------------------------------------------------------- dispersão: taxa × reclamações

export function Dispersao({ pontos, media }: { pontos: { nome: string; x: number; y: number }[]; media?: number | null }) {
  const { ref, mostrar, esconder, elemento } = useDica()
  const L = useLargura(ref)
  const H = L < 500 ? 300 : 360
  const m = { e: 68, d: 16, t: 16, b: 44 }
  const mx = marcas(Math.max(media ?? 0, ...pontos.map(p => p.x)) || 1, 6)
  const my = marcas(Math.max(...pontos.map(p => p.y)) || 1, 4)
  const sx = (v: number) => m.e + (v / mx.fim) * (L - m.e - m.d)
  const sy = (v: number) => H - m.b - (v / my.fim) * (H - m.t - m.b)
  const tx = mx.lista
  const ty = my.lista
  return (
    <figure className="grafico" ref={ref} style={{ margin: 0 }}>
      <svg viewBox={`0 0 ${L} ${H}`} role="img" aria-label="Taxa ao mês de cada instituição contra o índice de reclamações">
        {ty.map(t => (
          <g key={t}>
            <line x1={m.e} x2={L - m.d} y1={sy(t)} y2={sy(t)} stroke={COR.grade} />
            <text x={m.e - 8} y={sy(t) + 4} textAnchor="end">{Math.round(t)}</text>
          </g>
        ))}
        {tx.map(t => <text key={t} x={sx(t)} y={H - m.b + 20} textAnchor="middle">{pct(t, mx.passo % 1 ? 1 : 0)}</text>)}
        <text x={(m.e + L) / 2} y={H - 4} textAnchor="middle">Taxa de juros ao mês</text>
        <text x={14} y={m.t + 2} transform={`rotate(-90 14 ${m.t + 2})`} textAnchor="end">Reclamações por milhão de clientes</text>
        {media != null && (
          <g>
            <line x1={sx(media)} x2={sx(media)} y1={m.t} y2={H - m.b} stroke={COR.tinta} strokeDasharray="3 3" strokeWidth={1.5} />
            <text x={sx(media) + 6} y={m.t + 12}>Média BC</text>
          </g>
        )}
        {pontos.map(p => (
          <circle
            key={p.nome} cx={sx(p.x)} cy={sy(p.y)} r={7}
            fill={COR.custo} fillOpacity={0.8} stroke="#fff" strokeWidth={2}
            tabIndex={0}
            onPointerEnter={e => mostrar(e, `${p.nome}: ${pct(p.x)} a.m. · ${p.y.toLocaleString('pt-BR', { maximumFractionDigits: 1 })} reclamações por milhão`)}
            onFocus={e => mostrar(e, `${p.nome}: ${pct(p.x)} a.m.`)}
            onPointerLeave={esconder}
            onBlur={esconder}
          />
        ))}
      </svg>
      {elemento}
    </figure>
  )
}
