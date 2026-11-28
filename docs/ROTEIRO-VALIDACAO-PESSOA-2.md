# Roteiro de validação manual · Pessoa 2: cartão (E3) e plano de superendividamento (E4)

Este roteiro cobre só a **parte da Pessoa 2** do backlog (motor financeiro, cartão e superendividamento), entregue no PR #2 (branch `arthurdebellis/feat/cartao-superendividamento`). Ele vai do zero até cada tela, com o resultado esperado de cada teste. As partes das outras pessoas (extração de contratos, dados do Banco Central, saídas, documentos e front) não estão aqui.

Os comandos partem da pasta raiz do repositório.

## 0. Pré-requisitos

| O quê | Como conferir | Como instalar (Windows) |
|---|---|---|
| .NET 10 SDK | `dotnet --version` (10.x) | `winget install Microsoft.DotNet.SDK.10` |
| Node 20 ou mais novo, para o front | `node --version` | `winget install OpenJS.NodeJS.LTS` e abrir um terminal novo |

Esteja na branch certa e atualizada:

```powershell
git switch arthurdebellis/feat/cartao-superendividamento
git pull
```

## 1. Subir a API (terminal 1)

```powershell
cd backend
dotnet build
cd src\JuroAbusivo.Api
dotnet bin\Debug\net10.0\JuroAbusivo.Api.dll --urls http://localhost:5080
```

Use a DLL em vez de `dotnet run`: no Windows com Smart App Control, o executável gerado pelo build é bloqueado (DT-06 em `docs/DEBITO-TECNICO.md`).

Para confirmar que a API subiu, abra http://localhost:5080/api/saude no navegador. Deve aparecer `"ok": true`.

## 2. Subir o front usando o backend real (terminal 2)

```powershell
cd frontend
npm install
$env:VITE_APIS_REAIS = "cartao,superendividamento"
npm run dev
```

Abra http://localhost:5173.

**Para saber se a tela está usando o backend:** o aviso "Resultado simulado" **não** pode aparecer. Se aparecer, a variável não pegou: pare o `npm run dev`, defina a variável de novo no mesmo terminal e rode outra vez.

## 3. Cartão (`/cartao`, tela "Cartão sem armadilha")

### 3.1 Exemplos

Em "Ou use um exemplo", escolha cada um, confira as faturas, clique em **"Está certo, analisar"** e compare com o esperado.

| Exemplo | O que deve aparecer |
|---|---|
| Pagando o mínimo há 8 meses | 8 faturas; destaque de **R$ 887,59** acima do teto; dois pontos de atenção (teto ultrapassado e "6 das últimas 6 faturas"); continuar no rotativo custa R$ 3.868,74 |
| Rotativo em 4 de 6 faturas | Saldo de R$ 611,41; só o ponto "4 das últimas 6 faturas"; teto **não** ultrapassado |
| Parcelou a fatura uma vez | Nenhum ponto de atenção; referência "Continuar no parcelamento" |

**Atenção no primeiro exemplo** (DT-02): na seção "Quanto custa sair de cada jeito", a saída recomendada custa R$ 5.004,24, ou seja, R$ 1.135,50 **a mais** que ficar no rotativo. Anote como a tela apresenta isso, para a decisão do time.

### 3.2 Upload de PDFs

| Teste | Como fazer | O que deve aparecer |
|---|---|---|
| Caminho normal | Selecione os 8 PDFs de `dados\sinteticos\faturas\pdf\FAT-001` | O mesmo resultado do primeiro exemplo, com o aviso "Extração simulada a partir do gabarito" |
| Mês faltando | Envie os 8 PDFs menos o `FAT-001-2026-05.pdf` | O aviso "Falta a fatura de maio de 2026" |
| Arquivo que não é fatura | Envie `dados\sinteticos\pdf\CTR-002.pdf` | Mensagem de erro, sem a tela quebrar |

No modo padrão (`Extracao:Modo = gabarito`), o upload só reconhece os PDFs sintéticos, pelo nome do arquivo (`FAT-001-AAAA-MM.pdf`). Para ler qualquer fatura é preciso um LLM (seção 6).

## 4. Plano de superendividamento (`/saidas/superendividamento`)

| Teste | Como fazer | O que deve aparecer |
|---|---|---|
| Exemplo da tela | Clique em **"Montar o plano"** sem mudar nada | **R$ 1.450,00** por mês, em **18 meses**; parcelas de R$ 377,77, R$ 522,22, R$ 116,66 e R$ 405,55 |
| Veículo fica fora | Adicione uma dívida "Financiamento de veículo" com saldo de 30.000 e parcela de 400 | Disponível cai para **R$ 1.050,00**; essa dívida mantém a parcela de 400; uma observação explica que ela fica fora do plano |
| Plano inviável | Mude o saldo de uma dívida para 200.000 | Prazo de 60 meses, com a observação "cobre X% do saldo total" |
| Renda não cobre | Mude as despesas para 5.000 | Disponível de R$ 0,00 e orientação para procurar a Defensoria |

**Comparar com o mock:** rode o front com `$env:VITE_APIS_MOCK = "cartao,superendividamento"` (desde 24/11 tudo vai para a API por padrão). No primeiro teste, o mock mostra parcelas maiores, que somam R$ 26.100 para uma dívida de R$ 25.600. É a diferença intencional descrita no PR.

**O que observar:**
- A dívida de veículo aparece sem rótulo de "fora do plano" (DT-07). Hoje só a observação explica.
- As bases legais citadas nas observações ainda precisam ser conferidas (DT-04).

## 5. Pontos gerais para o olho humano

- **Linguagem:** nenhum texto pode dizer "abusivo", "ilegal" ou "você vai ganhar" (regra do time).
- **Avisos:** os textos devem fazer sentido para quem não é da área.
- **Contas:** os valores devem bater com o que a pessoa faria numa calculadora.

## 6. Opcional: extração com um LLM de verdade (DT-03)

Antes de subir a API no passo 1, rode no mesmo terminal (a chave da Anthropic fica só na variável de ambiente; nunca commite a chave):

```powershell
$env:JURO_LLM_API_KEY = "sk-ant-..."
$env:Extracao__Modo = "llm"
$env:Llm__Provedor = "anthropic"
$env:Llm__BaseUrl = "https://api.anthropic.com/"
$env:Llm__Modelo = "claude-haiku-5-5"
```

Depois, repita o upload da seção 3.2 e compare as faturas lidas com `dados\sinteticos\faturas\gabarito`. Custa centavos para as 20 faturas.

## 7. Testes automáticos, para conferir que nada quebrou

```powershell
cd backend
dotnet test                                                                      # 329 testes, todos passando
dotnet run --project tools/JuroAbusivo.Avaliacao -- --md $env:TEMP\avaliacao.md   # deve dar 30/30
```

O relatório da avaliação vai para a pasta temporária do Windows, para não sujar o repositório.

## Anotações da validação

| Teste | OK? | Observação |
|---|---|---|
| 3.1 Pagando o mínimo há 8 meses | | |
| 3.1 Rotativo em 4 de 6 faturas | | |
| 3.1 Parcelou a fatura uma vez | | |
| 3.2 Upload: caminho normal | | |
| 3.2 Upload: mês faltando | | |
| 3.2 Upload: arquivo que não é fatura | | |
| 4 Exemplo da tela | | |
| 4 Veículo fica fora | | |
| 4 Plano inviável | | |
| 4 Renda não cobre | | |
| 5 Linguagem e avisos | | |
| 7 Testes automáticos | | |
