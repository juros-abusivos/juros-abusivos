# Contratos sintéticos

São 30 Cédulas de Crédito Bancário **fictícias**, calibradas pelo mercado de 2025–2026. Cada uma tem um gabarito. Instituições, pessoas, CPFs e CNPJs são inventados; CPFs e CNPJs têm dígito verificador **propositalmente inválido**.

| Caminho | Conteúdo |
|---|---|
| `pdf/` | 30 PDFs com camada de texto |
| `pdf_escaneado/` | 5 versões em imagem (CTR-001, 002, 003, 017 e 024): páginas 1 e 2 e, se houver, o laudo de vistoria, com rotação, desfoque e ruído. Geradas por `gerador/escanear.py` |
| `gabarito/CTR-xxx.json` | `contrato_impresso` (o que a extração deve achar) + `gabarito` (cálculo real, mercado, sinais esperados) |
| `gabarito.csv` | Uma linha por contrato |
| `referencias_mercado.json` | Médias mensais oficiais do SGS por modalidade, dispersão, tetos, IOF e tarifas, com fonte |
| `gerador/` | Scripts Python que geram tudo |

Composição: 16 contratos limpos e 14 com sinais (28 sinais no total). Os limpos medem falso positivo.

## Regerar

```bash
cd gerador
pip install python-dateutil pillow playwright pypdfium2
python3 gerar.py      # escreve em gerador/saida/
python3 render.py     # PDFs (usa Chrome em /usr/bin/google-chrome; ajuste o caminho no Windows)
```

Depois copie `gerador/saida/*` para esta pasta e rode a avaliação do backend.

# Faturas de cartão sintéticas (espaço E3)

Os 3 conjuntos do mock do front (`frontend/src/api/mocks/cartao.ts`), com a mesma regra mês a mês. Emissores, titulares e CPFs são fictícios.

| Código | `id` no front | Faturas | O que testa | Sinais esperados |
|---|---|---|---|---|
| FAT-001 | `rotativo-longo` | 8 (mar–out/2026) | Só o mínimo desde março; encargos de R$ 3.687,59 sobre R$ 2.800,00 originais | `teto_rotativo_ultrapassado`, `padrao_vulnerabilidade` |
| FAT-002 | `tres-em-seis` | 6 (mai–out/2026) | Rotativo em 4 de 6 faturas, longe do teto | `padrao_vulnerabilidade` |
| FAT-003 | `parcelou` | 6 (mai–out/2026) | Parcelou uma fatura em 10x e paga o resto em dia | nenhum (mede falso positivo) |

| Caminho | Conteúdo |
|---|---|
| `faturas/pdf/FAT-xxx/FAT-xxx-AAAA-MM.pdf` | Um PDF por fatura mensal (20 no total), com camada de texto |
| `faturas/gabarito/FAT-xxx.json` | `conjunto` (o `ConjuntoFaturas` que `/api/cartao/exemplos` devolve e que a extração deve achar) + `gabarito.analise` (a `AnaliseCartao` esperada: teto, padrão 3 em 6, saldo, saídas e sinais) |
| `faturas/gabarito.csv` | Uma linha por conjunto |

Cada PDF é a fatura fechada como o app a exporta depois do vencimento. O quadro **Situação do pagamento** traz o valor pago, a multa e os juros de mora (quando pagou menos que o mínimo) e o que foi para o rotativo ou para o parcelamento. Assim cada PDF tem todos os campos da sua `FaturaExtraida`.

Convenções herdadas do mock, que o backend deve seguir:
- O mês de referência é o mês do vencimento (dia 10).
- Multa de 2% e juros de mora de 1% incidem sobre a diferença entre o mínimo e o pago, e entram no rotativo.
- No mês em que a fatura é parcelada, `valor_pago = total` e `saldo_rotativo = 0`.
- `parcelamento_fatura` da fatura M é o parcelamento que cobra parcela em M.

As taxas do rotativo (15,29%), parcelamento (9,37%), crédito pessoal (6,42%) e consignado CLT (3,75%) coincidem com as médias mensais do SGS em setembro de 2026. A opção de crédito pessoal mais barato usa a taxa de 4,2% a.m. do cenário sintético. Se os parâmetros mudarem, regere o gabarito.

```bash
cd gerador
python faturas.py --pdf    # escreve em gerador/saida/faturas/; usa o Chromium do Playwright (CHROME=<caminho> para outro)
```

Depois copie `gerador/saida/faturas/{pdf,gabarito,gabarito.csv}` para `faturas/`.
