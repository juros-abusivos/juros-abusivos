# API usada pelo frontend

O frontend chama tudo por `frontend/src/api/index.ts`. Desde 24/11, **todos os grupos vão para o backend por padrão**. `VITE_APIS_REAIS` não é mais necessária e é ignorada.

Os grupos `cartao`, `documentos`, `superendividamento` e `golpe` ainda têm um mock no navegador (`frontend/src/api/mocks/`), com lógica próxima da real, para mexer na tela sem depender do backend. Com ele, a tela mostra "Resultado simulado":

```bash
VITE_APIS_MOCK=cartao npm run dev          # força o mock de um grupo (ou VITE_APIS_MOCK=todas)
```

Contratos, saídas, mercado e mapa não têm mock: sempre precisam da API.

Os tipos estão em `frontend/src/api/tipos.ts`. JSON em `snake_case`; modalidades como `aquisicao_veiculos`.

## Já existem no backend

| Método | Rota | Tela |
|---|---|---|
| GET | `/api/exemplos`, `/api/exemplos/{id}` | Meu contrato (exemplos) |
| POST | `/api/extrair` | Meu contrato (upload) |
| POST | `/api/analisar` | Meu contrato (resultado) |
| POST | `/api/saidas/portabilidade` | Meu contrato, Saídas |
| POST | `/api/saidas/desenrola` | Saídas |
| GET | `/api/mercado/media?modalidade=&ano=&mes=` | Início, Mapa do Juro |
| GET | `/api/mercado/ranking?modalidade=&ano=&mes=` | Meu contrato (faixa entre bancos), Mapa do Juro |
| GET | `/api/mapa?modalidade=&ano=&mes=` | Mapa do Juro |
| GET | `/api/cartao/exemplos` | Cartão (exemplos) |
| POST | `/api/cartao/extrair` | Cartão (upload) |
| POST | `/api/cartao/analisar` | Cartão (resultado) |
| POST | `/api/superendividamento/plano` | Plano de superendividamento |
| POST | `/api/golpe/analisar` | É golpe? |
| POST | `/api/documentos` | Documento pronto |

> Cartão: o grupo inteiro existe desde 18/11. `exemplos` e `analisar` batem com o mock (testes em `CartaoTests` contra `dados/sinteticos/faturas`). No modo padrão (`Extracao:Modo = gabarito`), o `extrair` só reconhece PDFs com `FAT-001-AAAA-MM` no nome (os de `dados/sinteticos/faturas/pdf`); para ler qualquer fatura, use `Extracao:Modo = llm`.

> Correção feita em 14/11: `media` e `ranking` não aceitavam a modalidade em snake_case na query (o binder de query string ignora o conversor JSON e respondia 500). Agora o parse é manual e uma modalidade desconhecida responde 400.

## Contrato de cada grupo

### Grupo `cartao` — espaço E3

**GET `/api/cartao/exemplos`** → `ConjuntoFaturas[]` · **implementado**
Conjuntos de faturas sintéticas para a demo: o teto ultrapassado, o rotativo em 4 de 6 faturas e um parcelamento único. Lidos de `dados/sinteticos/faturas/gabarito` (gerador `gerador/faturas.py`).

**POST `/api/cartao/extrair`** (multipart, campo `arquivos`, um PDF por fatura) → `ResultadoExtracaoFaturas` · **implementado** (`Extracao/ExtratorFaturas.cs`)
```json
{ "emissor": "Banco X", "faturas": [FaturaExtraida], "avisos": ["..."], "metodo": "llm" }
```
- Mesmo pipeline dos contratos: PdfPig → `MontadorTexto` → LLM (`PromptFatura`) → `NormalizadorFatura`. PDF escaneado vai como imagem com o provedor Anthropic.
- O LLM só copia o que está impresso. O código aplica as convenções: mês = mês do vencimento; fatura parcelada tem `valor_pago = total`; quando a fatura não diz quanto foi pago, o valor vem da fatura do mês seguinte ("pagamento recebido").
- `avisos` traz o que o usuário deve conferir: mês faltando ou repetido, juros que não batem com o rotativo anterior, taxa anual lida no lugar da mensal, emissores diferentes, PDF que não abriu.
- Até 24 PDFs de até 15 MB. Sem arquivos ou com arquivo vazio: 400. Nenhuma fatura lida: 422 com `{ titulo, erros[] }`.

**POST `/api/cartao/analisar`** `{ emissor, faturas: FaturaExtraida[] }` → `AnaliseCartao` · **implementado** (`Core/Analise/AnalisadorCartao.cs`)

Sem faturas, com `mes` fora do formato `AAAA-MM` ou com dois meses iguais, responde 400 com `{ titulo, erros[] }`. As taxas ficam em `appsettings.json` (`Cartao`).

Regras (as mesmas do mock):

| Campo | Regra |
|---|---|
| `teto.valor_original` | `saldo_rotativo` da primeira fatura que entrou no rotativo |
| `teto.encargos_cobrados` | soma de `juros_rotativo + iof + multa_mora + juros_mora` das faturas seguintes |
| `teto.excedente` | `max(0, encargos − valor_original)` (Lei 14.690/2023, Res. CMN 5.112) |
| `vulnerabilidade` | faturas, entre as últimas 6, com `saldo_rotativo > 0` ou parcelamento contratado nela (`numero == 1`); padrão se ≥ 3 (Res. BCB 602) |
| `saldo_atual` | rotativo da última fatura + valor presente das parcelas restantes do parcelamento |
| `referencia` | "continuar como está": rotativo por 12 meses com juros limitados pela folga do teto, ou as parcelas restantes do parcelamento |
| `saidas` | Price no mesmo prazo, com as taxas médias de set/2026 (parcelamento 9,37%, pessoal 6,42%, pessoal barato 4,20%, consignado CLT 3,75%); `recomendada` = mais barata, sem contar o consignado CLT (exige carteira assinada), **e só se economizar** (`economia > 0`). Se nenhuma economizar, nenhuma é recomendada: é o caso do teto já atingido (FAT-001), em que a tela manda contestar o excedente |
| `sinais` | `teto_rotativo_ultrapassado` (alta), `padrao_vulnerabilidade` (média) |

### Grupo `documentos` — espaço E4

**POST `/api/documentos`** `PedidoDocumento` → `Documento` · **implementado** (`Core/Saidas/Documentos.cs`, testes em `DocumentosTests`)

Faltando o que o tipo precisa (tabela abaixo), responde 400 com `{ titulo, erros[] }`. Além da tabela, o backend recusa: `estorno_tarifa` sem sinal de tarifa com valor, `reclamacao_sac` sem sinal de cálculo e `contestacao_cartao` com o teto não ultrapassado. Diferenças em relação ao mock:
- Dois sinais da mesma tarifa (`avaliacao_sem_laudo` e `avaliacao_em_zero_km`) viram um item só, e o total do estorno não soma a tarifa duas vezes.
- O cancelamento do seguro só diz "sem termo separado e sem opção de recusa" quando o contrato não tem termo apartado, que é o mesmo critério do sinal `seguro_sem_opcao`.
- No plano, a dívida `fora_do_plano` aparece no anexo como "Fora do plano (garantia real)", com a parcela atual mantida.
- Sinais de cálculo pelo prefixo, como diz a tabela (`cet_*`, `iof_*`, `capitalizacao_*`, `margem_*`, mais `taxa_efetiva_divergente` e `acima_teto_inss`).
- O plano não pede resposta em 10 dias, porque vai ao Procon ou à Defensoria, para uma audiência.

```json
{ "tipo": "cancelamento_seguro", "contrato": {...}, "analise": {...}, "cartao": null, "plano": null }
```

| `tipo` | Precisa de | Quando a tela oferece |
|---|---|---|
| `cancelamento_seguro` | contrato com seguro | sinal `seguro_sem_opcao` |
| `estorno_tarifa` | contrato + análise | sinais de tarifa (`avaliacao_*`, `cadastro_cliente_existente`, `titulo_capitalizacao_embutido`, `servico_acessorio_embutido`) |
| `reclamacao_sac` | contrato + análise | sinais de cálculo (`cet_*`, `taxa_efetiva_divergente`, `iof_*`, `capitalizacao_*`, `acima_teto_inss`, `margem_*`) |
| `reclamacao_consumidor_gov` | contrato | qualquer contrato com sinal |
| `contestacao_cartao` | análise de cartão | `teto_rotativo_ultrapassado` |
| `plano_superendividamento` | plano | depois de montar o plano |

Regras de redação: o documento é do próprio consumidor, não é petição. Nunca diz "abusivo" nem "ilegal". Cita a norma. Pede resposta em 10 dias. Lembra de continuar pagando. Deixa entre colchetes os campos pessoais (`[seu nome completo]`, `[seu CPF]`): a tela os grifa e o usuário preenche antes de baixar o PDF. O PDF é gerado pelo navegador (`window.print` com CSS de impressão), então o backend só precisa devolver o texto.

### Grupo `superendividamento` — espaço E4

**POST `/api/superendividamento/plano`** `{ renda_mensal, despesas_essenciais, dividas: DividaPlano[], prazo_max_meses? }` → `PlanoSuperendividamento` · **implementado** (`Core/Saidas/Superendividamento.cs`)

| Campo | Regra |
|---|---|
| `minimo_existencial` | R$ 600 (Decreto 11.567/2023, valor contestado), configurável em `appsettings.json` (`Superendividamento:MinimoExistencial`) |
| `disponivel_mensal` | `renda − max(despesas_essenciais, minimo_existencial) − parcelas das dívidas fora do plano` |
| `prazo_meses` | `ceil(saldo_no_plano / disponivel)`, até 60 (CDC art. 104-A) ou até `prazo_max_meses` |
| `viavel` | `false` se nem no prazo máximo cobre o saldo (a observação diz o percentual coberto) |
| `propostas[].parcela_proposta` | viável: `saldo_da_dívida / prazo`; inviável: `disponivel × saldo_da_dívida / saldo_no_plano`. Sem novos juros, truncado em centavos |
| `propostas[].fora_do_plano` | **novo**: `true` para financiamento de veículo (garantia real fica fora da repactuação, CDC art. 104-A, §1º). Mantém a parcela atual |

Diferenças em relação ao mock, de propósito:
- **Viável, o devedor não paga a mais.** O mock dividia o disponível inteiro pelo prazo arredondado para cima: no exemplo da tela, R$ 1.450 × 18 = R$ 26.100 para um saldo de R$ 25.600. Agora cada credor recebe `saldo / prazo`, que quita o saldo e cabe no disponível.
- **Veículo fica fora do plano**, como manda a lei; a parcela dele sai do disponível. O exemplo da tela não tem veículo, então não muda.
- **Parcela truncada em centavos**: o arredondamento comum podia passar alguns centavos do saldo. A última parcela de cada credor ajusta os centavos.

Dados inválidos (renda ou despesas negativas, nenhuma dívida, credor vazio, saldo zero, prazo fora de 1 a 60) respondem 400 com `{ titulo, erros[] }`.

### Grupo `golpe` — espaço E5

**POST `/api/golpe/analisar`** `{ mensagem }` → `AnaliseGolpe` · **implementado**

As regras detectam pagamento antecipado, "pare de pagar", promessa de resultado, contato a partir de processo, urgência, canal informal e advogado sem número da OAB. O risco é `alto` com pelo menos dois alertas de gravidade alta, ou um alto e pelo menos três alertas no total. Nos demais casos, é `medio` quando há alertas e `baixo` quando a lista está vazia. Cada alerta traz o primeiro trecho que disparou a regra para a tela grifar.

Mensagem ausente ou em branco retorna 400 com `{ erro }`.

### Grupo `mapa` — espaço E6

**GET `/api/mapa?modalidade=&ano=&mes=`** → `MapaJuro` · **implementado**

O endpoint busca as taxas da Olinda para o mês solicitado. Se vier vazio, consulta o mês anterior e depois procura o último mês disponível no arquivo local até a data pedida. `periodo` identifica o intervalo das taxas e `periodo_media` identifica o mês da média de mercado, quando disponível.

Cada linha cruza o CNPJ8 da instituição com o índice oficial publicado no trimestre indicado em `periodo_reclamacoes`. Quando o Banco Central publica o índice no nível do conglomerado, `conglomerado_reclamacoes` indica o grupo. Instituições sem índice publicado têm `indice_reclamacoes: null`.

O arquivo `dados/mercado/reclamacoes_bcb.json` usa o CSV “Bancos e financeiras - Reclamações por instituição financeira e conglomerado” do 3º trimestre de 2026. O índice de cada conglomerado vem da linha agregada do CSV, e os CNPJs vêm das linhas de instituições vinculadas. [Histórico do Banco Central](https://www3.bcb.gov.br/ranking/historico.do) · [Catálogo de dados e licença ODbL](https://dadosabertos.bcb.gov.br/dataset/ranking-de-instituicoes-por-indice-de-reclamacoes)
