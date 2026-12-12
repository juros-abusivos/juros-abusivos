import { origem, paginas } from './seo'

const imagem = origem + '/og.png'
const textoImagem = 'Juro Abusivo? Quanto o seu banco cobra a mais? Compare seus juros com a média do Banco Central.'
const aplicacao = {
  '@context': 'https://schema.org',
  '@type': 'WebApplication',
  name: 'Juro Abusivo?',
  description: paginas['/'].descricao,
  url: origem + '/',
  image: imagem,
  inLanguage: 'pt-BR',
  applicationCategory: 'FinanceApplication',
  isAccessibleForFree: true,
  offers: { '@type': 'Offer', price: 0, priceCurrency: 'BRL' },
  license: 'https://www.gnu.org/licenses/agpl-3.0.html',
}

export function Metadados({ caminho }: { caminho: string }) {
  const rota = caminho.toLowerCase().replace(/\/+$/, '') || '/'
  const { titulo, descricao } = paginas[rota] ?? { titulo: 'Página não encontrada · Juro Abusivo?' }
  const url = origem + rota

  return (
    <>
      <title data-seo="">{titulo}</title>
      <meta data-seo="" name="robots" content={descricao ? 'index, follow' : 'noindex'} />
      {descricao && <>
        <meta data-seo="" name="description" content={descricao} />
        <link data-seo="" rel="canonical" href={url} />
        <meta data-seo="" property="og:type" content="website" />
        <meta data-seo="" property="og:locale" content="pt_BR" />
        <meta data-seo="" property="og:site_name" content="Juro Abusivo?" />
        <meta data-seo="" property="og:title" content={titulo} />
        <meta data-seo="" property="og:description" content={descricao} />
        <meta data-seo="" property="og:url" content={url} />
        <meta data-seo="" property="og:image" content={imagem} />
        <meta data-seo="" property="og:image:type" content="image/png" />
        <meta data-seo="" property="og:image:width" content="1200" />
        <meta data-seo="" property="og:image:height" content="630" />
        <meta data-seo="" property="og:image:alt" content={textoImagem} />
        <meta data-seo="" name="twitter:card" content="summary_large_image" />
        <meta data-seo="" name="twitter:title" content={titulo} />
        <meta data-seo="" name="twitter:description" content={descricao} />
        <meta data-seo="" name="twitter:image" content={imagem} />
        <meta data-seo="" name="twitter:image:alt" content={textoImagem} />
      </>}
      {rota === '/' && (
        <script data-seo="" type="application/ld+json">{JSON.stringify(aplicacao)}</script>
      )}
    </>
  )
}
