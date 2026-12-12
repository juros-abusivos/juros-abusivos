# Guia de desenvolvimento

Como rodar, testar, medir a extração e publicar o Juro Abusivo?. A visão geral do projeto está no [README](../README.md); a arquitetura, em [ARQUITETURA.md](ARQUITETURA.md).

## Rodando localmente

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

### Frontend

Todas as telas chamam a API: não há mais respostas simuladas no navegador. O Mapa do Juro combina taxas da Olinda com o índice trimestral de reclamações do Banco Central. O contrato de cada endpoint está em [`API-FRONT.md`](API-FRONT.md).

### Deploy (uma imagem só)

O `Dockerfile` da raiz compila o front e o coloca em `wwwroot`, e a API serve tudo na mesma origem: as rotas do front, `/api/*` e os dados sintéticos e de mercado. Não precisa de CORS nem de uma segunda hospedagem.

```bash
docker build -t juro-abusivo .
docker run -p 8080:8080 juro-abusivo        # http://localhost:8080
```

No Render: **New → Blueprint** apontando para este repositório. O `render.yaml` cria o serviço Docker com health check em `/api/saude`. O plano gratuito dorme depois de 15 minutos sem acesso: a primeira requisição depois disso demora até 1 minuto. O `render.yaml` liga a extração com o Claude (`Extracao__Modo = llm`, `claude-haiku-5-5`). A chave `JURO_LLM_API_KEY` tem `sync: false`: o Render pede o valor no painel ao sincronizar o Blueprint, e ela nunca vai para o git. Como a URL é pública, a leitura de PDF tem limites (seção `LimiteLeitura` do `appsettings.json`, ver `LimiteLeitura.cs`): 30 PDFs por IP por hora (`PdfsPorIpPorHora`; um lote de 12 faturas conta 12), 20 envios por IP por hora (`PorIpPorHora`), um teto diário global de 300 leituras (`PorDia`), páginas por PDF (contrato 40, fatura 10, escaneado 20) e uma leitura de PDF por vez, com espera máxima de 10 s (depois, 503). O PDF escaneado gasta uma leitura a cada 5 páginas. O arquivo é validado antes: um arquivo que não é PDF não gasta cota. O IP do usuário vem do `CF-Connecting-IP` só quando `LimiteLeitura__ConfiarCabecalhosCloudflare` é `true` (o `render.yaml` liga; sem valor, liga sozinho quando a variável `RENDER` existe). Fora do Cloudflare, deixe desligado: o cliente poderia inventar o cabeçalho. Defina também um limite de gasto na Console da Anthropic. Para voltar ao modo sem custo, troque `Extracao__Modo` para `gabarito`: o site passa a mostrar o aviso de demonstração e só aceita os exemplos.

### Testes e avaliação

```bash
cd backend
dotnet test                                     # 518 testes (gabarito dos 30 contratos, faturas, API, segurança da IA, limite de uso, golpe e bases legais)
dotnet run --project tools/JuroAbusivo.Avaliacao -- --md ../docs/avaliacao.md
```

Para medir a extração de verdade, aponte a avaliação para a pasta `contrato/` de uma rodada da `ExtracaoLote`. O relatório passa a ter a análise feita sobre o que o LLM extraiu e a acurácia campo a campo contra o gabarito: geral, campos que entram no cálculo, campos que decidem sinais e identificação.

```bash
dotnet run --project tools/JuroAbusivo.Avaliacao -- ../dados/sinteticos --contratos ../dados/extracao/<rodada>/contrato --md ../docs/avaliacao-extracao.md
```

Hoje o resultado é **30/30 contratos corretos** e **100% de precisão e recall** nos 28 sinais esperados. Ela sai com exit code 1 se algo regredir.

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

A chave vai na variável de ambiente `JURO_LLM_API_KEY` (com o provedor Anthropic, `ANTHROPIC_API_KEY` também serve). **Nunca commite a chave.** Com um provedor na nuvem, o texto do contrato sai da máquina. Por isso as telas de envio avisam e pedem consentimento antes do upload (LGPD). O PDF é tratado como dado não confiável: a defesa contra injeção de prompt está em [`ARQUITETURA.md`](ARQUITETURA.md), na seção "Segurança da IA".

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
frontend/src/api               Cliente da API (index.ts, real.ts) e tipos espelhando os records C#
frontend/src/paginas           Uma tela por rota; componentes/graficos.tsx tem os gráficos em SVG
dados/sinteticos/              30 CCBs fictícias (PDF, 5 escaneadas, gabarito JSON/CSV, gerador Python)
dados/mercado/                 Ranking oficial da Olinda por instituição e período para demo offline
docs/                          Arquitetura, backlog por pessoa e API-FRONT.md (contrato da API com o front)
```

## Endpoints

| Método | Rota | O que faz |
|---|---|---|
| POST | `/api/extrair` | multipart `arquivo` (PDF) → campos extraídos + avisos |
| POST | `/api/analisar` | `{ contrato, data_referencia? }` → custo real, régua de mercado, sinais |
| POST | `/api/saidas/portabilidade` | `{ contrato }` → saldo devedor e ofertas mais baratas (simulação) |
| GET | `/api/saidas/desenrola` | Situação do programa: `{ aberto, prazo_adesao, verificado_em }` |
| POST | `/api/saidas/desenrola` | `{ divida, renda_mensal }` → elegível ou motivos |
| POST | `/api/documentos` | `{ tipo, contrato?, analise?, cartao?, plano? }` → texto do documento pronto |
| GET/POST | `/api/cartao/exemplos`, `/api/cartao/extrair`, `/api/cartao/analisar` | Faturas do cartão: exemplos, extração e análise do teto |
| POST | `/api/superendividamento/plano` | Plano de pagamento da Lei 14.181 |
| POST | `/api/golpe/analisar` | `{ mensagem }` → alertas de golpe da revisional |
| GET | `/api/mercado/media?modalidade=&ano=&mes=` | Média da modalidade no mês |
| GET | `/api/mercado/ranking?modalidade=&ano=&mes=` | Taxa por instituição |
| GET | `/api/mapa?modalidade=&ano=&mes=` | Taxas e índice de reclamações por instituição |
| GET | `/api/exemplos`, `/api/exemplos/{id}` | Contratos sintéticos para a demo |
| GET | `/api/saude` | Modo de extração (`gabarito` ou `llm`), se o LLM é externo e qual o provedor |

JSON em `snake_case`, com enums como `"aquisicao_veiculos"`.

## Limitações conhecidas

- **Médias do SGS.** A API usa as séries mensais oficiais de oito modalidades. A semente guarda os meses dos contratos da demo e setembro de 2026, último mês publicado na consulta de 23/11/2026. Para meses mais recentes sem publicação, a resposta identifica o mês da média usada como aproximação.
- **Desenrola 2.0:** a adesão de pessoas físicas terminou em 31/08/2026 e, até 28/11/2026, não houve nova prorrogação. A tela de saídas diz que o programa encerrou e aponta outras saídas. Se reabrir, mude `Desenrola:PrazoAdesao` e `Desenrola:VerificadoEm`.
- **Desenrola 3.0:** criado pela MP 1.393 (25/09/2026, vigente até 04/03/2027), ainda sem adesão do consumidor; a renegociação com as pessoas está prevista para fevereiro de 2027. A tela de Saídas só informa. Fontes conferidas em 24/11 no Congresso e no Senado.
- **Cobertura do ranking offline.** O arquivo em `dados/mercado` contém o primeiro período com início em cada mês disponível da demo para cinco modalidades de pessoa física. A cobertura inclui novembro de 2025 e os meses de junho a outubro de 2026. A consulta à Olinda em 23/11/2026 retornou uma lista vazia para novembro de 2026.
- **Extração de faturas** ainda não foi medida com um LLM de verdade (DT-03). A de contratos e a dos escaneados já foram (`docs/avaliacao-extracao.md`, `docs/avaliacao-escaneados.md`).
