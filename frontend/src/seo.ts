export const origem = 'https://juro-abusivo.onrender.com'

// Atualize a data apenas quando o conteúdo da página mudar, inclusive em builds sem Git.
type Pagina = { titulo: string } & (
  | { descricao: string, ultimaAlteracao: string }
  | { descricao?: never, ultimaAlteracao?: never }
)

export const paginas: Record<string, Pagina> = {
  '/': {
    titulo: 'Juro Abusivo? Compare juros com a média do Banco Central',
    descricao: 'Analise seu contrato de crédito, compare os juros com a média do Banco Central e descubra quanto você paga a mais. Grátis e sem cadastro.',
    ultimaAlteracao: '2026-12-12',
  },
  '/contrato': {
    titulo: 'Análise de juros de empréstimos e financiamentos · Juro Abusivo?',
    descricao: 'Confira as parcelas e o custo efetivo total (CET) do seu contrato de crédito. Compare os juros com a média de mercado e simule a portabilidade.',
    ultimaAlteracao: '2026-12-12',
  },
  '/cartao': {
    titulo: 'Juros do cartão de crédito e do rotativo · Juro Abusivo?',
    descricao: 'Analise suas faturas de cartão de crédito, confira os juros do rotativo e compare alternativas para pagar a dívida.',
    ultimaAlteracao: '2026-12-12',
  },
  '/saidas': {
    titulo: 'Portabilidade e renegociação de dívidas · Juro Abusivo?',
    descricao: 'Conheça opções para reduzir o custo da dívida, desde a portabilidade de crédito até a negociação com vários credores.',
    ultimaAlteracao: '2026-11-29',
  },
  '/saidas/superendividamento': {
    titulo: 'Simulador de plano de superendividamento · Juro Abusivo?',
    descricao: 'Informe sua renda, suas despesas e suas dívidas para simular um plano de pagamento e preparar uma proposta aos credores.',
    ultimaAlteracao: '2026-11-29',
  },
  '/golpe': {
    titulo: 'Revisão de juros é golpe? Confira a oferta · Juro Abusivo?',
    descricao: 'Cole a mensagem que recebeu e veja sinais de possível golpe em ofertas de revisão de juros, redução de parcelas ou renegociação de dívidas.',
    ultimaAlteracao: '2026-11-29',
  },
  '/mapa': {
    titulo: 'Mapa do Juro por banco e modalidade de crédito · Juro Abusivo?',
    descricao: 'Compare taxas de juros e índices de reclamações de bancos e financeiras para crédito pessoal, consignado e financiamento de veículos.',
    ultimaAlteracao: '2026-11-28',
  },
  '/metodologia': {
    titulo: 'Metodologia de cálculo e resultados dos testes · Juro Abusivo?',
    descricao: 'Veja como calculamos os juros, o CET e a diferença em reais para a média do Banco Central. Confira um exemplo, os gabaritos e os relatórios de teste.',
    ultimaAlteracao: '2026-12-12',
  },
  '/privacidade': {
    titulo: 'Política de Privacidade · Juro Abusivo?',
    descricao: 'Saiba como tratamos seus dados, como funciona a leitura de PDFs por inteligência artificial e como exercer seus direitos de privacidade.',
    ultimaAlteracao: '2026-12-12',
  },
  // As etapas de sessão recebem somente título e noindex.
  '/contrato/conferir': { titulo: 'Conferir contrato · Juro Abusivo?' },
  '/contrato/resultado': { titulo: 'Resultado do contrato · Juro Abusivo?' },
  '/cartao/resultado': { titulo: 'Resultado do cartão · Juro Abusivo?' },
  '/documento': { titulo: 'Documento · Juro Abusivo?' },
}
