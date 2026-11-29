import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { api, type Documento, type PedidoDocumento, type TipoDocumento } from '../api'
import { Carregando, Erro, useChamada } from '../componentes/comuns'
import { useEstado } from '../estado'
import { data, hojeIso } from '../formato'

const TIPOS: TipoDocumento[] = ['cancelamento_seguro', 'estorno_tarifa', 'reclamacao_sac', 'reclamacao_consumidor_gov', 'contestacao_cartao', 'plano_superendividamento']

/** Para onde voltar quando o documento não pôde ser montado (padrão: resultado do contrato). */
const VOLTAR: Partial<Record<TipoDocumento, string>> = {
  contestacao_cartao: '/cartao/resultado',
  plano_superendividamento: '/saidas/superendividamento',
}

const DO_CONTRATO = 'Cálculo feito pelo Juro Abusivo? a partir dos valores do próprio contrato e das taxas médias do Banco Central.'
const RODAPE_ANEXO: Record<TipoDocumento, string> = {
  cancelamento_seguro: DO_CONTRATO,
  estorno_tarifa: DO_CONTRATO,
  reclamacao_sac: DO_CONTRATO,
  reclamacao_consumidor_gov: DO_CONTRATO,
  contestacao_cartao: 'Cálculo feito pelo Juro Abusivo? a partir dos valores das próprias faturas.',
  plano_superendividamento: 'Proposta calculada pelo Juro Abusivo? a partir da renda, das despesas e das dívidas informadas, sem novos juros.',
}

/** Marcador da assinatura: sempre presente, mesmo que o texto do backend não o use. */
const NOME = '[seu nome completo]'
const MARCADOR = /(\[[^\]]+\])/g

type Formato = 'cpf' | 'texto'
interface Campo { marcador: string; rotulo: string; formato: Formato; dica?: string }

/** Rótulos e formatos dos marcadores conhecidos. Um marcador novo vindo do backend vira campo de texto. */
const CONHECIDOS: Record<string, Omit<Campo, 'marcador'>> = {
  [NOME]: { rotulo: 'Nome completo', formato: 'texto' },
  '[seu CPF]': { rotulo: 'CPF', formato: 'cpf', dica: 'Só os números; os pontos entram sozinhos.' },
  '[seu telefone e e-mail]': { rotulo: 'Telefone e e-mail para resposta', formato: 'texto', dica: 'Ex.: (11) 91234-5678, maria@email.com' },
  '[protocolo do SAC]': { rotulo: 'Protocolo do SAC', formato: 'texto' },
  '[protocolo da Ouvidoria]': { rotulo: 'Protocolo da Ouvidoria', formato: 'texto' },
}

function campoDe(marcador: string): Campo {
  const c = CONHECIDOS[marcador]
  if (c) return { marcador, ...c }
  const t = marcador.slice(1, -1).replace(/^seu |^sua /, '')
  return { marcador, rotulo: t[0].toUpperCase() + t.slice(1), formato: 'texto' }
}

/** Marcadores distintos do documento, na ordem em que aparecem (a assinatura sempre entra). */
function camposDo(doc: Documento): Campo[] {
  const textos = [doc.titulo, doc.destinatario, ...doc.paragrafos, NOME]
  const vistos = new Set<string>()
  for (const t of textos) for (const m of t.match(MARCADOR) ?? []) vistos.add(m)
  return [...vistos].map(campoDe)
}

const mascaraCpf = (v: string) =>
  v.replace(/\D/g, '').slice(0, 11)
    .replace(/^(\d{3})(\d)/, '$1.$2')
    .replace(/^(\d{3})\.(\d{3})(\d)/, '$1.$2.$3')
    .replace(/\.(\d{3})(\d{1,2})$/, '.$1-$2')

/** Confere os dígitos verificadores do CPF. */
function cpfValido(v: string) {
  const d = v.replace(/\D/g, '')
  if (d.length !== 11 || /^(\d)\1{10}$/.test(d)) return false
  const dv = (n: number) => {
    let s = 0
    for (let i = 0; i < n; i++) s += Number(d[i]) * (n + 1 - i)
    const r = (s * 10) % 11
    return r === 10 ? 0 : r
  }
  return dv(9) === Number(d[9]) && dv(10) === Number(d[10])
}

function problema(c: Campo, valor: string): string | null {
  if (c.formato === 'cpf' && valor.replace(/\D/g, '').length === 11 && !cpfValido(valor)) return 'Este CPF não parece válido. Confira os números.'
  return null
}

export function PaginaDocumento() {
  const [params] = useSearchParams()
  const tipo = params.get('tipo') as TipoDocumento | null
  const { estado } = useEstado()
  const { carregando, erro, rodar } = useChamada()
  const [doc, setDoc] = useState<Documento | null>(null)
  // Dados pessoais ficam só na memória desta tela: não vão para o servidor nem para o armazenamento do navegador.
  const [valores, setValores] = useState<Record<string, string>>({})
  const [copiado, setCopiado] = useState(false)
  const corpo = useRef<HTMLElement>(null)

  useEffect(() => {
    if (!tipo || !TIPOS.includes(tipo)) return
    const pedido: PedidoDocumento = {
      tipo,
      contrato: estado.contrato?.contrato,
      analise: estado.contrato?.analise,
      cartao: estado.cartao?.analise,
      plano: estado.plano,
    }
    rodar(() => api.gerarDocumento(pedido)).then(d => d && setDoc(d))
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tipo])

  const campos = useMemo(() => (doc ? camposDo(doc) : []), [doc])
  const preenchido = (m: string) => (valores[m] ?? '').trim() !== ''
  const faltam = campos.filter(c => !preenchido(c.marcador) || problema(c, valores[c.marcador]))

  /** Troca cada marcador pelo valor do formulário; o que falta continua grifado. */
  const preencher = (texto: string): ReactNode[] =>
    texto.split(MARCADOR).map((p, i) => {
      if (!p.startsWith('[')) return p
      return preenchido(p)
        ? <span key={i} className="campo-preenchido">{valores[p].trim()}</span>
        : <span key={i} className="campo-pessoal">{p}</span>
    })

  const mudar = (c: Campo, v: string) => setValores(vs => ({ ...vs, [c.marcador]: c.formato === 'cpf' ? mascaraCpf(v) : v }))

  const copiar = async () => {
    try {
      await navigator.clipboard.writeText(corpo.current?.innerText ?? '')
      setCopiado(true)
      setTimeout(() => setCopiado(false), 2500)
    } catch {
      /* navegador sem permissão de área de transferência */
    }
  }

  if (!tipo || !TIPOS.includes(tipo))
    return (
      <div className="coluna">
        <h1>Qual documento?</h1>
        <p>Os documentos são montados a partir de um contrato analisado, de uma análise de cartão ou de um plano de superendividamento.</p>
        <Link className="botao" to="/contrato">Analisar um contrato</Link>
      </div>
    )

  return (
    <div>
      <div className="nao-imprimir coluna">
        <h1>Documento pronto</h1>
        <p className="lead">Preencha seus dados abaixo: o documento se atualiza sozinho. Depois, baixe em PDF ou copie o texto.</p>
        <Erro erro={erro} />
        {carregando && <Carregando texto="Montando o documento…" />}
        {erro && <Link className="botao botao--secundario" to={VOLTAR[tipo] ?? '/contrato/resultado'}>Voltar à análise</Link>}
      </div>

      {doc && (
        <>
          <section className="secao coluna nao-imprimir dados-documento" aria-labelledby="titulo-dados">
            <h2 id="titulo-dados">Seus dados</h2>
            <p className="apoio">Ficam só nesta tela: não são enviados para o nosso servidor nem guardados no navegador.</p>
            <div className="grade">
              {campos.map(c => {
                const v = valores[c.marcador] ?? ''
                const p = problema(c, v)
                const id = `campo-${c.marcador.replace(/\W+/g, '-')}`
                return (
                  <label key={c.marcador} htmlFor={id}>
                    {c.rotulo}
                    <input
                      id={id}
                      value={v}
                      onChange={e => mudar(c, e.target.value)}
                      inputMode={c.formato === 'cpf' ? 'numeric' : undefined}
                      autoComplete={c.marcador === NOME ? 'name' : c.formato === 'cpf' ? 'off' : undefined}
                      placeholder={c.formato === 'cpf' ? '000.000.000-00' : undefined}
                      aria-invalid={p ? true : undefined}
                      aria-describedby={p || c.dica ? `${id}-dica` : undefined}
                    />
                    {(p || c.dica) && <small id={`${id}-dica`} className={p ? 'campo-erro' : undefined}>{p ?? c.dica}</small>}
                  </label>
                )
              })}
            </div>
          </section>

          <div className="acoes nao-imprimir" style={{ marginBottom: 20 }}>
            <button onClick={() => window.print()}>Baixar em PDF</button>
            <button className="secundario" onClick={copiar}>{copiado ? 'Texto copiado' : 'Copiar o texto'}</button>
            <span className="apoio" role="status">
              {faltam.length === 0 ? 'Tudo preenchido.' : `Falta preencher: ${faltam.map(c => c.rotulo.toLowerCase()).join(', ')}.`}
            </span>
          </div>

          {/* Somente leitura: o texto só muda pelos campos acima. */}
          <article className="documento" ref={corpo} aria-label="Prévia do documento">
            <h1>{preencher(doc.titulo)}</h1>
            <p className="para">Para: {preencher(doc.destinatario)}<br />Data: {data(hojeIso())}</p>
            {doc.paragrafos.map((p, i) => <p key={i}>{preencher(p)}</p>)}
            <p style={{ marginTop: 32 }}>
              Atenciosamente,<br />
              {preencher(NOME)}
            </p>
            {doc.anexo && (
              <section style={{ marginTop: 36 }}>
                <h2 style={{ fontSize: 'var(--t-4)' }}>{doc.anexo.titulo}</h2>
                <table>
                  <tbody>
                    {doc.anexo.linhas.map(([k, v]) => <tr key={k}><td>{k}</td><td>{v}</td></tr>)}
                  </tbody>
                </table>
                <small>{RODAPE_ANEXO[doc.tipo]}</small>
              </section>
            )}
          </article>

          <section className="secao coluna nao-imprimir">
            <h2>Como enviar</h2>
            <p className="apoio">Canal: {doc.canal}.</p>
            <ol>{doc.orientacoes.map(o => <li key={o}>{o}</li>)}</ol>
          </section>
        </>
      )}
    </div>
  )
}
