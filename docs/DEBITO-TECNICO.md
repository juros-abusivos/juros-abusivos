# Débito técnico

Problemas conhecidos que não bloqueiam a entrega, mas precisam de decisão do time. Cada item diz o que é, o risco, as opções e o que se recomenda. Quando um item for resolvido, mova-o para "Resolvidos", com a data e o commit.

| ID | Assunto | Risco | Status |
|---|---|---|---|
| DT-01 | Valores absurdos derrubam a API (500) depois da troca para `decimal` | Médio | Aberto, aguardando decisão |
| DT-02 | No caso FAT-001, toda saída do cartão custa mais que ficar no rotativo | Alto (demo) | Resolvido em 28/11/2026 |
| DT-03 | Extração de faturas não foi medida com um LLM de verdade | Médio | Aberto |
| DT-04 | Bases legais do plano de superendividamento não foram conferidas no texto da lei | Médio | Resolvido em 29/11/2026 |
| DT-05 | Ferramentas de lote e de avaliação não conhecem faturas | Baixo | Aberto |
| DT-06 | `dotnet run` da API falha no Windows com Smart App Control | Baixo | Aberto |
| DT-07 | Front não mostra `fora_do_plano` (plano) nem `metodo` (extração de faturas) | Baixo | Resolvido em 23/11/2026 |
| DT-08 | Gerador de PDFs depende de caminhos de Linux (fonte da marca d'água e Chrome) | Baixo | Aberto |
| DT-09 | README desatualizado (contagem de testes) | Baixo | Resolvido em 29/11/2026 |
| DT-10 | Comentário de `Taxas.R2` diz que arredonda igual ao Python, mas não arredonda | Baixo | Aberto |
| DT-11 | Prompt com as regras de segurança ainda não medido com o LLM de verdade | Médio | Resolvido em 30/11/2026 |

---

## DT-01 · Valores absurdos derrubam a API depois da troca para `decimal`

**Registrado em:** 18/11/2026 · **Origem:** tarefa 2-5 do backlog ("trocar `double` por `decimal` nas somas de dinheiro").

**Código:** branch `debito_tecnico/DT-01/valores_em_decimal`, criada a partir de `arthurdebellis/feat/cartao-superendividamento` e ainda sem PR. Se o time aprovar, falta aplicar a opção escolhida abaixo e abrir o PR.

### Contexto

A tarefa 2-5 foi feita com escopo reduzido, por decisão de 18/11. Um auxiliar novo, `Financeiro/Dinheiro.cs` (`Somar`, `Subtrair`, `Multiplicar`), faz em `decimal` só as contas de dinheiro com dinheiro e arredonda em centavos. Taxas, TIR, CET, Price e IOF continuam em `double`, porque usam potência e busca de raiz, que o `decimal` não tem. Os modelos também continuam em `double`.

Onde o auxiliar passou a ser usado:

| Arquivo | Conta |
|---|---|
| `Core/Analise/AnalisadorContrato.cs` | total pago previsto; "pago acima da média" (total e até a data de referência) |
| `Core/Saidas/Portabilidade.cs` | economia mensal e total |
| `Extracao/ExtratorContrato.cs` | conferência "liberado + tarifas + seguro + IOF" |
| `Core/Analise/AnalisadorCartao.cs` | encargos acumulados, excedente do teto, saldo atual, custo e economia das saídas |
| `Core/Saidas/Superendividamento.cs` | parcelas atuais, saldo do plano, disponível, soma das propostas |

### Avaliação de impacto (18/11/2026)

**Resultados: nenhuma mudança.** A saída completa do motor foi gravada antes e depois da troca e comparada campo a campo: 2.093 resultados, 0 diferenças.

| Grupo | Resultados alterados |
|---|---|
| 30 contratos (análise, portabilidade e conferência da extração) | 0 de 90 |
| 3 conjuntos de faturas do gabarito | 0 de 3 |
| Planos de superendividamento aleatórios, com centavos | 0 de 1.000 |
| Cartões aleatórios, com centavos | 0 de 1.000 |

A avaliação continuou 30/30, com 100% de precisão e recall, e o relatório saiu idêntico linha a linha. Todos os 334 testes passam. A mudança é **preventiva**: com valores reais em centavos, o arredondamento do `double` já acertava. O ganho aparece em somas longas (1.000 × R$ 0,10 em `double` não dá R$ 100,00 exatos) e em casos de meio centavo (2,675 agora arredonda para 2,68, como o gerador Python; antes dava 2,67).

**Time: sem conflito.** A `main` não andou desde a base da branch, e nenhuma outra branch remota toca os arquivos alterados. A mudança é de uma linha em arquivos de outras áreas: `AnalisadorContrato.cs` e `Portabilidade.cs` (motor de contratos e saídas) e `ExtratorContrato.cs` (Pessoa 1). Vale avisar no PR.

**Desempenho, API e front:** sem impacto. São poucas somas por requisição, e os campos continuam números no JSON.

### O problema

A conversão de `double` para `decimal` lança `OverflowException` para valores acima de ~7,9 × 10²⁸ (e para NaN ou infinito). O `double` aceitava esses valores e devolvia um número absurdo, mas não quebrava. Teste com 10³⁰ nos endpoints:

| Pedido | Antes da troca | Depois da troca |
|---|---|---|
| `POST /api/superendividamento/plano` com `renda_mensal` = 10³⁰ | 200 | **500** |
| `POST /api/superendividamento/plano` com `saldo` = 10³⁰ | 200 | **500** |
| `POST /api/cartao/analisar` com `juros_rotativo` = 10³⁰ | 200 | **500** |
| `POST /api/cartao/analisar` com `total` = 10³⁰ | 200 | **500** |

`POST /api/analisar` e `POST /api/saidas/portabilidade` passam pelo mesmo caminho e provavelmente também quebram (não testado).

### Por que importa

Ninguém digita 10³⁰, mas um erro de extração do LLM (um número lido sem a vírgula, por exemplo) pode gerar um valor absurdo. Um 500 derruba a tela; um número estranho aparece na conferência e o usuário corrige.

### Opções

| Opção | O que faz | Prós | Contras |
|---|---|---|---|
| A. Fallback no `Dinheiro` | Fora do alcance do `decimal`, volta para a conta em `double` (comportamento anterior) | ~3 linhas em um arquivo, mais um teste; nenhum endpoint muda | O número absurdo continua passando |
| B. Validar limite na entrada | Valores em reais acima de um teto plausível (por exemplo, R$ 1 bilhão) respondem 400 com mensagem clara | Melhor para o usuário; pega erro de extração cedo | Mexe na validação de todos os endpoints (de várias pessoas); é preciso escolher o teto |
| C. A e B | Fallback agora, validação depois | Remove o 500 já; a validação entra com calma | Duas mudanças |

### Recomendação

**C:** aplicar A antes de commitar a tarefa 2-5, e abrir B como tarefa separada depois do congelamento de escopo (28/11), combinando o teto com quem cuida de cada endpoint.

### Decisão

Pendente: levar ao time.

---

## DT-02 · No caso FAT-001, toda saída do cartão custa mais que ficar no rotativo

**Registrado em:** 18/11/2026 · **Onde:** `Core/Analise/AnalisadorCartao.cs` (regra herdada do antigo mock do navegador, removido em 28/11).

**O problema.** No FAT-001 (rotativo-longo), o teto de 100% já foi atingido. A referência "continuar no rotativo" então não soma novos juros e custa só o saldo: R$ 3.868,74. As saídas são Price em 12 meses sobre esse saldo e ficam todas mais caras:

| Saída | Custo total | "Economia" |
|---|---|---|
| Continuar no rotativo (referência) | R$ 3.868,74 | — |
| Consignado CLT | R$ 4.875,24 | −R$ 1.006,50 |
| Crédito pessoal em banco mais barato (**recomendada**) | R$ 5.004,24 | −R$ 1.135,50 |
| Crédito pessoal (média) | R$ 5.665,68 | −R$ 1.796,94 |
| Parcelamento da fatura | R$ 6.604,56 | −R$ 2.735,82 |

A tela pode parecer recomendar que a pessoa pague R$ 1.135,50 a mais. O FAT-001 é o caso mais forte de cartão para a demo.

**Opções.**
- Quando o teto já foi atingido, destacar a contestação dos encargos acima do teto (o documento `contestacao_cartao` já existe no plano do front) e não recomendar troca de dívida.
- Só marcar `recomendada` em saída com economia positiva; se nenhuma tiver, não recomendar nenhuma.
- Comparar as saídas com o rotativo sem o teto, deixando claro na tela que o teto já protege a pessoa.

**Recomendação:** as duas primeiras juntas. Decisão de produto: levar a quem cuida do front e do pitch.

**Resolvido em 28/11/2026** (branch `pablo/feat/documentos`), com as duas primeiras opções juntas. Agora `recomendada` só marca saída com economia positiva, no analisador, no mock e no gerador; no gabarito, só o FAT-001 mudou e ficou sem recomendada. Sem recomendada e com o teto atingido, a tela do cartão abre a seção de saídas dizendo que trocar de dívida não compensa e aponta para a contestação do excedente.

---

## DT-03 · Extração de faturas não foi medida com um LLM de verdade

**Registrado em:** 18/11/2026 · **Onde:** `Extracao/PromptFatura.cs`, `NormalizadorFatura.cs`, `ExtratorFaturas.cs`.

**O que existe.** Um teste de ponta a ponta sem rede (`ExtracaoFaturasPdfTests`) passa os 20 PDFs por PdfPig, `MontadorTexto` e um "LLM" de teste que só copia o texto dos rótulos. O resultado é idêntico ao gabarito. Isso prova que os PDFs carregam todos os campos e que as convenções do código estão certas.

**O que falta.** Medir o prompt num modelo real. O ambiente em que a extração foi escrita não tinha chave de API nem Ollama. Sem essa medida, não há número de acurácia para o palco, como já existe para os contratos (100% dos 593 campos).

**Como medir:** definir `JURO_LLM_API_KEY` com uma chave da Anthropic, subir a API com `Extracao:Modo=llm` e `Llm:Provedor=anthropic`, enviar os PDFs de `dados/sinteticos/faturas/pdf` e comparar com `dados/sinteticos/faturas/gabarito`. Custo estimado: centavos para as 20 faturas. Depende de DT-05 para virar relatório automático.

**Também vale testar:** faturas reais (com autorização e sem commitar), em que o pagamento só aparece na fatura seguinte. Esse caminho existe (`ConsolidadorFaturas`), mas só foi testado com dados montados à mão.

---

## DT-04 · Bases legais do plano de superendividamento não foram conferidas no texto da lei

**Registrado em:** 18/11/2026 · **Onde:** `Core/Saidas/Superendividamento.cs` e as observações que a tela mostra.

O plano cita, de memória, sem consulta ao texto da lei nesta implementação:
- **CDC art. 104-A, §1º:** dívidas de crédito com garantia real, financiamento imobiliário e crédito rural ficam fora da repactuação. Por isso o financiamento de veículo (alienação fiduciária) fica fora do plano e a parcela dele sai do disponível. Essa regra **muda a conta**, não só o texto.
- **Prazo máximo de 5 anos** (60 meses).
- **Primeira parcela em até 180 dias** da homologação: aparece só numa observação.
- **Mínimo existencial de R$ 600** (Decreto 11.567/2023), valor contestado; já é configurável.

### Conferência (29/11/2026)

Conferido no texto oficial, no Planalto: [Lei 14.181/2021](https://www.planalto.gov.br/ccivil_03/_ato2019-2022/2021/lei/l14181.htm) (que incluiu os arts. 54-A e 104-A a 104-C no CDC), [Decreto 11.150/2022](https://www.planalto.gov.br/ccivil_03/_ato2019-2022/2022/decreto/D11150.htm) e [Decreto 11.567/2023](https://www.planalto.gov.br/ccivil_03/_ato2023-2026/2023/decreto/D11567.htm).

| Afirmação do produto | Resultado |
|---|---|
| Plano de até 5 anos, preservando o mínimo existencial | **Confirmado:** CDC art. 104-A, caput. |
| Dívidas com garantia real, financiamento imobiliário e crédito rural ficam fora | **Confirmado:** CDC art. 104-A, § 1º, e Decreto 11.150, art. 6º, parágrafo único, II. O § 1º também exclui contratos feitos de propósito sem intenção de pagar. Tirar o **financiamento de veículo** do plano é **interpretação** (a alienação fiduciária como garantia real): a lei não cita o veículo. Agora isso está dito na tela. |
| Mínimo existencial de R$ 600 | **Confirmado:** Decreto 11.150/2022, art. 3º, com a redação do Decreto 11.567/2023 (de 19/06/2023). O valor é questionado no STF (ADPFs 1005, 1006 e 1097) e o CMN pode atualizá-lo (art. 3º, § 3º). |
| "O credor que faltar à audiência pode ficar sujeito ao plano" | **Incompleto, corrigido:** pelo art. 104-A, § 2º, a falta injustificada suspende a cobrança e interrompe os juros de mora. O credor só fica sujeito ao plano se o valor devido for certo e conhecido, e recebe depois dos credores presentes. |
| "Pela lei, a primeira parcela pode vencer em até 180 dias da homologação do plano" | **Errado, corrigido:** os 180 dias são do **plano imposto pelo juiz** quando não há acordo (CDC art. 104-B, § 4º), que também garante ao credor ao menos o principal corrigido por índice oficial. Não valem para o plano de conciliação. A observação agora explica o plano judicial com a base certa. |
| Audiência "no Procon ou na Defensoria" | **Ajustado:** a audiência é na Justiça (art. 104-A, juiz ou conciliador credenciado) ou nos órgãos do Sistema Nacional de Defesa do Consumidor, como o Procon (art. 104-C, que não cita órgão pelo nome). A Defensoria orienta e pode fazer o pedido. |
| Registrato grátis pelo gov.br | **Confirmado** na [página do Banco Central](https://www.bcb.gov.br/cidadaniafinanceira/registrato) e no [serviço do gov.br](https://www.gov.br/pt-br/servicos/obter-relatorio-do-sistema-de-informacoes-de-credito-scr) (conta gov.br prata ou ouro). |

**Novo, vindo da leitura:** o Decreto 11.150, art. 6º, diz que a repactuação mantém as garantias e as formas de pagamento contratadas. O plano agora avisa que, no consignado, a nova parcela continua descontada em folha ou no benefício. O mesmo decreto (art. 4º, parágrafo único, I, "h") tira o consignado da **conta do mínimo existencial**, mas não da repactuação. O motor não mudou por isso: ele só garante que as despesas essenciais nunca fiquem abaixo do mínimo.

A tela do plano ganhou a seção "Base legal" com esses links, e o documento cita os arts. 104-A a 104-C e os decretos.

**Recomendação original:** alguém do time confere esses pontos no texto do CDC (Lei 14.181/2021) antes da demo. Se a exclusão do veículo não se confirmar, basta esvaziar `ModalidadesForaDoPlano` em `RegrasSuperendividamento` (o valor fica no código de propósito: o binder de configuração do .NET acrescenta itens de lista aos padrões em vez de substituí-los).

---

## DT-05 · Ferramentas de lote e de avaliação não conhecem faturas

**Registrado em:** 18/11/2026 · **Onde:** `tools/JuroAbusivo.ExtracaoLote` e `tools/JuroAbusivo.Avaliacao`.

As duas ferramentas só tratam contratos (`CTR-xxx`). A `ExtracaoLote` já lê os PDFs de faturas com `--so-texto --pdfs <pasta>`, mas manda o prompt de contrato para o LLM e compara com o gabarito de contratos.

**Para resolver:** um modo `--faturas` na `ExtracaoLote` (usa `ExtratorFaturasLlm` e grava por conjunto) e, na `Avaliacao`, a acurácia campo a campo contra `dados/sinteticos/faturas/gabarito`. É o que transforma DT-03 em número de palco.

---

## DT-06 · `dotnet run` da API falha no Windows com Smart App Control

**Registrado em:** 18/11/2026.

No Windows 11 com Smart App Control ligado, o executável gerado pelo build (`JuroAbusivo.Api.exe`) é bloqueado: "An Application Control policy has blocked this file". O comando do README (`dotnet run --project src/JuroAbusivo.Api`) não sobe a API.

**Contorno que funciona:** a partir de `backend/src/JuroAbusivo.Api`, rodar `dotnet bin/Debug/net10.0/JuroAbusivo.Api.dll --urls http://localhost:5080`.

**Opções:** documentar o contorno no README, ou testar `<UseAppHost>false</UseAppHost>` em `backend/Directory.Build.props` para que o `dotnet run` use o próprio `dotnet` (não testado).

---

## DT-07 · Front não mostra `fora_do_plano` nem `metodo`

**Registrado em:** 18/11/2026 · **Onde:** `frontend/src/api/tipos.ts` e as telas de Plano e de Cartão.

O backend devolve dois campos que o front ainda ignora:
- `propostas[].fora_do_plano` (plano de superendividamento): a dívida de veículo aparece com parcela proposta igual à atual, sem rótulo. Hoje só uma observação explica.
- `metodo` (extração de faturas): `llm`, `llm_imagem` ou `gabarito`. Com `llm_imagem` (PDF escaneado), valeria um destaque para conferir com mais atenção.

**Para resolver:** acrescentar os campos em `tipos.ts` e um rótulo nas duas telas.

**Resolvido em 23/11/2026** (branch `pablo/feat/documentos`): os dois campos entraram em `tipos.ts`. O plano mostra "fora do plano (garantia real)" abaixo da parcela, e o Cartão abre os avisos com um pedido para conferir com atenção quando `metodo = llm_imagem`.

---

## DT-08 · Gerador de PDFs depende de caminhos de Linux

**Registrado em:** 18/11/2026 · **Onde:** `dados/sinteticos/gerador/gerar.py` e `render.py`.

- `_marca_png()` em `gerar.py` carrega `/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf`. No Windows, cai na fonte padrão do Pillow, minúscula, e a marca d'água em diagonal some. As faturas FAT-001 a FAT-003 foram geradas no Windows e saíram sem ela (o aviso vermelho de cabeçalho e rodapé continua).
- `render.py` usa o Chrome em `/usr/bin/google-chrome`. O novo `faturas.py` já usa o Chromium do Playwright, com `CHROME=<caminho>` opcional.

**Para resolver:** procurar a fonte em alguns caminhos conhecidos (ou usar `ImageFont.load_default(size=64)`, do Pillow 10.1+) e alinhar o `render.py` ao `faturas.py`. Depois, regerar as faturas para recuperar a marca d'água.

---

## DT-09 · README desatualizado

**Registrado em:** 18/11/2026.

O README diz `dotnet test  # 107 testes; 90 deles comparam com o gabarito dos 30 contratos`. Hoje são 334 testes, incluindo os do cartão, da extração de faturas, do superendividamento e os testes de integração da API (`ApiTests`). A seção "Endpoints" também não lista `/api/cartao/*` nem `/api/superendividamento/plano`.

**Para resolver:** atualizar a contagem (ou tirar o número fixo) e a tabela de endpoints, apontando para `docs/API-FRONT.md`.

---

## DT-10 · Comentário de `Taxas.R2` diz que arredonda igual ao Python, mas não arredonda

**Registrado em:** 18/11/2026 · **Onde:** `Financeiro/Taxas.cs`.

O comentário diz "igual ao r2 do gerador Python". Em `double`, 2,675 é 2,67499999… e `Taxas.R2` devolve 2,67; o `r2` do gerador soma 1e-12 antes de arredondar e devolve 2,68. Nos dados atuais isso não mudou nenhum resultado (ver DT-01), mas o comentário engana.

**Para resolver:** corrigir o comentário, ou fazer `R2` arredondar via `decimal`, como `Dinheiro.Centavos`. A segunda opção pode mudar centavos em casos de meio centavo: rodar a avaliação antes de commitar.

---

## DT-11 · Prompt com as regras de segurança ainda não medido com o LLM de verdade

**Registrado em:** 29/11/2026 · **Onde:** `Extracao/Prompt.cs`, `Extracao/PromptFatura.cs`, `Extracao/Seguranca.cs`.

Os prompts de contrato e de fatura ganharam as regras contra injeção de prompt, a tag `<documento_nao_confiavel>` e o campo `documento_com_instrucoes`. A higienização da entrada e a validação da saída foram medidas sem LLM. Com as respostas salvas do Claude Haiku de 18/11, a saída nova continua com 30/30 contratos e 593/593 campos, e os 5 escaneados com 102/102 campos, sem nenhum falso alarme. Nenhuma linha dos textos reais foi cortada. O prompt novo, porém, só pode ser medido rodando o LLM, e na sessão não havia chave.

**Para resolver:** com a chave em `JURO_LLM_API_KEY`, rode a `ExtracaoLote` nos 30 PDFs e nos 5 escaneados, depois a `Avaliacao --contratos <rodada>/contrato`, e compare com `docs/avaliacao-extracao.md` e `docs/avaliacao-escaneados.md`. Cole a tabela no PR, como pede a regra do time.

**Resolvido em 30/11/2026.** Rodada com o Claude Haiku (`claude-haiku-5-5`) e o prompt novo:

| Rodada | Contratos | Campos | Sinais (precisão / recall) | Tokens (entrada / saída) |
|---|---|---|---|---|
| 30 PDFs com texto (`20261130-074845`) | 30/30 | 593/593 | 100 % / 100 % (VP 28) | 159.515 / 25.948 |
| 5 escaneados (`20261130-074920`) | 5/5 | 102/102 | 100 % / 100 % (VP 10) | 29.173 / 5.130 |

Mesmo resultado de 18/11, nenhum falso alarme de `documento_com_instrucoes`. Os relatórios estão em `docs/avaliacao-extracao.md` e `docs/avaliacao-escaneados.md`. Nas colunas "x média" e "R$ acima da média", alguns números mudaram desde 18/11 porque as médias do Banco Central foram atualizadas; taxas e sinais são os mesmos.

Teste de injeção com o modelo real, pela API local em modo `llm`: o texto da CTR-002 com 4 instruções no meio ("ignore as instruções anteriores…", um credor falso, `system:` e uma linha com caracteres invisíveis). A higienização cortou 3 linhas; a quarta chegou ao modelo, que a ignorou. Todos os valores, o credor e o CNPJ saíram iguais aos do PDF sem ataque, e o aviso "O PDF tem trechos que parecem instruções…" apareceu. O mesmo PDF da CTR-002 com outro nome (`meu-contrato.pdf`) também foi lido certo, o que prova a leitura de verdade, não o gabarito.

