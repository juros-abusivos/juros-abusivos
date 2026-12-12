# API usada pelo frontend

O frontend chama tudo por `frontend/src/api/index.ts`, sempre no backend. Os mocks do navegador (`frontend/src/api/mocks/`) e a variável `VITE_APIS_REAIS` foram removidos em 28/11/2026, quando todos os grupos passaram a existir na API.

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
| POST | `/api/documentos` | Documento pronto (seguro, tarifas, SAC, Consumidor.gov.br, cartão, plano) |

> Cartão: o grupo inteiro existe desde 18/11. `exemplos` e `analisar` batem com o antigo mock (testes em `CartaoTests` contra `dados/sinteticos/faturas`). No modo padrão (`Extracao:Modo = gabarito`), o `extrair` só reconhece PDFs com `FAT-001-AAAA-MM` no nome (os de `dados/sinteticos/faturas/pdf`); para ler qualquer fatura, use `Extracao:Modo = llm`.

> **Upload no modo `llm`** (`/api/extrair` e `/api/cartao/extrair`), desde 12/12/2026:
> - **Campo `consentimento=true`** no multipart, obrigatório quando a IA é externa (`llm_externo` em `/api/saude`). Sem ele: 400 com `{ "erro": "Marque a caixa de consentimento para enviar o arquivo." }`. O front manda o campo; a tela só libera o envio com a caixa marcada.
> - **Validação antes de gastar cota:** arquivo que não é PDF, PDF que não abre ou com páginas demais (contrato 40, fatura 10, escaneado 20) → 400 com `erro`. No lote de faturas, um arquivo ruim recusa o lote inteiro, e o `erro` começa pelo nome do arquivo.
> - **429** com `erro`: passou de 30 PDFs por hora no mesmo IP (um lote de 12 faturas conta 12), de 20 envios por hora, ou da cota do dia. PDF escaneado gasta da cota uma leitura a cada 5 páginas.
> - **503** com `{ "erro": "Muitas leituras ao mesmo tempo. Tente de novo em instantes." }`: a fila de leitura de PDF ficou ocupada mais de 10 s. O front mostra a mensagem genérica de erro 5xx, que diz o mesmo.
> - Falha do provedor de IA: a resposta traz só um aviso genérico; o detalhe vai para o log do servidor.
> - No modo `gabarito` nada disso muda.

> **Limites de entrada** (400 com a lista de erros): `/api/analisar` e `/api/saidas/portabilidade` aceitam até 600 parcelas e datas entre 01/01/1990 e dois anos depois de hoje; `/api/mercado/media`, `/api/mercado/ranking` e `/api/mapa` aceitam ano entre 1990 e o ano atual + 2, e mês de 1 a 12; `/api/cartao/analisar` aceita até 36 faturas; `/api/superendividamento/plano`, até 50 dívidas.

> Correção feita em 14/11: `media` e `ranking` não aceitavam a modalidade em snake_case na query (o binder de query string ignora o conversor JSON e respondia 500). Agora o parse é manual e uma modalidade desconhecida responde 400.

## Grupos que nasceram como mock no navegador (todos implementados)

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

**POST `/api/documentos`** `PedidoDocumento` → `Documento` · **implementado** (`Core/Saidas/Documentos.cs`)

Regras que os testes conferem (`DocumentosApiTests` e `DocumentosTests`):
- Nenhum texto diz "abusivo" nem "ilegal"; quem escreve ao banco ou ao emissor pede resposta em 10 dias; toda orientação lembra de continuar pagando. O plano vai ao Procon ou à Defensoria, para audiência, e por isso não pede prazo de resposta.
- Um item por tarifa no estorno: dois sinais sobre a mesma tarifa (`avaliacao_sem_laudo` e `avaliacao_em_zero_km`) viram um item só, e o total não soma a tarifa duas vezes.
- O cancelamento do seguro só diz "sem termo de adesão separado" quando o contrato não tem termo apartado, o mesmo critério do sinal `seguro_sem_opcao`.
- No plano viável, o valor proposto é a soma das parcelas (saldo ÷ prazo), igual à observação "As parcelas somam…"; no inviável, é o disponível.
- Cada dado pessoal tem o seu marcador (`[seu CPF]`, `[protocolo do SAC]`…): a tela vira cada marcador num campo e troca todas as ocorrências.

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

Regras de redação: o documento é do próprio consumidor, não é petição. Nunca diz "abusivo" nem "ilegal". Cita a norma. Pede resposta em 10 dias. Lembra de continuar pagando. Deixa entre colchetes os campos pessoais (`[seu nome completo]`, `[seu CPF]`, `[seu telefone e e-mail]`, `[protocolo do SAC]`, `[protocolo da Ouvidoria]`): a tela cria um campo de formulário para cada marcador distinto e troca todas as ocorrências pelo valor digitado. O texto do documento é só leitura. Por isso, **dois dados diferentes nunca podem usar o mesmo marcador**. Um marcador novo vira, sozinho, um campo de texto com o próprio nome como rótulo; para ter rótulo, dica ou máscara, cadastre-o em `CONHECIDOS` (`frontend/src/paginas/Documento.tsx`). O PDF é gerado pelo navegador (`window.print` com CSS de impressão), então o backend só precisa devolver o texto.

Diferenças em relação ao mock, de propósito:
- **400 quando falta o dado ou o motivo.** Além do que a tabela pede, o backend recusa `estorno_tarifa` sem sinal de tarifa com valor no contrato, `reclamacao_sac` sem sinal de cálculo e `contestacao_cartao` com o teto não ultrapassado. A resposta é `{ titulo, erros[] }`.
- **Estorno soma cada tarifa uma vez**, mesmo que dois sinais apontem a mesma tarifa.
- **Memória de cálculo** ganha a linha do IOF quando o cobrado passa do Decreto 6.306/2007.
- **Plano:** as dívidas com `fora_do_plano` aparecem no anexo como "fora do plano" e num parágrafo com a base (CDC art. 104-A, § 1º), em vez de uma proposta nova.
- **Contestação do cartão:** a orientação final pede para continuar pagando ao menos o mínimo da fatura.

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

Só regras determinísticas (`Core/Analise/AnalisadorGolpe.cs`), sem LLM: a mensagem não sai do servidor e nenhum texto consegue "convencer" a análise. As expressões usam `NonBacktracking`, então não há risco de ReDoS.

| Sinal (`codigo`) | Gravidade |
|---|---|
| `pagamento_antecipado` (taxa, custas, honorários ou caução para "liberar") | alta |
| `pare_de_pagar` | alta |
| `promessa_resultado` (garantia, "pela metade", "aprovado mesmo negativado") | alta |
| `dados_sensiveis` (senha, código do SMS, CVV, selfie, foto de documento) | alta |
| `acesso_remoto` (AnyDesk, instalar aplicativo, compartilhar a tela) | alta |
| `pagamento_para_terceiro` (Pix para CPF ou celular, conta em nome de outra pessoa) | alta |
| `pedido_de_sigilo` (não falar com o banco, "sem passar no banco", "de gaveta") | alta |
| `repasse_de_bem` (ágio, repassar o carro financiado, assumir as parcelas) | alta |
| `contato_por_processo`, `urgencia`, `link_suspeito`, `uso_de_nome_oficial` (Banco Central, Desenrola, Valores a Receber), `alarme_falso` (compra suspeita, cartão clonado), `sem_oab` | média |
| `canal_informal` | baixa |

- **Negação:** `pagamento_antecipado`, `dados_sensiveis` e `acesso_remoto` são ignorados logo depois de uma negação ("nunca informe sua senha", "não cobramos pagamento antecipado"), para avisos legítimos de banco não virarem alerta.
- **Risco:** pontos por gravidade (alta 3, média 2, baixa 1). É `alto` com dois alertas de gravidade alta, ou um alto e pelo menos 5 pontos (alta + média já basta). Nos demais casos, é `medio` quando há alertas e `baixo` sem nenhum.
- **`tipo`:** o golpe mais provável quando os sinais formam um padrão conhecido (`falsa_revisional`, `falso_emprestimo`, `limpa_nome`, `falsa_central`, `falso_orgao_oficial`, `golpe_do_agio`), com `nome` e `como_funciona`. `null` quando o risco é baixo ou não há padrão.
- **Ações:** cada alerta traz `o_que_fazer`. `recomendacoes` reúne essas ações, das graves para as leves, sem repetir, seguidas das gerais. `se_ja_pagou` traz os passos para a vítima: MED do Pix, boletim de ocorrência, prints, bloqueio de cartões, OAB e Banco Central. Fica vazio quando o risco é baixo.
- **Desenrola:** a mensagem que cita o programa depois de `Desenrola:PrazoAdesao` diz que a oferta é golpe.
- Os caracteres invisíveis (largura zero, bidi) são removidos antes das regras. Cada alerta traz o primeiro trecho que disparou a regra, para a tela grifar.

Mensagem ausente ou em branco retorna 400 com `{ erro }`, e acima de 10 mil caracteres também.

### Grupo `mapa` — espaço E6

**GET `/api/mapa?modalidade=&ano=&mes=`** → `MapaJuro` · **implementado**

O endpoint busca as taxas da Olinda para o mês solicitado. Se vier vazio, consulta o mês anterior e depois procura o último mês disponível no arquivo local até a data pedida. `periodo` identifica o intervalo das taxas e `periodo_media` identifica o mês da média de mercado, quando disponível.

Cada linha cruza o CNPJ8 da instituição com o índice oficial publicado no trimestre indicado em `periodo_reclamacoes`. Quando o Banco Central publica o índice no nível do conglomerado, `conglomerado_reclamacoes` indica o grupo. Instituições sem índice publicado têm `indice_reclamacoes: null`.

O arquivo `dados/mercado/reclamacoes_bcb.json` usa o CSV “Bancos e financeiras - Reclamações por instituição financeira e conglomerado” do 3º trimestre de 2026. O índice de cada conglomerado vem da linha agregada do CSV, e os CNPJs vêm das linhas de instituições vinculadas. [Histórico do Banco Central](https://www3.bcb.gov.br/ranking/historico.do) · [Catálogo de dados e licença ODbL](https://dadosabertos.bcb.gov.br/dataset/ranking-de-instituicoes-por-indice-de-reclamacoes)
