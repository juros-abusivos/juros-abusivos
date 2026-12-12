/// <reference types="node" />
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname } from 'node:path'
import { renderToStaticMarkup } from 'react-dom/server'
import { StaticRouter } from 'react-router'
import App from './App'
import { ProvedorEstado } from './estado'
import { Metadados } from './Metadados'
import { origem, paginas } from './seo'

const modelo = readFileSync('dist/index.html', 'utf8')
const urls: string[] = []

for (const caminho of [...Object.keys(paginas), '/404']) {
  const tags = renderToStaticMarkup(<Metadados caminho={caminho} />)
  let conteudo = ''
  if (paginas[caminho]?.descricao) {
    conteudo = renderToStaticMarkup(
      <StaticRouter location={caminho}>
        <ProvedorEstado><App /></ProvedorEstado>
      </StaticRouter>,
    )
    if (!conteudo.includes('<h1') || conteudo.includes('Página não encontrada')) {
      throw new Error(`Rota pública sem conteúdo: ${caminho}`)
    }
    urls.push(`  <url><loc>${origem}${caminho}</loc><lastmod>${paginas[caminho].ultimaAlteracao}</lastmod></url>`)
  }

  const arquivo = caminho === '/' ? 'dist/index.html' : `dist${caminho}.html`
  mkdirSync(dirname(arquivo), { recursive: true })
  const html = modelo.replace('</head>', () => tags + '</head>')
    .replace('<div id="root"></div>', () => `<div id="root">${conteudo}</div>`)
  writeFileSync(arquivo, html)
}

writeFileSync('dist/sitemap.xml', `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${urls.join('\n')}
</urlset>
`)
writeFileSync('dist/robots.txt', `User-agent: Googlebot
User-agent: Bingbot
User-agent: OAI-SearchBot
User-agent: GPTBot
User-agent: ClaudeBot
User-agent: Claude-SearchBot
User-agent: PerplexityBot
Allow: /

User-agent: *
Allow: /

Sitemap: ${origem}/sitemap.xml
`)
