# Juro Abusivo?

Hack Brasil 2026 · trilha Pagamentos & Finanças

O usuário envia o contrato de crédito. O app lê o documento, recalcula o custo real e compara com a média do Banco Central e com os outros bancos. Também aponta encargos suspeitos e mostra a saída mais barata fora da Justiça.

> **Princípio do projeto:** o LLM só **extrai** e **explica**. Todo número sai de código determinístico e testado.
> O produto nunca diz "é abusivo": mostra a régua de mercado e a base de cada ponto de atenção.

## Rodando

Pré-requisitos: .NET 10 SDK (LTS, suporte até nov/2028) e Node 20+. A versão do SDK fica fixada em `backend/global.json`.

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

O front cobre todas as telas: Início, Meu contrato, Cartão, Saídas, Plano de superendividamento, É golpe?, Mapa do Juro e Documento pronto. As APIs que o backend ainda não tem (cartão, documentos, superendividamento, golpe e reclamações do Mapa) rodam como mock no navegador, e a tela avisa "Resultado simulado". O contrato de cada uma, para o backend implementar, está em `docs/API-FRONT.md`. Quando um grupo ficar pronto no backend:

```bash
VITE_APIS_REAIS=cartao,documentos npm run dev    # ou VITE_APIS_REAIS=todas
```

### Testes e avaliação

```bash
cd backend
dotnet test                                     # 107 testes; 90 deles comparam com o gabarito dos 30 contratos
dotnet run --project tools/JuroAbusivo.Avaliacao -- --md ../docs/avaliacao.md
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

A chave vai na variável de ambiente `JURO_LLM_API_KEY`. **Nunca commite a chave.**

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
dados/mercado/                 Ranking por instituição FICTÍCIO para demo offline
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
| GET | `/api/exemplos`, `/api/exemplos/{id}` | Contratos sintéticos para a demo |

JSON em `snake_case`, com enums como `"aquisicao_veiculos"`.

## Pendências conhecidas (ver `docs/BACKLOG.md`)

- **Olinda e SGS não foram chamados de verdade:** o ambiente onde o esqueleto foi gerado bloqueia o BC. Os nomes de campo e de modalidade da Olinda seguem a documentação e precisam ser confirmados. Só a série SGS 20749 (veículos) está confirmada. Enquanto isso, a API cai para a semente local sem quebrar.
- **Desenrola 2.0:** a adesão estava prorrogada até 31/08/2026. Confirmar se houve nova prorrogação. Se não houve, a regra já responde "prazo encerrado".
- **Ranking por banco em `dados/mercado` é fictício.** Substituir pela Olinda real antes da final.
- **Extração real e OCR** ainda não foram medidos. É o item P1 do backlog.

## Limites (não negociáveis)

Não é orientação jurídica. Não indicamos advogado e não ganhamos comissão. Nunca sugerimos parar de pagar. O PDF não é gravado em disco. A portabilidade é simulada, porque a real exige instituição autorizada pelo BC.
