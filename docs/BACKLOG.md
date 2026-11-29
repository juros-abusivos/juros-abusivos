# Backlog até a entrega (30/11/2026)

**Hoje:** qua 11/11. **Entrega:** dom 30/11. **Final presencial:** 12/12 em São Paulo.
**Congelar escopo:** sex 28/11. Depois disso, só correção de bug, pitch e vídeo.

Prioridade: **P0** a demo não existe sem isso · **P1** o que diferencia no júri · **P2** se sobrar tempo.

## Já pronto (esqueleto de 11/11)

- [x] Motor financeiro: taxa implícita, CET, IOF, Price por dias corridos, teto do rotativo, padrão da Res. 602
- [x] 15 regras de sinal, com 30/30 contratos e 100% de precisão e recall contra o gabarito
- [x] Régua de mercado: múltiplo da média, reais acima da média (total e até hoje), percentil entre os bancos
- [x] Portabilidade simulada e elegibilidade do Desenrola
- [x] Fontes SGS e Olinda com cache e fallback para a semente local
- [x] Extração via PdfPig + LLM compatível com OpenAI, com conferências anti-alucinação
- [x] API e frontend com o fluxo Envie → Confira → Entenda
- [x] 30 CCBs sintéticas em PDF (5 escaneadas), gabarito e gerador

---

## Pessoa 1 — Ingestão (extração e OCR)

| # | P | Tarefa | Pronto quando |
|---|---|---|---|
| 1-1 | P0 | Rodar `Extracao:Modo=llm` com Ollama ou Gemini nos 30 PDFs de `dados/sinteticos/pdf` | Os 30 PDFs extraem sem exceção. **Feito em 18/11** com `claude-haiku-5-5` (`--llm anthropic`): 30/30 em 18 s, ~150 mil tokens de entrada. Ponta a ponta (PDF → LLM → motor): 30/30 contratos corretos, precisão e recall de 100% nos 28 sinais. Ollama `qwen2.5:7b` na CPU deu 21/30 (contexto de 4k cortava o prompt) |
| 1-2 | P0 | Conferir se o `ExtratorTextoPdfPig` (remonta linhas por coordenada) gera texto legível para o LLM; ajustar a tolerância de linha | O texto da página 1 da CTR-002 mostra o quadro-resumo em ordem. **Feito** (`MontadorTexto`), validado com o PdfPig real nos 30 PDFs. Leitura serializada: em paralelo o PdfPig falhava nos primeiros PDFs |
| 1-3 | P0 | **Avaliação de extração:** modo `--extracao` na ferramenta de avaliação, comparando campo a campo com `contrato_impresso` | Tabela de acurácia por campo, que é a métrica do palco. **Feito em 18/11:** `Avaliacao --contratos <pasta>` analisa o que o LLM extraiu e mede campo a campo (`ComparadorExtracao`). Claude Haiku: 100% dos 593 campos, 30/30 contratos e sinais com 100% de precisão e recall. Relatório em `docs/avaliacao-extracao.md` |
| 1-4 | P1 | OCR para as 5 versões escaneadas: Tesseract (`por`) via CLI ou páginas como imagem para um LLM multimodal | CTR-002 escaneada passa pela mesma avaliação. **Feito em 18/11:** PDF sem texto vai inteiro para o Claude como documento (imagem de cada página). Os 5 escaneados: 5/5 corretos, 100% dos 102 campos, sinais com 100% de precisão e recall, ~4 s e ~5,5 mil tokens de entrada por contrato. Relatório em `docs/avaliacao-escaneados.md` |
| 1-5 | P1 | Detectar no texto a cláusula de capitalização. Hoje o gabarito deriva esse campo do que foi plantado. | CTR-010 sai com `capitalizacao_mensal_pactuada=false` vindo do LLM. **Feito:** o prompt pede o campo e a CTR-010 sai `false` nas rodadas de 17 e 18/11 |
| 1-6 | P2 | Ler o Registrato (PDF do SCR) para listar todas as dívidas do CPF | Lista de dívidas para o plano de superendividamento |

## Pessoa 2 — Motor financeiro e cartão (E3)

| # | P | Tarefa | Pronto quando |
|---|---|---|---|
| 2-1 | P0 | Estender o gerador Python com **faturas de cartão sintéticas** (6 meses, rotativo, parcelamento, juros, encargos) e gabarito | 10 faturas em PDF, com casos acima e abaixo do teto de 100%. **Feito:** 20 faturas em PDF e gabarito FAT-001 a FAT-003 |
| 2-2 | P0 | Modelo `FaturaExtraida` + `AnalisadorCartao`: teto de 100% (`Cartao.VerificarTeto`), padrão 3 em 6 (`Cartao.PadraoVulnerabilidade`) e custo de ficar no rotativo | Endpoint `/api/cartao/analisar` com testes. **Feito**, com `/api/cartao/extrair` e `/api/cartao/exemplos` |
| 2-3 | P1 | Simulador de troca: rotativo → parcelamento, crédito pessoal, consignado CLT ou portabilidade, com custo total de cada um lado a lado | Tabela "trocar para X economiza R$ Y". **Feito;** com o DT-02 resolvido, só recomenda saída que economiza |
| 2-4 | P1 | Plano de superendividamento (Lei 14.181): renda, despesas essenciais, mínimo existencial (R$ 600, configurável), proposta por credor, até 60 meses | Função pura + testes. **Feito:** `POST /api/superendividamento/plano`; bases legais conferidas em 29/11 (DT-04) |
| 2-5 | P2 | Trocar `double` por `decimal` nas somas de dinheiro | Avaliação continua 30/30 |

## Pessoa 3 — Dados do Banco Central e Mapa do Juro (E6)

| # | P | Tarefa | Pronto quando |
|---|---|---|---|
| 3-1 | P0 | **Confirmar a Olinda:** `curl "https://olinda.bcb.gov.br/olinda/servico/taxaJuros/versao/v2/odata/TaxasJurosDiariaPorInicioPeriodo?$top=50&$format=json"`. Ajustar os nomes de campo em `FontesBcb.cs` e as strings de `ModalidadesOlinda` | `/api/mercado/ranking?modalidade=aquisicao_veiculos&ano=2026&mes=10` devolve bancos reais. **Feito** |
| 3-2 | P0 | **Confirmar os códigos SGS** de cada modalidade (pessoal, INSS, CLT, servidor, rotativo, parcelado, cheque especial) e preencher `SeriesSgs` com a unidade correta | `/api/mercado/media` vem do SGS para todas as modalidades. **Feito:** séries mensais oficiais de oito modalidades |
| 3-3 | P0 | Trocar as médias da semente (números de terceiros, arredondados) pelas oficiais e regerar o gabarito. Se mudar algum sinal, revisar o caso | `dados/sinteticos/referencias_mercado.json` só com fonte oficial. **Feito**, gabarito regenerado |
| 3-4 | P1 | Substituir o ranking fictício de `dados/mercado` pela Olinda real dos meses da demo e commitar o cache | A tela de resultado deixa de mostrar "ranking fictício". **Feito:** rankings oficiais da Olinda versionados em `dados/mercado` |
| 3-5 | P2 | E6 — tela "quem cobra mais caro e é mais reclamado": Olinda + Ranking de Reclamações do BC | Uma tela para o slide de impacto. **Feito:** Mapa do Juro, com o índice de reclamações do BC |

## Pessoa 4 — Saídas (E4), frontend e pitch

| # | P | Tarefa | Pronto quando |
|---|---|---|---|
| 4-1 | P0 | **Verificar a situação do Desenrola 2.0** (houve prorrogação depois de 31/08/2026?) e ajustar `Desenrola:PrazoAdesao` | A tela diz a verdade sobre o programa. **Feito em 28/11:** não houve prorrogação depois de 31/08/2026 (MP perdeu a validade). `GET /api/saidas/desenrola` informa a situação, e a tela de saídas mostra "adesão encerrada" no lugar do formulário. Rever `Desenrola:PrazoAdesao` se o governo reabrir |
| 4-2 | P0 | **Documento pronto:** pedido de cancelamento do seguro e estorno para SAC e ouvidoria, e texto para o Consumidor.gov.br, com o cálculo anexado (PDF) | CTR-002 → PDF baixável em 1 clique. **Backend feito em 28/11:** `POST /api/documentos` gera os 6 tipos (`Core/Saidas/Documentos.cs`, testes em `DocumentosApiTests`); o PDF sai do navegador. Mocks do navegador removidos: todas as telas usam a API |
| 4-3 | P0 | Polir o frontend: estados de carregamento, mobile, gráfico "sua parcela × parcela na média" | Demo fluida no celular. **Feito em 28/11:** gráfico "Sua parcela × parcela na média" no resultado; tabelas já rolam no celular e as telas já têm carregamento. Falta conferir num celular de verdade |
| 4-4 | P1 | Plano de superendividamento em PDF (usa 2-4) para levar ao Procon ou à Defensoria | Família fictícia com 4 dívidas → PDF. **Feito:** documento `plano_superendividamento`, com base legal e links oficiais |
| 4-5 | P1 | E5 — detector de golpe da revisional: regras sobre a mensagem colada (pagamento antecipado, "pare de pagar", promessa de resultado) | 3 mensagens de exemplo → alertas. **Feito;** em 29/11 ganhou 14 sinais, tipo provável de golpe, o que fazer por alerta e "se já pagou" (sem LLM) |
| 4-6 | P0 | Deploy (Azure App Service ou Render para a API + Vercel ou Static Web Apps para o front) e vídeo da demo | URL pública estável até 28/11. **Preparado em 28/11:** `Dockerfile` (a API serve o front) e `render.yaml`, testados localmente com o build de produção. **No ar desde 28/11:** https://juro-abusivo.onrender.com/ (Render, imagem única). Falta gravar o vídeo |
| 4-7 | P0 | Pitch: problema (183 mil queixas/ano sobre cálculo de juros) → demo da CTR-002 → métricas da avaliação → "o banco vai mostrar em 2027; a gente mostra hoje" | Ensaiado 3 vezes |

## Calendário sugerido

| Semana | Foco | Marco |
|---|---|---|
| 11–16/11 | Itens P0 de dados reais (1-1 a 1-3, 3-1 a 3-3, 4-1) | Extração medida e BC real |
| 17–23/11 | E3 cartão (2-1 a 2-3), documentos (4-2), OCR (1-4) | Demo completa de ponta a ponta |
| 24–28/11 | P1 restantes, deploy, métricas finais | **Congelar escopo no dia 28/11** |
| 29–30/11 | Vídeo, pitch e submissão | Entrega |

## Regras do time

- `dotnet test` e a avaliação verdes antes de cada merge na `main`.
- Mudou o prompt? Rode a avaliação de extração (1-3) e cole a tabela no PR.
- Nenhum texto do produto diz "abusivo", "ilegal" ou "você vai ganhar".
- Chave de API só em variável de ambiente.
