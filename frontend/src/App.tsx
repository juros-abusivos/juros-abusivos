import { useEffect } from 'react'
import { Link, NavLink, Route, Routes, useLocation } from 'react-router'
import { Metadados } from './Metadados'
import { Inicio } from './paginas/Inicio'
import { EnvioContrato } from './paginas/contrato/Envio'
import { ConfirmacaoContrato } from './paginas/contrato/Confirmacao'
import { ResultadoContrato } from './paginas/contrato/Resultado'
import { Cartao } from './paginas/Cartao'
import { ResultadoCartao } from './paginas/ResultadoCartao'
import { Saidas } from './paginas/Saidas'
import { Superendividamento } from './paginas/Superendividamento'
import { Golpe } from './paginas/Golpe'
import { Mapa } from './paginas/Mapa'
import { PaginaDocumento } from './paginas/Documento'
import { Privacidade } from './paginas/Privacidade'
import { Metodologia } from './paginas/Metodologia'
import { repositorio } from './fontes'

const MENU = [
  { para: '/contrato', nome: 'Meu contrato' },
  { para: '/cartao', nome: 'Cartão' },
  { para: '/saidas', nome: 'Saídas' },
  { para: '/golpe', nome: 'É golpe?' },
  { para: '/mapa', nome: 'Mapa do Juro' },
]

export default function App() {
  const { pathname } = useLocation()
  useEffect(() => {
    // No celular o menu rola na horizontal: traz a aba ativa para dentro da tela.
    document.querySelector('.menu a[aria-current="page"]')?.scrollIntoView({ block: 'nearest', inline: 'center' })
    window.scrollTo(0, 0)
  }, [pathname])

  return (
    <>
      {!import.meta.env.SSR && <Metadados caminho={pathname} />}
      <header className="topo">
        <div className="topo__dentro">
          <Link to="/" className="marca">Juro Abusivo<span>?</span></Link>
          <nav aria-label="Principal">
            <ul className="menu">
              {MENU.map(m => <li key={m.para}><NavLink to={m.para}>{m.nome}</NavLink></li>)}
            </ul>
          </nav>
        </div>
      </header>

      <main className="conteudo" id="conteudo">
        <Routes>
          <Route path="/" element={<Inicio />} />
          <Route path="/contrato" element={<EnvioContrato />} />
          <Route path="/contrato/conferir" element={<ConfirmacaoContrato />} />
          <Route path="/contrato/resultado" element={<ResultadoContrato />} />
          <Route path="/cartao" element={<Cartao />} />
          <Route path="/cartao/resultado" element={<ResultadoCartao />} />
          <Route path="/saidas" element={<Saidas />} />
          <Route path="/saidas/superendividamento" element={<Superendividamento />} />
          <Route path="/golpe" element={<Golpe />} />
          <Route path="/mapa" element={<Mapa />} />
          <Route path="/documento" element={<PaginaDocumento />} />
          <Route path="/privacidade" element={<Privacidade />} />
          <Route path="/metodologia" element={<Metodologia />} />
          <Route path="*" element={<NaoEncontrada />} />
        </Routes>
      </main>

      <footer className="rodape">
        <p>
          Informação e cálculo, não orientação jurídica. A taxa média do Banco Central é uma referência, não um teto.
          Nunca pare de pagar uma dívida por conta própria. Nossa aplicação não mantém cópias permanentes dos arquivos enviados.
        </p>
        <Link to="/metodologia">Metodologia</Link>{' · '}
        <Link to="/privacidade">Política de Privacidade</Link>{' · '}
        <a href={repositorio}>Código-fonte</a>
      </footer>
    </>
  )
}

function NaoEncontrada() {
  return (
    <div className="coluna">
      <h1>Página não encontrada</h1>
      <p>O endereço não existe. Comece pela análise do seu contrato.</p>
      <Link className="botao" to="/contrato">Analisar meu contrato</Link>
    </div>
  )
}
