# Juro Abusivo?

Hack Brasil 2026 · trilha Pagamentos & Finanças

O usuário envia o contrato de crédito. O app lê o documento, recalcula o custo real e compara com a média do Banco Central e com os outros bancos. Também aponta encargos suspeitos e mostra a saída mais barata fora da Justiça.

> **Princípio do projeto:** o LLM só **extrai** e **explica**. Todo número sai de código determinístico e testado.
> O produto nunca diz "é abusivo": mostra a régua de mercado e a base de cada ponto de atenção.

## Rodando

Pré-requisitos: .NET 10 SDK (LTS, suporte até nov/2028) e Node 20.19+ ou 22.12+ (exigência do Vite 8; com Node 22.9 o `npm install` pula o binário do rolldown e o build falha com "Cannot find native binding"). A versão do SDK fica fixada em `backend/global.json`.

```bash
# API em http://localhost:5080
cd backend
dotnet run --project src/JuroAbusivo.Api

# Frontend em http://localhost:5173 (repassa /api para a API)
cd frontend
npm install
npm run dev
```

Abra http://localhost:5173. Em **Meu contrato**, escolha "Carro usado em financeira" (CTR-002): é o fluxo da demo, com seguro embutido, CET escondido e o documento de cancelamento pronto.

### Frontend e mocks

O front cobre todas as telas: Início, Meu contrato, Cartão, Saídas, Plano de superendividamento, É golpe?, Mapa do Juro e Documento pronto. Todas usam a API. O Mapa do Juro combina taxas da Olinda com o índice trimestral de reclamações do Banco Central. O contrato de cada API está em `docs/API-FRONT.md`.

Cartão, documentos, superendividamento e golpe ainda têm um mock no navegador, para mexer na tela sem depender do backend. Com o mock ligado, a tela avisa "Resultado simulado". Contratos, mercado e mapa sempre precisam da API.

```bash
npm run dev                                    # tudo na API
VITE_APIS_MOCK=cartao,golpe npm run dev        # força o mock de alguns grupos (ou VITE_APIS_MOCK=todas)
```

### Testes e avaliação

```bash
cd backend
dotnet test                                     # 107 testes; 90 deles comparam com o gabarito dos 30 contratos
dotnet run --project tools/JuroAbusivo.Avaliacao -- --md ../docs/avaliacao.md
```

Para medir a extração de verdade, aponte a avaliação para a pasta `contrato/` de uma rodada da `ExtracaoLote`. O relatório passa a ter a análise feita sobre o que o LLM extraiu e a acurácia campo a campo contra o gabarito: geral, campos que entram no cálculo, campos que decidem sinais e identificação.

```bash
dotnet run --project tools/JuroAbusivo.Avaliacao -- ../dados/sinteticos --contratos ../dados/extracao/<rodada>/contrato --md ../docs/avaliacao-extracao.md
```

A avaliação gera a tabela que vai para o palco. Hoje o resultado é **30/30 contratos corretos** e **100% de precisão e recall** nos 28 sinais esperados. Ela sai com exit code 1 se algo regredir.

### Extração com LLM de verdade

Por padrão, `Extracao:Modo = "gabarito"`: um upload com `CTR-xxx` no nome devolve o contrato do gabarito. Assim front e análise funcionam sem LLM. Para extrair de verdade:

```jsonc
// backend/src/JuroAbusivo.Api/appsettings.json
"Extracao": { "Modo": "llm" },
"Llm": { "BaseUrl": "http://localhost:11434/v1/", "Modelo": "qwen2.5:7b" }   // Ollama local (contrato não sai da máquina)
// ou Gemini, camada gratuita:
// "Llm": { "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai/", "Modelo": "gemini-2.5-flash" }
```

Para usar o Claude no app, troque o provedor (pode ser por variável de ambiente, sem editar o arquivo):

```powershell
$env:JURO_LLM_API_KEY = "sk-ant-..."     # chave da Anthropic (platform.claude.com)
$env:Extracao__Modo = "llm"
$env:Llm__Provedor = "anthropic"
$env:Llm__BaseUrl = "https://api.anthropic.com/"
$env:Llm__Modelo = "claude-haiku-5-5"
```

A chave vai na variável de ambiente `JURO_LLM_API_KEY` (com o provedor Anthropic, `ANTHROPIC_API_KEY` também serve). **Nunca commite a chave.** Com um provedor na nuvem, o texto do contrato sai da máquina: tudo bem para os PDFs sintéticos; com contrato real, avise o usuário na tela (LGPD).

#### Extração em lote (os 30 PDFs)

`tools/JuroAbusivo.ExtracaoLote` roda o pipeline inteiro (PdfPig → montagem do texto → LLM → normalização) e grava tudo em `dados/extracao/<data-hora>/` (fora do git): `texto/` (o que o LLM recebeu), `resposta/` (a resposta bruta), `contrato/` (o JSON normalizado e os avisos) e `resumo.md`.

```bash
cd backend
# 1) Só o texto, sem LLM: confira se o quadro-resumo sai em ordem
dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --so-texto

# 2) Ollama local
ollama pull qwen2.5:7b
OLLAMA_CONTEXT_LENGTH=16384 ollama serve        # o contexto padrão corta o prompt (~4k tokens)
dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm openai --modelo qwen2.5:7b

# 3) Claude (Anthropic), o recomendado: exporte JURO_LLM_API_KEY com a chave da Anthropic antes
dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm anthropic --paralelo 4
#    padrão claude-haiku-5-5; para mais precisão: --modelo claude-sonnet-5-5; para gastar menos: --esforco low

# 4) Gemini: exporte JURO_LLM_API_KEY antes
dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm openai \
  --base-url https://generativelanguage.googleapis.com/v1beta/openai/ --modelo gemini-2.5-flash --paralelo 2

# Outras opções: --apenas CTR-002,CTR-010   --sem-json-mode   --timeout 300
#                --textos <pasta com CTR-xxx.txt> (pula o PDF)   --llm gabarito (testa o encanamento)
```

**PDFs escaneados (sem camada de texto):** com `--llm anthropic`, o PDF vai inteiro para o Claude, que lê cada página como imagem. O app faz o mesmo com `Llm:Provedor = anthropic`. Os provedores só de texto (Ollama, Gemini pela API da OpenAI) devolvem "sem texto".

```bash
dotnet run --project tools/JuroAbusivo.ExtracaoLote -- --llm anthropic --escaneados
dotnet run --project tools/JuroAbusivo.Avaliacao -- ../dados/sinteticos --contratos ../dados/extracao/<rodada>/contrato --so-extraidos
```

O texto entregue ao LLM não é o texto cru do PdfPig. `MontadorTexto` agrupa as palavras em linhas pela coordenada, separa rótulo e valor com ` | `, junta rótulos quebrados em duas linhas, remove cabeçalho e rodapé repetidos e resume a planilha de parcelas (primeiras 3 linhas, marcador, última). Isso reduz o texto de ~8,5k para ~5,7k caracteres (~1,6k tokens) e mantém 100% dos valores do gabarito. Depois, `NormalizadorResposta` conserta o que modelos pequenos erram: cercas de código, números pt-BR em string, datas dd/mm/aaaa, modalidade por extenso, nomes de tarifa. Se ainda faltar campo obrigatório, o extrator tenta de novo uma vez, mostrando o erro ao modelo.

## Estrutura

```
backend/
  src/JuroAbusivo.Financeiro   Matemática pura: Price por dias corridos, TIR, CET (Res. 3.517), IOF, teto do rotativo
  src/JuroAbusivo.Core         Modelo do contrato, análise (E1), sinais (E2), saídas (E4: portabilidade, Desenrola)
  src/JuroAbusivo.Mercado      Banco Central: SGS (média), Olinda (por banco), semente local, cache, fallback
  src/JuroAbusivo.Extracao     PDF → texto (PdfPig) → LLM (qualquer API compatível com OpenAI) → JSON validado
  src/JuroAbusivo.Api          Minimal API
  tools/JuroAbusivo.Avaliacao  Roda o motor nos 30 contratos e compara com o gabarito
  tests/JuroAbusivo.Testes     xUnit
frontend/src/api               Cliente da API: real.ts (endpoints existentes) + mocks/ (os que faltam)
frontend/src/paginas           Uma tela por rota; componentes/graficos.tsx tem os gráficos em SVG
dados/sinteticos/              30 CCBs fictícias (PDF, 5 escaneadas, gabarito JSON/CSV, gerador Python)
dados/mercado/                 Ranking oficial da Olinda por instituição e período para demo offline
docs/                          Arquitetura, backlog por pessoa e API-FRONT.md (contrato dos mocks)
```

## Endpoints

| Método | Rota | O que faz |
|---|---|---|
| POST | `/api/extrair` | multipart `arquivo` (PDF) → campos extraídos + avisos |
| POST | `/api/analisar` | `{ contrato, data_referencia? }` → custo real, régua de mercado, sinais |
| POST | `/api/saidas/portabilidade` | `{ contrato }` → saldo devedor e ofertas mais baratas (simulação) |
| POST | `/api/saidas/desenrola` | `{ divida, renda_mensal }` → elegível ou motivos |
| GET | `/api/mercado/media?modalidade=&ano=&mes=` | Média da modalidade no mês |
| GET | `/api/mercado/ranking?modalidade=&ano=&mes=` | Taxa por instituição |
| GET | `/api/mapa?modalidade=&ano=&mes=` | Taxas e índice de reclamações por instituição |
| GET | `/api/exemplos`, `/api/exemplos/{id}` | Contratos sintéticos para a demo |

JSON em `snake_case`, com enums como `"aquisicao_veiculos"`.

## Pendências conhecidas (ver `docs/BACKLOG.md`)

- **Médias do SGS.** A série 20749 (veículos, % a.a.) está configurada. As demais modalidades usam as referências locais até a integração das séries mensais.
- **Médias do SGS.** A API usa as séries mensais oficiais de oito modalidades. A semente guarda os meses dos contratos da demo e setembro de 2026, último mês publicado na consulta de 23/11/2026. Para meses mais recentes sem publicação, a resposta identifica o mês da média usada como aproximação.
- **Desenrola:** o 2.0 acabou em 31/08/2026 (a MP 1.355 perdeu a eficácia). O 3.0 (MP 1.393, até 04/03/2027) ainda não tem adesão do consumidor; a tela de Saídas só informa. Conferido em 24/11 nas páginas do Congresso e do Senado; conferir de novo antes da final.
- **Cobertura do ranking offline.** O arquivo em `dados/mercado` contém o primeiro período com início em cada mês disponível da demo para cinco modalidades de pessoa física. A cobertura inclui novembro de 2025 e os meses de junho a outubro de 2026. A consulta à Olinda em 23/11/2026 retornou uma lista vazia para novembro de 2026.
- **Extração real e OCR** ainda não foram medidos. É o item P1 do backlog.

## Limites (não negociáveis)

Não é orientação jurídica. Não indicamos advogado e não ganhamos comissão. Nunca sugerimos parar de pagar. O PDF não é gravado em disco. A portabilidade é simulada, porque a real exige instituição autorizada pelo BC.
