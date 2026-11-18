# Contratos sintéticos

São 30 Cédulas de Crédito Bancário **fictícias**, calibradas pelo mercado de 2025–2026. Cada uma tem um gabarito. Instituições, pessoas, CPFs e CNPJs são inventados; CPFs e CNPJs têm dígito verificador **propositalmente inválido**.

| Caminho | Conteúdo |
|---|---|
| `pdf/` | 30 PDFs com camada de texto |
| `pdf_escaneado/` | 5 versões em imagem (CTR-001, 002, 003, 017 e 024): páginas 1 e 2 e, se houver, o laudo de vistoria, com rotação, desfoque e ruído. Geradas por `gerador/escanear.py` |
| `gabarito/CTR-xxx.json` | `contrato_impresso` (o que a extração deve achar) + `gabarito` (cálculo real, mercado, sinais esperados) |
| `gabarito.csv` | Uma linha por contrato |
| `referencias_mercado.json` | Médias do BC por modalidade e mês, dispersão, tetos, IOF e tarifas, com fonte |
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
