import { useState } from 'react'
import { api, type Contrato, type ResultadoAnalise, type SimulacaoPortabilidade } from './api'
import { Envio } from './telas/Envio'
import { Confirmacao } from './telas/Confirmacao'
import { Resultado } from './telas/Resultado'

type Etapa = 'envio' | 'confirmacao' | 'resultado'

export default function App() {
  const [etapa, setEtapa] = useState<Etapa>('envio')
  const [contrato, setContrato] = useState<Contrato | null>(null)
  const [avisos, setAvisos] = useState<string[]>([])
  const [dataRef, setDataRef] = useState<string | undefined>()
  const [analise, setAnalise] = useState<ResultadoAnalise | null>(null)
  const [portab, setPortab] = useState<SimulacaoPortabilidade | null>(null)
  const [erro, setErro] = useState<string | null>(null)
  const [carregando, setCarregando] = useState(false)

  async function rodar<T>(f: () => Promise<T>): Promise<T | undefined> {
    setErro(null)
    setCarregando(true)
    try {
      return await f()
    } catch (e) {
      setErro(e instanceof Error ? e.message : String(e))
    } finally {
      setCarregando(false)
    }
  }

  const aoExtrair = (c: Contrato, av: string[], ref?: string) => {
    setContrato(c)
    setAvisos(av)
    setDataRef(ref)
    setEtapa('confirmacao')
  }

  const aoConfirmar = async (c: Contrato) => {
    const r = await rodar(async () => {
      const [a, p] = await Promise.all([api.analisar(c, dataRef), api.portabilidade(c, dataRef)])
      return { a, p }
    })
    if (!r) return
    setContrato(c)
    setAnalise(r.a)
    setPortab(r.p)
    setEtapa('resultado')
  }

  const recomecar = () => {
    setEtapa('envio')
    setContrato(null)
    setAnalise(null)
    setPortab(null)
    setAvisos([])
  }

  return (
    <div className="pagina">
      <header className="topo">
        <h1 onClick={recomecar}>Juro Abusivo<span>?</span></h1>
        <p>Seu contrato comparado com o mercado, em linguagem simples. Sem advogado, sem cadastro.</p>
        <ol className="passos">
          {(['envio', 'confirmacao', 'resultado'] as Etapa[]).map((e, i) => (
            <li key={e} className={e === etapa ? 'ativo' : ''}>{i + 1}. {{ envio: 'Envie', confirmacao: 'Confira', resultado: 'Entenda' }[e]}</li>
          ))}
        </ol>
      </header>

      {erro && <div className="erro">{erro}</div>}
      {carregando && <div className="carregando">Calculando…</div>}

      {etapa === 'envio' && <Envio aoExtrair={aoExtrair} rodar={rodar} />}
      {etapa === 'confirmacao' && contrato && (
        <Confirmacao contrato={contrato} avisos={avisos} aoConfirmar={aoConfirmar} aoVoltar={recomecar} />
      )}
      {etapa === 'resultado' && contrato && analise && (
        <Resultado contrato={contrato} analise={analise} portabilidade={portab} aoRecomecar={recomecar} />
      )}

      <footer className="rodape">
        Informação e cálculo, não orientação jurídica. Nunca pare de pagar uma dívida por conta própria.
        O arquivo enviado não é armazenado.
      </footer>
    </div>
  )
}
