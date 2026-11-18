# Arquitetura

## Fluxo

```mermaid
flowchart LR
  U[Usuário] -->|PDF| EX[Extração<br/>PdfPig + LLM]
  EX -->|campos + avisos| CF[Tela Confira<br/>usuário corrige]
  CF -->|ContratoExtraido| AN[AnalisadorContrato]
  AN --> FIN[Financeiro<br/>TIR · CET · IOF]
  AN --> MER[Mercado<br/>cache → SGS/Olinda → semente]
  AN --> SIN[DetectorSinais]
  AN -->|ResultadoAnalise| R[Tela Entenda]
  R --> SAI[Saídas<br/>portabilidade · Desenrola · documentos]
```

## Decisões

| Decisão | Por quê |
|---|---|
| **O LLM só extrai; o cálculo é C# determinístico** | Número errado no palco mata o projeto. O motor bate 30/30 com o gabarito; um LLM calculando não bateria. |
| **O usuário confirma campo a campo antes de analisar** | Protege contra erro de OCR e LLM. Também é a melhor resposta para "e se a IA errar?" do júri. |
| **Taxa efetiva = TIR do fluxo real (base 30 dias corridos)** | Igual à planilha de evolução de uma CCB. Revela a parcela que "não fecha" com a taxa declarada (CTR-009 e CTR-024). |
| **CET pela Res. CMN 3.517 (base 365, sobre o valor liberado)** | É a definição legal. Revela tarifas e seguros embutidos (CTR-002: 62,76% declarado contra 73,77% real). |
| **Bisseção em vez de Newton** | Converge sempre, inclusive com CET acima de 1.000% a.a. (CTR-006). |
| **Taxas em `double`; somas de dinheiro em `decimal` (`Financeiro/Dinheiro.cs`)** | TIR, CET, Price e IOF usam potência e bisseção, que o `decimal` não tem, e o gabarito Python é calculado em ponto flutuante: ficam em `double`. Totais, encargos, saldos e economias somam em `decimal` e arredondam em centavos (`Dinheiro.Somar`, `Subtrair`, `Multiplicar`), o que evita 0,1 + 0,2 = 0,30000000000000004 e arredonda 2,675 para 2,68 como o Python. Os modelos continuam `double`. Desde 18/11; a avaliação continuou 30/30 com o relatório idêntico. |
| **Fonte de mercado com fallback (cache → BC → semente)** | A demo nunca quebra porque o BC está lento ou fora do ar. O cache em `dados/cache` pode ser commitado antes da final. |
| **Portabilidade ignora o quartil mais barato do ranking** | O topo é taxa de montadora (0 km) ou de perfil de risco muito baixo. Prometer isso a quem financiou um usado seria enganoso. |
| **Cliente LLM compatível com OpenAI** | Uma implementação atende Ollama (local, LGPD), Gemini (grátis), Groq e OpenRouter. Trocar de modelo é mudar configuração. |
| **Regras e tetos em `appsettings`** | Teto do INSS, margem e prazo do Desenrola mudam por ato normativo. Não pode exigir recompilação. |
| **Códigos de sinal iguais aos do gabarito** | Permite medir precisão e recall por regra (`tools/JuroAbusivo.Avaliacao`). |

## Dependências entre projetos

```
Financeiro  ←  Core  ←  Mercado
                 ↑   ←  Extracao
                 └── Api (referencia todos) · Avaliacao (Core + Mercado) · Testes (Core + Mercado)
```

`Financeiro` não conhece o domínio. `Core` não conhece HTTP nem LLM: fala com o mercado pela interface `IFonteTaxasMercado`.

## Contrato de dados

O `ContratoExtraido` (em `Core/Modelos/Contrato.cs`) é o centro do sistema. Ele é a saída da extração, a entrada da análise e o formato dos exemplos.

Para adicionar um campo:
1. Adicione o campo ao record.
2. Adicione-o ao exemplo em `Extracao/Prompt.cs`.
3. Adicione-o a `frontend/src/api.ts`.
4. Se o gabarito tiver o dado, mapeie-o em `Core/Sinteticos/Gabarito.cs`.

## LGPD

- O PDF só existe durante a requisição: nada é gravado.
- Com Ollama, o texto do contrato não sai da máquina. Com API externa, avisar o usuário na tela.
- Logs não podem conter campos do contrato (hoje não contêm).
