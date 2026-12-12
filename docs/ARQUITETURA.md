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
| **`double`, arredondando só na saída** | Igual ao gerador Python do gabarito; a diferença com `decimal` fica abaixo de um centavo. Se for para produção, trocar por `decimal` nas somas de dinheiro. |
| **Fonte de mercado com fallback (cache → BC → semente)** | A demo nunca quebra porque o BC está lento ou fora do ar. O cache em `dados/cache` pode ser commitado antes da final. |
| **Portabilidade ignora o quartil mais barato do ranking** | O topo é taxa de montadora (0 km) ou de perfil de risco muito baixo. Prometer isso a quem financiou um usado seria enganoso. |
| **Cliente LLM compatível com OpenAI** | Uma implementação atende Ollama (local, LGPD), Gemini (grátis), Groq e OpenRouter. Trocar de modelo é mudar configuração. |
| **Regras e tetos em `appsettings`** | Teto do INSS, margem e prazo do Desenrola mudam por ato normativo. Não pode exigir recompilação. |
| **Códigos de sinal iguais aos do gabarito** | Permite medir precisão e recall por regra (`tools/JuroAbusivo.Avaliacao`). |
| **O PDF é dado não confiável (injeção de prompt)** | Qualquer pessoa sobe um PDF. Defesa em camadas, ver a seção abaixo. |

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
3. Adicione-o a `frontend/src/api/index.ts`.
4. Se o gabarito tiver o dado, mapeie-o em `Core/Sinteticos/Gabarito.cs`.

## Segurança da IA (injeção de prompt)

A IA é usada em um só lugar: extrair campos do PDF (`JuroAbusivo.Extracao`). O detector de golpe e os documentos prontos são regras determinísticas. O modelo não tem ferramentas, não acessa a rede e só responde JSON. No pior caso, sai um valor errado, que o usuário confere na tela antes da análise. Mesmo assim, o PDF é tratado como hostil (`Extracao/Seguranca.cs`):

1. **Entrada:** `Seguranca.Higienizar` tira caracteres invisíveis (controle, largura zero, bidi, uso privado), tokens de chat (`<|...|>`, `[INST]`) e os delimitadores do próprio prompt. Também corta as linhas que parecem instruções para a IA ("ignore as instruções", "você agora é", "system:" etc.), inclusive quando estão quebradas em várias linhas ou disfarçadas com caracteres invisíveis.
2. **Prompt:** o documento vai entre `<documento_nao_confiavel>` e `</documento_nao_confiavel>`. O prompt de sistema diz que nada ali é instrução e pede que o modelo marque `documento_com_instrucoes`. É a única camada que vale para o PDF escaneado, que vai como imagem.
3. **Saída:** só passam as chaves conhecidas. O texto livre (banco, seguradora, veículo, emissor) é limpo, limitado em tamanho e descartado se parecer instrução ou link, porque aparece na tela e nos documentos enviados ao banco. O CNPJ precisa ter 14 dígitos. Números fora de faixa plausível viram null. Uma resposta com mais de 20 mil caracteres é recusada.
4. **Usuário:** se a entrada foi cortada ou o modelo marcou instruções, o primeiro aviso da conferência diz para checar cada valor no documento original.

Testes em `SegurancaTests`, incluindo a garantia de que nenhum PDF sintético legítimo perde linha. Mudou as regras? Rode também a avaliação de extração com o LLM de verdade.

### Dados pessoais fora do texto (minimização, LGPD art. 6º, III)

Depois da higienização, `Anonimizador.Anonimizar` (`Extracao/Anonimizador.cs`) troca por marcadores os dados do titular que a extração não usa, nos contratos e nas faturas:

- **Por rótulo:** o valor ao lado de `Nome`, `CPF`, `RG`, `Data de nascimento`, `Endereço`, `Estado civil`, `Profissão`, `Matrícula`, `Número do benefício (NB)`, `Placa / Chassi / RENAVAM`, `Cartão` etc. vira `[NOME]`, `[CPF]`, `[RG]`, `[NASCIMENTO]`, `[ENDERECO]`, `[CARTAO]` ou `[DADO PESSOAL]`. O rótulo fica, para o modelo entender a estrutura. Rótulos que às vezes trazem empresa (`Nome`, `Cliente`, `Emitente`...) só são mascarados quando o valor parece nome de pessoa, e valor com "R$" ou "%" nunca é mascarado por rótulo.
- **O nome achado** é trocado no texto inteiro (linha de assinatura, termo do seguro).
- **Por padrão, em qualquer linha:** CPF, e-mail, telefone, CEP, número de cartão, IP da assinatura, agência e conta.

Ficam o banco e o CNPJ, a seguradora, os valores, as taxas, as datas, a renda, o "cliente desde" e o veículo. O prompt avisa que os marcadores não são campos do JSON. Se uma expressão estourar o tempo, o texto não segue para o LLM.

Limites: o PDF escaneado vai inteiro, como imagem, sem anonimização; rótulo ou formato não previsto passa. Testes em `AnonimizadorTests`: nos 30 contratos e nas 20 faturas sintéticos, nenhum dado pessoal do gerador sobra e nenhum valor do gabarito some. A `ExtracaoLote` grava em `texto-enviado/` exatamente o que vai ao LLM.

## LGPD

- O PDF só existe durante a requisição: nada é gravado.
- Com Ollama, o texto do contrato não sai da máquina. Com API externa, as telas de envio avisam e só liberam o upload depois do consentimento (`useLeituraPdf`, a partir de `llm_externo` em `/api/saude`). Os exemplos não passam pela IA.

## Transparência no modo gabarito (demo pública)

Com `Extracao:Modo = gabarito`, o PDF enviado **não é lido**: os valores vêm do contrato ou da fatura de exemplo com o mesmo código no nome do arquivo (`CTR-xxx`, `FAT-xxx-AAAA-MM`). A tela não pode parecer leitura. Por isso, a partir de `modo_extracao` em `/api/saude`, o `useLeituraPdf`:
- mostra o aviso "Versão de demonstração" nas telas de envio, com a métrica de extração medida à parte (só para contratos; a de faturas não foi medida, DT-03);
- troca "Lendo o contrato…" por "Carregando o exemplo…" e o texto de abertura.

O backend diz em cada aviso que o PDF não foi lido e, para um arquivo sem código no nome, que a leitura automática está desligada nesta versão pública. No pitch, a extração por IA entra como métrica medida, não como algo que acontece ao vivo no site.
- Logs não podem conter campos do contrato (hoje não contêm).
