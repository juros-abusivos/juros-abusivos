"""Parâmetros de mercado usados para calibrar os contratos sintéticos."""


def medias_sgs(codigo, valores):
    fonte = (f"https://api.bcb.gov.br/dados/serie/bcdata.sgs.{codigo}/dados"
             "?formato=json&dataInicial=01/11/2025&dataFinal=30/09/2026")
    return {
        mes: {"am": taxa, "fonte": fonte, "nota": f"BC/SGS série {codigo} ({mes}, % a.m.)"}
        for mes, taxa in valores.items()
    }


# Crédito livre para pessoas físicas, em % a.m. Meses de contratação do gabarito
# e setembro de 2026, último mês disponível na consulta de 23/11/2026.
MEDIAS = {
    "credito_pessoal_nao_consignado": medias_sgs(25464, {"2026-07": 6.42, "2026-09": 6.42}),
    "aquisicao_veiculos": medias_sgs(25471, {
        "2025-11": 2.01, "2026-06": 1.97, "2026-08": 1.97, "2026-09": 1.96,
    }),
    "consignado_inss": medias_sgs(25468, {"2026-06": 1.83, "2026-09": 1.76}),
    "consignado_clt": medias_sgs(25466, {"2026-06": 3.66, "2026-09": 3.75}),
    "consignado_servidor_publico": medias_sgs(25467, {"2026-06": 1.80, "2026-09": 1.81}),
    "cartao_rotativo": medias_sgs(25477, {"2026-09": 15.29}),
    "cartao_parcelado": medias_sgs(25478, {"2026-09": 9.37}),
    "cheque_especial": medias_sgs(25463, {"2026-09": 7.53}),
}

# Dispersão observada entre instituições (ranking semanal do BC por instituição)
DISPERSAO = {
    "credito_pessoal_nao_consignado": {
        "min_am": 1.23, "mediana_am": 5.79, "n_instituicoes": 79, "periodo": "03/09/2026 a 10/09/2026",
        "fonte": "https://valorfinal.com.br/guia/taxa-de-juros-emprestimo-pessoal",
        "grandes_bancos_taxa_maxima_am": {"min": 5.86, "max": 10.72, "periodo": "out/2026",
                                           "fonte": "https://www.procon.sp.gov.br/wp-content/uploads/2026/10/RTTXJUROS_10_26.pdf"},
    },
    "aquisicao_veiculos": {
        "min_am": 0.42, "periodo": "15 a 21/09/2026", "nota": "banco de montadora; taxa subsidiada",
        "fonte": "https://www.guardardinheiro.com.br/blog/menores-taxas-financiamento-de-veiculos",
    },
    "consignado_inss": {
        "min_am": 1.49, "periodo": "15 a 21/09/2026",
        "fonte": "https://www.guardardinheiro.com.br/blog/consignado-inss-top-5-menores-juros-banco-central",
    },
    "consignado_clt": {
        "min_am": 1.79, "max_am": 4.98, "periodo": "out/2026 (pesquisa Procon-SP com bancos)",
        "fonte": "https://www.procon.sp.gov.br/wp-content/uploads/2026/10/Relatorio-Emp-Consignado-NP-Out26.pdf",
    },
}

TETOS = {
    "consignado_inss_emprestimo_am": {"valor": 1.85, "fonte": "https://www.jb.com.br/editorias/?p=872",
                                       "nota": "teto CNPS vigente em out/2026; cartão consignado 2,46% a.m."},
    "rotativo_cartao": {"valor": "encargos limitados a 100% do valor original (Lei 14.690/2023, Res. CMN 5.112/2023)",
                        "fonte": "https://rankia.com.br/rotativo-cartao-451-ao-ano-divida-recorde-97-bilhoes-novas-regras-bc/"},
    "cheque_especial_am": {"valor": 8.0, "fonte": "https://www.procon.sp.gov.br/wp-content/uploads/2026/10/RTTXJUROS_10_26.pdf"},
    "margem_consignavel_emprestimo_pct": {"valor": 35, "nota": "margem do empréstimo pessoal consignado; INSS total 45% com cartões",
                                           "fonte": "https://www.jb.com.br/editorias/?p=872"},
}

IOF_PF = {
    "adicional_fixo": 0.0038,
    "diario": 0.000082,
    "dias_max": 365,
    "nota": "Pessoa física: 0,38% fixo + 0,0082% ao dia, limitado a 365 dias (Decreto 6.306/2007; Decreto 12.499/2025)",
    "fonte": "https://valorfinal.com.br/guia/o-que-e-iof",
}

TARIFAS_REFERENCIA = {
    "tarifa_cadastro_veiculos": {"faixa": [600, 1300], "exemplos_jurisprudencia": [999, 1099, 1300],
                                 "fonte": "https://www.admdireito.com.br/jurisprudencia/eme/937.4682.0487.9389",
                                 "nota": "R$ 1.099 considerada válida e abaixo da média; R$ 999 aparece em TJPR"},
    "tarifa_avaliacao_bem": {"faixa": [270, 999],
                             "fonte": "https://www.vademecumprevidenciario.com.br/jurisprudencia/eme/741.4243.1938.1994",
                             "nota": "válida só com prova do serviço (Tema 958/STJ); R$ 270 e R$ 999 aparecem em julgados"},
    "registro_contrato": {"faixa": [200, 400], "fonte": "https://soubrasilia.com/emplacar-carro-zero-df-passo-a-passo/",
                          "nota": "aproximação nossa; varia por estado (ex.: registro no Detran-DF R$ 216 em 2026)"},
    "regras": [
        "Tarifa de cadastro só no início do relacionamento (Súmula 566/STJ)",
        "Seguro: consumidor não pode ser compelido a contratar com o banco ou seguradora indicada (Tema 972/STJ)",
        "Tarifa de avaliação e registro: válidas se o serviço foi prestado e o valor não é excessivo (Tema 958/STJ)",
        "Capitalização mensal: permitida se expressamente pactuada; taxa anual maior que 12x a mensal basta (Súmulas 539 e 541/STJ)",
    ],
}

SALARIO_MINIMO_2026 = 1621.00  # 5 salários mínimos = R$ 8.105 (Desenrola 2.0)
