# Juro Abusivo?

**Você envia o contrato de crédito. A gente refaz a conta, compara com a média oficial do Banco Central e mostra, em reais, quanto você paga acima do mercado e qual a saída mais barata sem precisar da Justiça.**

Hack Brasil 2026 · trilha Pagamentos & Finanças (acesso a crédito) · feito durante o evento: o primeiro commit é de 12/11/2026

| | |
|---|---|
| 🌐 **Site no ar** | https://juro-abusivo.onrender.com/ (sem cadastro) |
| 🎬 **Vídeo da demo** | https://www.youtube.com/watch?v=yTHp99Fu7i4 |
| 📄 **Licença** | Código aberto, [AGPL-3.0](LICENSE) |

<img src="docs/img/inicio.png" alt="Página inicial do Juro Abusivo?" width="720">

---

## Teste em 2 minutos

1. Abra o [site](https://juro-abusivo.onrender.com/). Ele está num plano gratuito que dorme sem uso, e **a primeira carga pode levar até 1 minuto**.
2. Vá em **Meu contrato** e escolha o exemplo **"Carro usado em financeira"**.
3. Confira os valores lidos e clique em **Está certo, analisar**.
4. Veja o resultado e clique em **Montar reclamação para o Consumidor.gov.br**: o documento sai pronto.

Quer testar a leitura de um PDF de verdade? Baixe um dos [contratos de teste](dados/sinteticos/pdf), por exemplo o `CTR-002.pdf`, e envie em **Meu contrato**. A versão pública lê **10 PDFs por hora por pessoa**; os exemplos não têm limite.

Todos os contratos de teste são **fictícios**: pessoas, CPFs, empresas e CNPJs foram gerados para o projeto.

---

## O problema

Quem assina um financiamento, um consignado ou um empréstimo pessoal raramente sabe se a taxa está na média do mercado ou muito acima dela. A informação para comparar existe: o Banco Central publica a taxa média de cada tipo de crédito todo mês, banco a banco, e o ranking de reclamações. Mas ninguém junta esses dados com o contrato que a pessoa tem na mão, escrito em letra miúda.

## O que o app faz

| | |
|---|---|
| **Raio-X do contrato** | Lê o PDF (inclusive escaneado), refaz a taxa real e o custo efetivo total (CET) e compara com a média do Banco Central do mesmo mês e com as outras instituições. Mostra em reais quanto a pessoa paga acima da média. |
| **Pontos de atenção** | CET declarado menor que o real, seguro embutido sem termo separado, tarifa sem serviço comprovado, IOF diferente da regra, consignado acima do teto do INSS ou da margem. Cada ponto traz a sua base (norma ou tema do STJ). |
| **Saídas fora da Justiça** | Simulação de portabilidade para instituições mais baratas e documentos prontos: cancelamento do seguro, estorno de tarifa, reclamação no SAC e no Consumidor.gov.br. |
| **Cartão de crédito** | Lê as faturas e confere o teto de juros e encargos do rotativo e do parcelamento da fatura (Lei 14.690/2023). |
| **É golpe?** | Reconhece os sinais dos golpes mais comuns contra quem está endividado (falsa revisão de juros, taxa antecipada, falsa central) e diz o que fazer, inclusive se a pessoa já pagou. |
| **Superendividamento** | Monta o plano de pagamento da Lei 14.181/2021, preservando o mínimo existencial, com as bases legais e o documento pronto. |
| **Mapa do Juro** | Quem cobra mais caro e quem é mais reclamado, com dados oficiais do Banco Central. |

<table>
<tr>
<td width="50%"><img src="docs/img/contrato-conferir.png" alt="Tela de conferência dos valores lidos do contrato"><br><sub><b>1. Confira:</b> a pessoa corrige o que a leitura errou antes de qualquer conta.</sub></td>
<td width="50%"><img src="docs/img/documento.png" alt="Documento de reclamação gerado a partir da análise"><br><sub><b>3. Aja:</b> o documento se monta com os dados do formulário; o texto não é editado à mão.</sub></td>
</tr>
</table>

<details>
<summary><b>2. Entenda:</b> o resultado completo do exemplo "Carro usado em financeira" (clique para abrir)</summary>
<br>
<img src="docs/img/contrato-resultado.png" alt="Resultado da análise: valor pago acima da média, gráficos, custo real, pontos de atenção e portabilidade" width="720">
</details>

<details>
<summary><b>É golpe?</b> e <b>Mapa do Juro</b> (clique para abrir)</summary>
<br>
<img src="docs/img/golpe.png" alt="Análise de uma mensagem de golpe com os sinais destacados" width="720">
<br><br>
<img src="docs/img/mapa.png" alt="Mapa do Juro: taxa de juros por reclamações por instituição" width="720">
</details>

---

## Como funciona

> **Princípio do projeto:** a inteligência artificial só **copia os números do contrato**. Todo cálculo sai de código determinístico e testado, com dados oficiais do Banco Central.
> O produto nunca diz que um contrato "é abusivo": mostra a régua do mercado e a base de cada ponto de atenção. O ponto de interrogação do nome é de propósito.

```
PDF ──► texto (PdfPig) ──► LLM (Claude Haiku): só extrai os campos ──► validação
                                                                         │
                                                          a pessoa confere e corrige
                                                                         │
        Banco Central: SGS (média), Olinda (por banco), reclamações ──► motor de cálculo (C#)
                                                                         │
                                         custo real · régua do mercado · pontos de atenção · saídas · documentos
```

- **Backend:** .NET 10 (minimal API). Matemática financeira própria: Price por dias corridos, TIR, CET pela Resolução CMN 3.517, IOF e teto do rotativo.
- **Frontend:** React 19 + Vite, com gráficos em SVG próprios.
- **Dados:** API SGS e Olinda do Banco Central, ao vivo, com cópia local para funcionar sem internet.
- **Deploy:** uma imagem Docker no Render, com a API servindo o front.

Detalhes em [docs/ARQUITETURA.md](docs/ARQUITETURA.md).

## Resultados medidos

Geramos 30 contratos de teste com problemas plantados e um gabarito de cada um, e medimos o caminho inteiro: PDF, leitura com IA, cálculo e pontos de atenção.

| O que foi medido | Resultado |
|---|---|
| Campos lidos certo nos 30 PDFs | **593 de 593** (100 %) |
| Campos lidos certo em 5 PDFs escaneados (lidos como imagem) | **102 de 102** (100 %) |
| Pontos de atenção (28 esperados) | precisão **100 %**, recall **100 %**: nenhum alarme falso, nenhum esquecido |
| Testes automáticos | **498** |

Relatórios completos: [extração](docs/avaliacao-extracao.md) · [escaneados](docs/avaliacao-escaneados.md) · [motor de cálculo](docs/avaliacao.md). Medido em 30/11/2026 com o `claude-haiku-5-5`. São contratos sintéticos, então o número vale para essa base de teste, não para qualquer contrato.

## Segurança e privacidade

- **O PDF não é gravado:** existe só durante a requisição.
- **Consentimento (LGPD):** antes de enviar o texto a um provedor externo de IA, a pessoa vê o aviso e precisa concordar.
- **Injeção de prompt:** um PDF pode trazer instruções escondidas para enganar a IA. O texto é higienizado, vai marcado como não confiável, a resposta é validada campo a campo e a pessoa é avisada. Testamos com o modelo real: os valores não mudaram.
- **Uso da versão pública:** limite por pessoa e teto diário, para a chave da IA não ser abusada. A chave fica só em variável de ambiente.

## Rodar localmente

Pré-requisitos: .NET 10 SDK e Node 20.19+ (ou 22.12+).

```bash
cd backend && dotnet run --project src/JuroAbusivo.Api      # API em http://localhost:5080
cd frontend && npm install && npm run dev                   # site em http://localhost:5173
```

Sem chave de IA, o app roda no modo **gabarito**: só os contratos de exemplo funcionam, e a tela avisa. Para ligar a leitura de qualquer PDF, rodar os testes, medir a extração ou publicar, veja o [guia de desenvolvimento](docs/DESENVOLVIMENTO.md).

```bash
cd backend && dotnet test                                   # 498 testes
```

## SEO e indexação

O comando `npm run build` em `frontend` gera o HTML das páginas públicas, o `robots.txt` e o `sitemap.xml` em `dist`. A imagem Docker já publica esses arquivos pela API .NET. Os dados de mercado continuam sendo carregados no navegador.

Ao adicionar uma rota em `App.tsx`, cadastre-a também em [seo.ts](frontend/src/seo.ts). Inclua uma descrição para páginas públicas. Rotas com apenas título recebem `noindex` e ficam fora do sitemap. Se o domínio mudar, atualize `origem` antes do build.

Após o deploy, confira o [robots.txt](https://juro-abusivo.onrender.com/robots.txt) e o [sitemap](https://juro-abusivo.onrender.com/sitemap.xml). Para acompanhar a indexação, verifique a propriedade do site no [Google Search Console](https://search.google.com/search-console) e no [Bing Webmaster Tools](https://www.bing.com/webmasters/) e envie o sitemap em cada painel.

## Estrutura

```
backend/src/       Financeiro (matemática), Core (análise e saídas), Mercado (Banco Central), Extracao (PDF + IA), Api
backend/tools/     Avaliação contra o gabarito e extração em lote
backend/tests/     xUnit
frontend/src/      React: uma página por rota
dados/sinteticos/  30 contratos e faturas fictícios (PDF, escaneados, gabarito e gerador em Python)
dados/mercado/     Taxas por instituição e índice de reclamações do Banco Central (cópia local)
docs/              Arquitetura, avaliações, contrato da API, guia de desenvolvimento, backlog e débito técnico
```

## Limites

Não é orientação jurídica. Não indicamos advogado e não ganhamos comissão. Nunca sugerimos parar de pagar. A taxa média do Banco Central é uma referência que a Justiça usa, não um teto. A portabilidade é simulada, porque a de verdade é pedida no banco de destino.

## Fontes de dados

- **Taxas médias:** Banco Central do Brasil, [SGS](https://www3.bcb.gov.br/sgspub/).
- **Taxas por instituição:** Banco Central do Brasil, API [Olinda](https://olinda.bcb.gov.br/olinda/servico/taxaJuros/versao/v2/aplicacao) de taxas de juros.
- **Reclamações:** Banco Central do Brasil, [Ranking de instituições por índice de reclamações](https://dadosabertos.bcb.gov.br/dataset/ranking-de-instituicoes-por-indice-de-reclamacoes), disponibilizado sob a licença [ODbL](https://opendatacommons.org/licenses/odbl/). O arquivo `dados/mercado/reclamacoes_bcb.json` é derivado dessa base e continua sob a ODbL.
- **Leis e normas:** textos oficiais do Planalto e do Banco Central, com links em cada tela.

## Equipe

- Arthur Gomes
- Pablo Ferreira
- Samuel Sena
- Saulo Silva

## Licença

Copyright (c) 2026 Arthur Gomes, Pablo Ferreira, Samuel Sena e Saulo Silva.

Código aberto sob a [GNU AGPL v3.0](LICENSE). Qualquer pessoa pode usar, estudar, modificar e redistribuir. Quem distribuir uma versão modificada, **ou oferecê-la como serviço pela internet**, precisa publicar o código-fonte dela sob a mesma licença e manter os créditos. Os dados do Banco Central seguem as licenças das fontes acima.
