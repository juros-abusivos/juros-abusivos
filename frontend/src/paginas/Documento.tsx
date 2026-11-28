import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router'
import { api, type Documento, type PedidoDocumento, type TipoDocumento } from '../api'
import { Carregando, Erro, Simulado, useChamada } from '../componentes/comuns'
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

/** Destaca os campos que a pessoa precisa preencher, como [seu nome completo]. */
function campos(texto: string): ReactNode[] {
  return texto.split(/(\[[^\]]+\])/g).map((p, i) => (p.startsWith('[') ? <span key={i} className="campo-pessoal">{p}</span> : p))
}

export function PaginaDocumento() {
  const [params] = useSearchParams()
  const tipo = params.get('tipo') as TipoDocumento | null
  const { estado } = useEstado()
  const { carregando, erro, rodar } = useChamada()
  const [doc, setDoc] = useState<Documento | null>(null)
  const [copiado, setCopiado] = useState(false)
  const corpo = useRef<HTMLDivElement>(null)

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

  const copiar = async () => {
    const texto = corpo.current?.innerText ?? ''
    try {
      await navigator.clipboard.writeText(texto)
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
        <p className="lead">Revise o texto, preencha os campos grifados e baixe em PDF. Você pode editar qualquer parágrafo clicando nele.</p>
        <Erro erro={erro} />
        {carregando && <Carregando texto="Montando o documento…" />}
        {erro && <Link className="botao botao--secundario" to={VOLTAR[tipo] ?? '/contrato/resultado'}>Voltar à análise</Link>}
        {doc && <Simulado simulado={doc.simulado} />}
      </div>

      {doc && (
        <>
          <div className="acoes nao-imprimir" style={{ marginBottom: 20 }}>
            <button onClick={() => window.print()}>Baixar em PDF</button>
            <button className="secundario" onClick={copiar}>{copiado ? 'Texto copiado' : 'Copiar o texto'}</button>
          </div>

          <article className="documento" ref={corpo}>
            <h1 contentEditable suppressContentEditableWarning>{doc.titulo}</h1>
            <p className="para">Para: {doc.destinatario}<br />Data: {data(hojeIso())}</p>
            {doc.paragrafos.map((p, i) => (
              <p key={i} contentEditable suppressContentEditableWarning>{campos(p)}</p>
            ))}
            <p contentEditable suppressContentEditableWarning style={{ marginTop: 32 }}>
              Atenciosamente,<br />
              <span className="campo-pessoal">[seu nome completo]</span>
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
