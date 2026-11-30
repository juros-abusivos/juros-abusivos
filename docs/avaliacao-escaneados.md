# Avaliação ponta a ponta (PDF → LLM → motor) — 5 contratos sintéticos

- Entrada: contratos extraídos em `../dados/extracao/20261130-074920/contrato` (5 extraídos, 0 não extraídos)
- Extração feita por: `claude-haiku-5-5`
- Contratos 100% corretos: **5/5**
- Sinais: precisão **100.0 %**, recall **100.0 %** (VP 10, FP 0, FN 0)

| ID | Taxa efetiva a.m. | CET real a.a. | x média | R$ acima da média (total) | Sinais | Resultado |
|---|---|---|---|---|---|---|
| CTR-001 | 5.79% | 117.34% | 0.90 | 0.00 | limpo | OK |
| CTR-002 | 3.89% | 73.77% | 1.97 | 36046.08 | avaliacao_sem_laudo, cet_declarado_menor_que_real, seguro_sem_opcao, taxa_1_5x_media | OK |
| CTR-003 | 1.95% | 28.11% | 1.11 | 1165.08 | acima_teto_inss, margem_consignavel_excedida | OK |
| CTR-017 | 4.35% | 79.37% | 2.16 | 40617.00 | taxa_2x_media | OK |
| CTR-024 | 2.05% | 29.67% | 1.12 | 1107.12 | acima_teto_inss, cet_declarado_menor_que_real, taxa_efetiva_divergente | OK |

| Sinal | VP | FP | FN |
|---|---|---|---|
| acima_teto_inss | 2 | 0 | 0 |
| avaliacao_sem_laudo | 1 | 0 | 0 |
| cet_declarado_menor_que_real | 2 | 0 | 0 |
| margem_consignavel_excedida | 1 | 0 | 0 |
| seguro_sem_opcao | 1 | 0 | 0 |
| taxa_1_5x_media | 1 | 0 | 0 |
| taxa_2x_media | 1 | 0 | 0 |
| taxa_efetiva_divergente | 1 | 0 | 0 |

## Extração campo a campo

Compara o que o LLM extraiu com o contrato impresso do gabarito. Um campo só conta quando o gabarito ou a extração têm valor.

- Acurácia geral: **100.0 %** (102/102 campos)
- Entram no cálculo: **100.0 %** (64/64)
- Decidem sinais: **100.0 %** (24/24)
- Identificação: **100.0 %** (14/14)
- Contratos com todos os campos de cálculo certos: **5/5**

| Campo | Grupo | Certos | Acurácia | Contratos com erro |
|---|---|---|---|---|
| modalidade | Entram no cálculo | 5/5 | 100.0 % |  |
| data_emissao | Entram no cálculo | 5/5 | 100.0 % |  |
| primeiro_vencimento | Entram no cálculo | 5/5 | 100.0 % |  |
| numero_parcelas | Entram no cálculo | 5/5 | 100.0 % |  |
| valor_parcela | Entram no cálculo | 5/5 | 100.0 % |  |
| valor_liberado | Entram no cálculo | 5/5 | 100.0 % |  |
| valor_total_financiado | Entram no cálculo | 5/5 | 100.0 % |  |
| iof | Entram no cálculo | 5/5 | 100.0 % |  |
| seguro.premio | Entram no cálculo | 2/2 | 100.0 % |  |
| taxa_juros_am_declarada | Entram no cálculo | 5/5 | 100.0 % |  |
| taxa_juros_aa_declarada | Entram no cálculo | 5/5 | 100.0 % |  |
| cet_am_declarado | Entram no cálculo | 5/5 | 100.0 % |  |
| cet_aa_declarado | Entram no cálculo | 5/5 | 100.0 % |  |
| tarifas | Entram no cálculo | 2/2 | 100.0 % |  |
| seguro.optou | Decidem sinais | 2/2 | 100.0 % |  |
| seguro.termo_apartado | Decidem sinais | 2/2 | 100.0 % |  |
| capitalizacao_mensal_pactuada | Decidem sinais | 5/5 | 100.0 % |  |
| cliente.renda_mensal | Decidem sinais | 5/5 | 100.0 % |  |
| cliente.cliente_desde | Decidem sinais | 5/5 | 100.0 % |  |
| veiculo.zero_km | Decidem sinais | 2/2 | 100.0 % |  |
| cliente.parcelas_consignadas_existentes | Decidem sinais | 2/2 | 100.0 % |  |
| veiculo.laudo_avaliacao | Decidem sinais | 1/1 | 100.0 % |  |
| instituicao.nome | Identificação | 5/5 | 100.0 % |  |
| instituicao.cnpj | Identificação | 5/5 | 100.0 % |  |
| seguro.seguradora | Identificação | 2/2 | 100.0 % |  |
| veiculo.descricao | Identificação | 2/2 | 100.0 % |  |
