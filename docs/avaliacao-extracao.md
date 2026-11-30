# Avaliação ponta a ponta (PDF → LLM → motor) — 30 contratos sintéticos

- Entrada: contratos extraídos em `../dados/extracao/20261130-074845/contrato` (30 extraídos, 0 não extraídos)
- Extração feita por: `claude-haiku-5-5`
- Contratos 100% corretos: **30/30**
- Sinais: precisão **100.0 %**, recall **100.0 %** (VP 28, FP 0, FN 0)

| ID | Taxa efetiva a.m. | CET real a.a. | x média | R$ acima da média (total) | Sinais | Resultado |
|---|---|---|---|---|---|---|
| CTR-001 | 5.79% | 117.34% | 0.90 | 0.00 | limpo | OK |
| CTR-002 | 3.89% | 73.77% | 1.97 | 36046.08 | avaliacao_sem_laudo, cet_declarado_menor_que_real, seguro_sem_opcao, taxa_1_5x_media | OK |
| CTR-003 | 1.95% | 28.11% | 1.11 | 1165.08 | acima_teto_inss, margem_consignavel_excedida | OK |
| CTR-004 | 4.19% | 71.25% | 0.65 | 0.00 | limpo | OK |
| CTR-005 | 2.35% | 40.85% | 0.37 | 0.00 | limpo | OK |
| CTR-006 | 16.90% | 1205.15% | 2.63 | 1818.12 | cet_declarado_menor_que_real, seguro_sem_opcao, taxa_2x_media, titulo_capitalizacao_embutido | OK |
| CTR-007 | 19.50% | 838.08% | 3.04 | 4074.60 | taxa_3x_media | OK |
| CTR-008 | 6.10% | 125.36% | 0.95 | 0.00 | cadastro_cliente_existente | OK |
| CTR-009 | 8.45% | 181.87% | 1.32 | 515.04 | cet_declarado_menor_que_real, taxa_efetiva_divergente | OK |
| CTR-010 | 5.20% | 90.84% | 0.81 | 0.00 | capitalizacao_nao_pactuada | OK |
| CTR-011 | 11.90% | 324.09% | 1.85 | 471.80 | iof_acima_do_legal, taxa_1_5x_media | OK |
| CTR-012 | 0.89% | 15.19% | 0.45 | 0.00 | limpo | OK |
| CTR-013 | 0.59% | 13.48% | 0.29 | 0.00 | avaliacao_em_zero_km | OK |
| CTR-014 | 1.89% | 32.03% | 0.96 | 0.00 | limpo | OK |
| CTR-015 | 2.05% | 31.84% | 1.02 | 923.40 | limpo | OK |
| CTR-016 | 3.15% | 59.84% | 1.60 | 17154.24 | servico_acessorio_embutido, taxa_1_5x_media | OK |
| CTR-017 | 4.35% | 79.37% | 2.16 | 40617.00 | taxa_2x_media | OK |
| CTR-018 | 1.62% | 24.86% | 0.82 | 0.00 | limpo | OK |
| CTR-019 | 2.69% | 45.08% | 1.37 | 10427.04 | limpo | OK |
| CTR-020 | 1.79% | 25.64% | 0.98 | 0.00 | limpo | OK |
| CTR-021 | 1.72% | 24.46% | 0.98 | 0.00 | limpo | OK |
| CTR-022 | 1.85% | 29.35% | 1.05 | 262.08 | cet_declarado_menor_que_real, seguro_sem_opcao | OK |
| CTR-023 | 1.66% | 23.68% | 0.91 | 0.00 | limpo | OK |
| CTR-024 | 2.05% | 29.67% | 1.12 | 1107.12 | acima_teto_inss, cet_declarado_menor_que_real, taxa_efetiva_divergente | OK |
| CTR-025 | 4.79% | 82.88% | 1.28 | 1134.24 | limpo | OK |
| CTR-026 | 2.95% | 45.93% | 0.81 | 0.00 | limpo | OK |
| CTR-027 | 4.60% | 85.52% | 1.26 | 3691.80 | margem_consignavel_excedida, seguro_sem_opcao | OK |
| CTR-028 | 3.49% | 57.56% | 0.93 | 0.00 | limpo | OK |
| CTR-029 | 1.98% | 28.46% | 1.10 | 3656.64 | limpo | OK |
| CTR-030 | 2.15% | 31.44% | 1.19 | 2905.20 | limpo | OK |

| Sinal | VP | FP | FN |
|---|---|---|---|
| acima_teto_inss | 2 | 0 | 0 |
| avaliacao_em_zero_km | 1 | 0 | 0 |
| avaliacao_sem_laudo | 1 | 0 | 0 |
| cadastro_cliente_existente | 1 | 0 | 0 |
| capitalizacao_nao_pactuada | 1 | 0 | 0 |
| cet_declarado_menor_que_real | 5 | 0 | 0 |
| iof_acima_do_legal | 1 | 0 | 0 |
| margem_consignavel_excedida | 2 | 0 | 0 |
| seguro_sem_opcao | 4 | 0 | 0 |
| servico_acessorio_embutido | 1 | 0 | 0 |
| taxa_1_5x_media | 3 | 0 | 0 |
| taxa_2x_media | 2 | 0 | 0 |
| taxa_3x_media | 1 | 0 | 0 |
| taxa_efetiva_divergente | 2 | 0 | 0 |
| titulo_capitalizacao_embutido | 1 | 0 | 0 |

## Extração campo a campo

Compara o que o LLM extraiu com o contrato impresso do gabarito. Um campo só conta quando o gabarito ou a extração têm valor.

- Acurácia geral: **100.0 %** (593/593 campos)
- Entram no cálculo: **100.0 %** (380/380)
- Decidem sinais: **100.0 %** (135/135)
- Identificação: **100.0 %** (78/78)
- Contratos com todos os campos de cálculo certos: **30/30**

| Campo | Grupo | Certos | Acurácia | Contratos com erro |
|---|---|---|---|---|
| modalidade | Entram no cálculo | 30/30 | 100.0 % |  |
| data_emissao | Entram no cálculo | 30/30 | 100.0 % |  |
| primeiro_vencimento | Entram no cálculo | 30/30 | 100.0 % |  |
| numero_parcelas | Entram no cálculo | 30/30 | 100.0 % |  |
| valor_parcela | Entram no cálculo | 30/30 | 100.0 % |  |
| valor_liberado | Entram no cálculo | 30/30 | 100.0 % |  |
| valor_total_financiado | Entram no cálculo | 30/30 | 100.0 % |  |
| iof | Entram no cálculo | 30/30 | 100.0 % |  |
| seguro.premio | Entram no cálculo | 8/8 | 100.0 % |  |
| taxa_juros_am_declarada | Entram no cálculo | 30/30 | 100.0 % |  |
| taxa_juros_aa_declarada | Entram no cálculo | 30/30 | 100.0 % |  |
| cet_am_declarado | Entram no cálculo | 30/30 | 100.0 % |  |
| cet_aa_declarado | Entram no cálculo | 30/30 | 100.0 % |  |
| tarifas | Entram no cálculo | 12/12 | 100.0 % |  |
| seguro.optou | Decidem sinais | 9/9 | 100.0 % |  |
| seguro.termo_apartado | Decidem sinais | 9/9 | 100.0 % |  |
| capitalizacao_mensal_pactuada | Decidem sinais | 30/30 | 100.0 % |  |
| cliente.renda_mensal | Decidem sinais | 30/30 | 100.0 % |  |
| cliente.cliente_desde | Decidem sinais | 30/30 | 100.0 % |  |
| veiculo.zero_km | Decidem sinais | 9/9 | 100.0 % |  |
| cliente.parcelas_consignadas_existentes | Decidem sinais | 12/12 | 100.0 % |  |
| veiculo.laudo_avaliacao | Decidem sinais | 6/6 | 100.0 % |  |
| instituicao.nome | Identificação | 30/30 | 100.0 % |  |
| instituicao.cnpj | Identificação | 30/30 | 100.0 % |  |
| seguro.seguradora | Identificação | 9/9 | 100.0 % |  |
| veiculo.descricao | Identificação | 9/9 | 100.0 % |  |
