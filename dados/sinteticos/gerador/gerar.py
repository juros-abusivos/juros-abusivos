"""Gera 30 contratos sintéticos (CCB) do mercado brasileiro + gabarito.

Uso: python3 gerar.py  ->  saida/
"""
import csv
import hashlib
import json
import random
import shutil
from datetime import date, datetime
from pathlib import Path

from financeiro import (aa, cet, datas_vencimento, dias, montar_operacao, r2, tabela_price,
                        taxa_implicita, iof_correto, pmt_dias)
from especificacoes import CONTRATOS, INSTITUICOES, SEGURADORA_INDEPENDENTE
from mercado import (MEDIAS, DISPERSAO, TETOS, IOF_PF, TARIFAS_REFERENCIA, SALARIO_MINIMO_2026)

DATA_REFERENCIA = date(2026, 11, 10)  # "hoje" do dataset: parcelas vencidas até aqui contam como pagas
SAIDA = Path(__file__).parent / "saida"
AVISO = "DOCUMENTO SINTÉTICO PARA TESTES – SEM VALOR LEGAL – DADOS FICTÍCIOS"

NOMES_F = ["Maria Aparecida", "Ana Paula", "Juliana", "Fernanda", "Patrícia", "Aline", "Camila", "Luciana", "Sandra",
           "Francisca", "Adriana", "Vanessa", "Rosângela", "Daniela", "Simone", "Cláudia", "Tatiane", "Raimunda"]
NOMES_M = ["José Carlos", "João Paulo", "Antônio", "Francisco", "Carlos Eduardo", "Paulo Roberto", "Lucas", "Marcos",
           "Rafael", "Luiz Fernando", "Sebastião", "Gabriel", "Rodrigo", "Edson", "Leandro", "Márcio", "Raimundo", "Diego"]
SOBRENOMES = ["da Silva", "dos Santos", "Oliveira", "Souza", "Rodrigues", "Ferreira", "Alves", "Pereira", "Lima",
              "Gomes", "Ribeiro", "Carvalho", "Almeida", "Lopes", "Soares", "Fernandes", "Vieira", "Barbosa",
              "Rocha", "Dias", "Nascimento", "Andrade", "Moreira", "Nunes", "Marques", "Machado", "Mendes", "Freitas"]
RUAS = ["Rua das Acácias", "Rua Coronel Pacheco", "Av. Brasil", "Rua São Benedito", "Travessa Santa Luzia",
        "Rua Dom Pedro II", "Rua Sete de Setembro", "Av. Getúlio Vargas", "Rua Padre Anchieta", "Rua das Palmeiras",
        "Rua Tiradentes", "Rua Rui Barbosa", "Rua Monte Castelo", "Av. Independência"]
BAIRROS = ["Centro", "Jardim América", "Vila Nova", "Santa Mônica", "Boa Vista", "Cidade Nova", "Parque das Flores",
           "São José", "Liberdade", "Industrial"]

MODALIDADE_TXT = {
    "credito_pessoal_nao_consignado": "EMPRÉSTIMO PESSOAL (CRÉDITO PESSOAL NÃO CONSIGNADO)",
    "aquisicao_veiculos": "FINANCIAMENTO DE VEÍCULO – CDC COM ALIENAÇÃO FIDUCIÁRIA",
    "consignado_inss": "EMPRÉSTIMO PESSOAL CONSIGNADO EM BENEFÍCIO PREVIDENCIÁRIO (INSS)",
    "consignado_clt": "EMPRÉSTIMO CONSIGNADO – PROGRAMA CRÉDITO DO TRABALHADOR",
    "consignado_servidor_publico": "EMPRÉSTIMO CONSIGNADO EM FOLHA DE PAGAMENTO – SERVIDOR PÚBLICO",
}
NOME_TARIFA = {"cadastro": "Tarifa de cadastro", "avaliacao": "Tarifa de avaliação do bem dado em garantia",
               "registro": "Despesa de registro do contrato (gravame)",
               "titulo_capitalizacao": "Título de capitalização (pagamento único)",
               "assistencia": "Assistência 24h veicular (plano para todo o prazo)"}

# ---------------------------------------------------------------- utilidades

def brl(v):
    s = f"{v:,.2f}"
    return "R$ " + s.replace(",", "X").replace(".", ",").replace("X", ".")


def pct(v, casas=2):
    return f"{v:.{casas}f}".replace(".", ",") + "%"


def dbr(d):
    if isinstance(d, str):
        d = date.fromisoformat(d)
    return d.strftime("%d/%m/%Y")


def dv_mod11(nums, pesos):
    s = sum(n * p for n, p in zip(nums, pesos))
    r = s % 11
    return 0 if r < 2 else 11 - r


def cpf_ficticio(rng):
    """CPF com dígitos verificadores INTENCIONALMENTE inválidos (não pode coincidir com pessoa real)."""
    base = [rng.randint(0, 9) for _ in range(9)]
    d1 = dv_mod11(base, range(10, 1, -1))
    d2 = dv_mod11(base + [d1], range(11, 1, -1))
    d1 = (d1 + 1) % 10  # quebra o DV de propósito
    n = base + [d1, d2]
    s = "".join(map(str, n))
    return f"{s[:3]}.{s[3:6]}.{s[6:9]}-{s[9:]}"


def cnpj_ficticio(seed):
    rng = random.Random(seed)
    base = [rng.randint(0, 9) for _ in range(8)] + [0, 0, 0, 1]
    d1 = dv_mod11(base, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2])
    d2 = dv_mod11(base + [d1], [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2])
    d1 = (d1 + 1) % 10  # DV inválido de propósito
    s = "".join(map(str, base + [d1, d2]))
    return f"{s[:2]}.{s[2:5]}.{s[5:8]}/{s[8:12]}-{s[12:]}"


CEP_PREFIXO = {"São Paulo/SP": (1, 5), "Campinas/SP": (13, 13), "Belo Horizonte/MG": (30, 31), "Recife/PE": (50, 52),
               "Salvador/BA": (40, 41), "Fortaleza/CE": (60, 61), "Curitiba/PR": (80, 82), "Porto Alegre/RS": (90, 91),
               "Goiânia/GO": (74, 74), "Belém/PA": (66, 66), "Florianópolis/SC": (88, 88), "Rio de Janeiro/RJ": (20, 23)}


def cep(cidade, rng):
    a, b = CEP_PREFIXO[cidade]
    return f"{rng.randint(a, b):02d}{rng.randint(0, 999):03d}-{rng.randint(0, 999):03d}"


ESPECIES = {"21": "21 – Pensão por morte previdenciária", "32": "32 – Aposentadoria por invalidez previdenciária",
            "41": "41 – Aposentadoria por idade", "42": "42 – Aposentadoria por tempo de contribuição"}


def placa(rng):
    L = "ABCDEFGHJKLMNPRSTUVWXYZ"
    return f"{rng.choice(L)}{rng.choice(L)}{rng.choice(L)}{rng.randint(0,9)}{rng.choice(L)}{rng.randint(0,9)}{rng.randint(0,9)}"


def chassi(rng):
    c = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789"
    return "9" + "".join(rng.choice(c) for _ in range(16))


# ---------------------------------------------------------------- montagem de cada contrato

def montar(spec):
    rng = random.Random(spec["id"])
    inst = INSTITUICOES[spec["inst"]]
    inst = dict(inst, cnpj=cnpj_ficticio(spec["inst"]))
    emissao = date.fromisoformat(spec["emissao"])
    mes = spec["emissao"][:7]
    mod = spec["modalidade"]
    irr = set(spec["irregularidades"])
    cli = spec["cliente"]

    # Pessoa
    primeiro = rng.choice(NOMES_F if cli["sexo"] == "F" else NOMES_M)
    nome = f"{primeiro} {rng.choice(SOBRENOMES)} {rng.choice(SOBRENOMES)}"
    nasc = date(rng.randint(1950, 1962) if mod == "consignado_inss" else rng.randint(1970, 2000), rng.randint(1, 12), rng.randint(1, 28))
    pessoa = {
        "nome": nome, "cpf": cpf_ficticio(rng), "rg": f"{rng.randint(10,99)}.{rng.randint(100,999)}.{rng.randint(100,999)}-{rng.randint(0,9)}",
        "nascimento": nasc.isoformat(), "estado_civil": rng.choice(["solteiro(a)", "casado(a)", "divorciado(a)", "união estável", "viúvo(a)"]),
        "profissao": cli["profissao"], "renda_mensal": cli["renda"],
        "endereco": f"{rng.choice(RUAS)}, {rng.randint(12, 2400)} – {rng.choice(BAIRROS)} – {cli['cidade']} – CEP {cep(cli['cidade'], rng)}",
        "cidade": cli["cidade"], "perfil": cli["perfil"],
    }
    if "desde" in cli["perfil"]:
        ano = cli["perfil"].split("desde")[1].strip()[:4]
        pessoa["cliente_desde"] = f"{rng.randint(1,12):02d}/{ano}"
    else:
        pessoa["cliente_desde"] = f"{emissao.month:02d}/{emissao.year}"

    # Valor liberado
    veic = spec.get("veiculo")
    if veic:
        liquido = r2(veic["valor"] - veic["entrada"])
    else:
        liquido = spec["liquido"]

    # Encargos financiados
    tarifas = dict(spec["tarifas"])
    seguro = spec.get("seguro")
    premio = 0.0
    seguradora = None
    if seguro and seguro["optou"]:
        premio = r2(liquido * seguro["pct"])
        seguradora = inst["seguradora_grupo"] if seguro["seguradora"] == "SEGURADORA_GRUPO" else SEGURADORA_INDEPENDENTE
    elif seguro:
        seguradora = inst["seguradora_grupo"] if seguro["seguradora"] == "SEGURADORA_GRUPO" else SEGURADORA_INDEPENDENTE
    encargos = sum(tarifas.values()) + premio

    # Datas
    primeiro_venc = date.fromordinal(emissao.toordinal() + spec["carencia"])
    vencs = datas_vencimento(emissao, primeiro_venc, spec["n"])

    taxa_decl = spec["taxa"]
    taxa_parc = spec.get("taxa_parcela", taxa_decl)
    modo_iof = "errado" if "iof_sem_teto_ou_base_errada" in irr else "correto"
    principal, iof, pmt = montar_operacao(liquido, encargos, taxa_decl, emissao, vencs, modo_iof=modo_iof,
                                          i_parcela=taxa_parc)
    parcelas = [pmt] * spec["n"]
    tabela = tabela_price(principal, taxa_parc, emissao, vencs, pmt)
    parcelas[-1] = tabela[-1]["parcela"]

    # CET real (gabarito) e CET declarado (o que aparece impresso)
    cet_real_am, cet_real_aa = cet(liquido, parcelas, emissao, vencs)
    if "cet_subdeclarado" in irr:
        # Erro plantado: CET calculado como se tarifas e seguro não fossem custo do cliente
        cet_decl_am, cet_decl_aa = cet(liquido + encargos, parcelas, emissao, vencs)
    elif "taxa_efetiva_maior" in irr:
        # Banco declara CET coerente com a taxa declarada, não com a parcela realmente cobrada
        _, _, pmt_decl = montar_operacao(liquido, encargos, taxa_decl, emissao, vencs)
        cet_decl_am, cet_decl_aa = cet(liquido, [pmt_decl] * spec["n"], emissao, vencs)
    else:
        cet_decl_am, cet_decl_aa = cet_real_am, cet_real_aa

    taxa_aa_decl = 12 * taxa_decl if "capitalizacao_nao_pactuada" in irr else aa(taxa_decl)
    taxa_efetiva = taxa_implicita(principal, pmt, emissao, vencs)

    # IOF correto (gabarito)
    iof_ok = iof
    if modo_iof == "errado":
        p_ok, iof_ok, pmt_ok = montar_operacao(liquido, encargos, taxa_decl, emissao, vencs, modo_iof="correto")

    # Referência de mercado
    ref = MEDIAS[mod][mes]
    media_am = ref["am"]
    multiplo = taxa_efetiva / media_am
    pmt_media = r2(pmt_dias(principal, media_am, dias(emissao, vencs)))
    pagas = sum(1 for v in vencs if v <= DATA_REFERENCIA)
    excesso_total = r2(max(0, (pmt - pmt_media) * spec["n"]))
    excesso_ate_hoje = r2(max(0, (pmt - pmt_media) * pagas))

    # Sinais (gabarito)
    sinais = []

    def sinal(codigo, gravidade, explicacao, base):
        sinais.append({"codigo": codigo, "gravidade": gravidade, "explicacao": explicacao, "base": base})

    if multiplo >= 3:
        sinal("taxa_3x_media", "alta", f"Taxa efetiva {pct(taxa_efetiva)} a.m. é {multiplo:.2f}x a média do BC para a modalidade em {mes} ({pct(media_am)} a.m.).",
              "Comparação com a taxa média do BC (REsp 1.061.530/STJ: referência, não teto; Tema 1.378 pendente)")
    elif multiplo >= 2:
        sinal("taxa_2x_media", "alta", f"Taxa efetiva {pct(taxa_efetiva)} a.m. é {multiplo:.2f}x a média ({pct(media_am)} a.m.).",
              "Comparação com a taxa média do BC (referência, não teto)")
    elif multiplo >= 1.5:
        sinal("taxa_1_5x_media", "media", f"Taxa efetiva {pct(taxa_efetiva)} a.m. é {multiplo:.2f}x a média ({pct(media_am)} a.m.).",
              "Comparação com a taxa média do BC (referência, não teto)")
    if mod == "consignado_inss" and taxa_efetiva > TETOS["consignado_inss_emprestimo_am"]["valor"] + 0.005:
        sinal("acima_teto_inss", "alta", f"Taxa efetiva {pct(taxa_efetiva)} a.m. acima do teto de 1,85% a.m. do consignado INSS.",
              "Teto definido pelo INSS após o CNPS (IN PRES/INSS 138/2022)")
    if "taxa_efetiva_maior" in irr:
        sinal("taxa_efetiva_divergente", "alta", f"Contrato declara {pct(taxa_decl)} a.m., mas a parcela de {brl(pmt)} só fecha com {pct(taxa_efetiva)} a.m.",
              "Dever de informação (CDC art. 6º, III; art. 52) e Res. CMN 3.517 (CET)")
    if abs(cet_decl_am - cet_real_am) > 0.005:
        sinal("cet_declarado_menor_que_real", "alta", f"CET declarado {pct(cet_decl_am)} a.m. / {pct(cet_decl_aa)} a.a.; CET real {pct(cet_real_am)} a.m. / {pct(cet_real_aa)} a.a.",
              "Res. CMN 3.517/2007: CET inclui juros, tributos, tarifas, seguros e demais despesas")
    if "capitalizacao_nao_pactuada" in irr:
        sinal("capitalizacao_nao_pactuada", "media", f"Taxa anual impressa ({pct(taxa_aa_decl)}) é exatamente 12x a mensal e não há cláusula de capitalização, mas as parcelas usam juros compostos (equivalente {pct(aa(taxa_decl))} a.a.).",
              "Súmulas 539 e 541/STJ: capitalização mensal exige pactuação expressa")
    if "iof_sem_teto_ou_base_errada" in irr:
        sinal("iof_acima_do_legal", "media", f"IOF cobrado {brl(iof)}; o cálculo aplicou a alíquota diária sobre o valor total até o último vencimento; pela regra (0,38% + 0,0082% ao dia sobre cada amortização, até 365 dias) seria {brl(iof_ok)}.",
              "Decreto 6.306/2007 (alíquotas PF)")
    if "seguro_sem_termo_apartado" in irr:
        sinal("seguro_sem_opcao", "media", f"Seguro prestamista de {brl(premio)} contratado na própria CCB, com seguradora indicada pelo credor ({seguradora}), sem termo separado nem opção de recusa.",
              "Tema 972/STJ (venda casada)")
    if "titulo_capitalizacao" in irr:
        sinal("titulo_capitalizacao_embutido", "media", f"Título de capitalização de {brl(tarifas['titulo_capitalizacao'])} financiado junto com o empréstimo.",
              "CDC art. 39, I (venda casada)")
    if "assistencia_embutida" in irr:
        sinal("servico_acessorio_embutido", "baixa", f"Assistência 24h de {brl(tarifas['assistencia'])} incluída no valor financiado sem campo de aceite.",
              "CDC art. 39, I e III")
    if "avaliacao_sem_laudo" in irr:
        sinal("avaliacao_sem_laudo", "media", f"Tarifa de avaliação de {brl(tarifas['avaliacao'])} sem laudo de vistoria identificado.",
              "Tema 958/STJ: exige prova do serviço")
    if "avaliacao_zero_km" in irr:
        sinal("avaliacao_em_zero_km", "media", f"Tarifa de avaliação de {brl(tarifas['avaliacao'])} cobrada em veículo 0 km, sem laudo.",
              "Tema 958/STJ: exige prova do serviço")
    if "cadastro_cliente_antigo" in irr:
        sinal("cadastro_cliente_existente", "media", f"Tarifa de cadastro de {brl(tarifas['cadastro'])} cobrada de cliente desde {pessoa['cliente_desde']}.",
              "Súmula 566/STJ: só no início do relacionamento")
    margem = None
    if mod.startswith("consignado"):
        existentes = cli.get("parcelas_consignadas_existentes", 0.0)
        margem = (pmt + existentes) / cli["renda"] * 100
        if margem > TETOS["margem_consignavel_emprestimo_pct"]["valor"]:
            sinal("margem_consignavel_excedida", "alta", f"Parcela {brl(pmt)} + consignados existentes {brl(existentes)} = {pct(margem,1)} da renda de {brl(cli['renda'])} (limite 35%).",
                  "Lei 10.820/2003 e regras do convênio (margem de 35% para empréstimo)")

    contrato = {
        "id": spec["id"], "vitrine": spec.get("vitrine"),
        "numero_ccb": f"{inst['prefixo_ccb']}-{emissao.strftime('%Y%m')}-{rng.randint(1000000, 9999999)}-{rng.randint(0,9)}",
        "modalidade": mod, "modalidade_texto": MODALIDADE_TXT[mod],
        "instituicao": {k: inst[k] for k in ["razao", "cnpj", "tipo", "endereco", "sac", "ouvidoria"]},
        "emitente": pessoa,
        "emissao": emissao.isoformat(), "praca": inst["cidade"],
        "veiculo": None,
        "valores": {
            "valor_bem": veic["valor"] if veic else None, "entrada": veic["entrada"] if veic else None,
            "valor_liberado": liquido, "tarifas": tarifas, "seguro_premio": premio,
            "seguradora": seguradora, "iof": iof, "valor_total_financiado": principal,
        },
        "condicoes": {
            "taxa_am_declarada": taxa_decl, "taxa_aa_declarada": r2(taxa_aa_decl),
            "cet_am_declarado": r2(cet_decl_am), "cet_aa_declarado": r2(cet_decl_aa),
            "n_parcelas": spec["n"], "valor_parcela": pmt, "primeiro_vencimento": vencs[0].isoformat(),
            "ultimo_vencimento": vencs[-1].isoformat(), "sistema": "Price (parcelas fixas), juros compostos por dias corridos",
            "forma_pagamento": {"credito_pessoal_nao_consignado": "Débito em conta corrente / boleto",
                                "aquisicao_veiculos": "Boleto bancário mensal",
                                "consignado_inss": "Desconto no benefício previdenciário",
                                "consignado_clt": "Desconto em folha de pagamento via eSocial",
                                "consignado_servidor_publico": "Desconto em folha de pagamento"}[mod],
        },
        "seguro": None if not seguro else {"optou": seguro["optou"], "termo_apartado": seguro["apartado"], "seguradora": seguradora,
                                           "premio": premio},
        "tabela": tabela,
    }
    canais = {
        "AURORA": "Agência / aplicativo do CREDOR", "PINHEIRAL": "Aplicativo do CREDOR", "CREDIVALES": "Posto de atendimento da cooperativa",
        "KAIRO": "Concessionária (ponto de venda)", "VALEVERDE": "Loja revendedora (correspondente no País)",
        "CREDIJA": "Loja física – correspondente Credi Já Promotora de Vendas Ltda.",
        "PREVMAIS": "Correspondente bancário – Mais Vida Promotora de Crédito Ltda.",
        "FOLHAFACIL": "Aplicativo do CREDOR via CTPS Digital",
    }
    contrato["canal"] = canais[spec["inst"]]
    contrato["conta_credito"] = (f"Agência {rng.randint(1,99):04d} · Conta {rng.randint(10000,99999)}-{rng.randint(0,9)} – conta de titularidade do emitente (dados fictícios)")
    if veic:
        contrato["veiculo"] = dict(veic, placa=placa(rng) if not veic["zero_km"] else "A emplacar",
                                   chassi=chassi(rng), renavam=str(rng.randint(10**10, 10**11 - 1)) if not veic["zero_km"] else "A emitir")
    if mod == "consignado_inss":
        contrato["beneficio"] = {"nb": f"{rng.randint(100,199)}.{rng.randint(100,999)}.{rng.randint(100,999)}-{rng.randint(0,9)}",
                                 "especie": cli["perfil"].split("espécie ")[1].rstrip(")"), "valor": cli["renda"],
                                 "consignados_existentes": cli.get("parcelas_consignadas_existentes", 0.0)}
    if mod in ("consignado_clt", "consignado_servidor_publico"):
        contrato["vinculo"] = {"empregador": cli["empregador"], "matricula": str(rng.randint(100000, 999999)),
                               "remuneracao": cli["renda"], "consignados_existentes": cli.get("parcelas_consignadas_existentes", 0.0)}

    gabarito = {
        "id": spec["id"], "irregularidades_plantadas": sorted(irr), "sinais_esperados": sinais,
        "limpo": len(sinais) == 0,
        "calculo_real": {
            "taxa_efetiva_am": round(taxa_efetiva, 4), "taxa_efetiva_aa": round(aa(taxa_efetiva), 2),
            "cet_real_am": round(cet_real_am, 4), "cet_real_aa": round(cet_real_aa, 2),
            "iof_correto": r2(iof_ok), "iof_cobrado": iof,
            "total_pago_previsto": r2(sum(parcelas)), "parcelas_vencidas_ate_ref": pagas,
            "comprometimento_renda_pct": round(margem, 2) if margem is not None else round(pmt / cli["renda"] * 100, 2),
        },
        "referencia_mercado": {
            "mes": mes, "media_bc_am": media_am, "media_bc_aa": round(aa(media_am), 2), "multiplo_da_media": round(multiplo, 2),
            "fonte_media": ref["fonte"], "nota_media": ref["nota"],
            "parcela_se_fosse_a_media": pmt_media,
            "pago_acima_da_media_total_previsto": excesso_total, "pago_acima_da_media_ate_ref": excesso_ate_hoje,
            "data_referencia": DATA_REFERENCIA.isoformat(),
            "aviso": "Diferença em relação à média de mercado é informativa. Não é veredito jurídico de abusividade.",
        },
    }
    return contrato, gabarito, irr


# ---------------------------------------------------------------- HTML da CCB

import base64 as _b64
import io as _io
from PIL import Image as _Img, ImageDraw as _Draw, ImageFont as _Font


def _marca_png():
    W, H = 1240, 1754
    txt = _Img.new("RGBA", (1500, 120), (0, 0, 0, 0))
    try:
        fonte = _Font.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 64)
    except OSError:
        fonte = _Font.load_default()
    _Draw.Draw(txt).text((10, 20), "DOCUMENTO SINTÉTICO PARA TESTES", font=fonte, fill=(200, 0, 0, 22))
    txt = txt.rotate(30, expand=True)
    img = _Img.new("RGBA", (W, H), (0, 0, 0, 0))
    img.paste(txt, ((W - txt.width) // 2, (H - txt.height) // 2), txt)
    buf = _io.BytesIO(); img.save(buf, "PNG")
    return "data:image/png;base64," + _b64.b64encode(buf.getvalue()).decode()


# marca d'água como imagem: não entra na camada de texto do PDF
MARCA_SVG = _marca_png()

CSS = """
@page { size: A4; margin: 16mm 14mm 18mm 14mm; }
body { font-family: 'DejaVu Sans', Arial, sans-serif; font-size: 8.6pt; color: #111; line-height: 1.32; }
h1 { font-size: 11.5pt; text-align: center; margin: 0 0 2px; letter-spacing: .02em; }
h2 { font-size: 9.2pt; background: #e9e9e9; padding: 3px 6px; margin: 10px 0 4px; border: 1px solid #999; }
.sub { text-align: center; font-size: 8pt; margin-bottom: 6px; }
table { width: 100%; border-collapse: collapse; margin-bottom: 4px; }
td, th { border: 1px solid #888; padding: 2.5px 5px; vertical-align: top; }
th { background: #f3f3f3; font-weight: bold; text-align: left; }
td.l { width: 38%; background: #fafafa; }
.num { text-align: right; white-space: nowrap; }
.mini { font-size: 7.4pt; }
.marca { position: fixed; top: 0; left: 0; width: 100%; height: 100%; z-index: -1; }
.clausulas p { margin: 0 0 4px; text-align: justify; }
.box { border: 1px solid #888; padding: 6px 8px; margin: 6px 0; }
.ass { margin-top: 14px; display: flex; gap: 18px; }
.ass div { flex: 1; border-top: 1px solid #333; padding-top: 3px; font-size: 7.6pt; text-align: center; }
.quebra { page-break-before: always; }
.tab td, .tab th { font-size: 7.2pt; padding: 1.6px 4px; }
"""


def linha(l, v):
    return f"<tr><td class='l'>{l}</td><td>{v}</td></tr>"


def html_contrato(c, irr):
    inst, e, v, cond = c["instituicao"], c["emitente"], c["valores"], c["condicoes"]
    mod = c["modalidade"]
    seg = c["seguro"]
    out = [f"<!DOCTYPE html><html><head><meta charset='utf-8'><style>{CSS}</style></head><body>",
           f"<img class='marca' src='{MARCA_SVG}'>",
           f"<h1>CÉDULA DE CRÉDITO BANCÁRIO</h1>",
           f"<div class='sub'><b>{c['modalidade_texto']}</b><br>CCB nº <b>{c['numero_ccb']}</b> · Emitida em {dbr(c['emissao'])} · Praça de pagamento: {c['praca']}</div>"]

    out.append("<h2>I. CREDOR</h2><table>")
    out.append(linha("Razão social", inst["razao"]) + linha("CNPJ", inst["cnpj"]) + linha("Sede", inst["endereco"]))
    out.append("</table>")

    out.append("<h2>II. EMITENTE (DEVEDOR)</h2><table>")
    out.append(linha("Nome", e["nome"]) + linha("CPF", e["cpf"]) + linha("RG", e["rg"]) +
               linha("Data de nascimento", dbr(e["nascimento"])) + linha("Estado civil", e["estado_civil"]) +
               linha("Profissão", e["profissao"]) + linha("Renda mensal declarada", brl(e["renda_mensal"])) +
               linha("Endereço", e["endereco"]) + linha("Cliente desde", e["cliente_desde"]))
    out.append("</table>")

    if c.get("beneficio"):
        b = c["beneficio"]
        out.append("<h2>II-A. DADOS DO BENEFÍCIO (INSS)</h2><table>")
        out.append(linha("Número do benefício (NB)", b["nb"]) + linha("Espécie", ESPECIES[b["especie"]]) +
                   linha("Valor do benefício", brl(b["valor"])) + linha("Outros consignados ativos no benefício", brl(b["consignados_existentes"])))
        out.append("</table>")
    if c.get("vinculo"):
        b = c["vinculo"]
        titulo = "VÍNCULO EMPREGATÍCIO (CTPS DIGITAL / eSOCIAL)" if mod == "consignado_clt" else "VÍNCULO FUNCIONAL"
        out.append(f"<h2>II-A. {titulo}</h2><table>")
        out.append(linha("Empregador / órgão consignante", b["empregador"]) + linha("Matrícula", b["matricula"]) +
                   linha("Remuneração líquida", brl(b["remuneracao"])) + linha("Outros consignados ativos", brl(b["consignados_existentes"])))
        out.append("</table>")

    if c.get("veiculo"):
        vv = c["veiculo"]
        out.append("<h2>III. BEM FINANCIADO E VENDEDOR</h2><table>")
        out.append(linha("Veículo", f"{vv['descricao']} – ano/modelo {vv['ano']} – {'0 km' if vv['zero_km'] else 'usado'}") +
                   linha("Placa / Chassi / RENAVAM", f"{vv['placa']} / {vv['chassi']} / {vv['renavam']}") +
                   linha("Vendedor (favorecido do crédito)", vv["loja"]) +
                   linha("Valor de venda do bem", brl(vv["valor"])) + linha("Entrada paga ao vendedor", brl(vv["entrada"])) +
                   linha("Laudo de avaliação", vv["laudo"] if vv["laudo"] else "—"))
        out.append("</table>")

    out.append("<h2>IV. CARACTERÍSTICAS DA OPERAÇÃO</h2><table>")
    out.append(linha("1. Valor líquido liberado" + (" ao vendedor" if c.get("veiculo") else " ao emitente"), brl(v["valor_liberado"])))
    k = 2
    for chave, val in v["tarifas"].items():
        out.append(linha(f"{k}. {NOME_TARIFA[chave]}", brl(val))); k += 1
    if v["seguro_premio"] > 0:
        out.append(linha(f"{k}. Prêmio de seguro prestamista ({v['seguradora']})", brl(v["seguro_premio"]))); k += 1
    out.append(linha(f"{k}. IOF (financiado)", brl(v["iof"]))); k += 1
    out.append(linha(f"{k}. <b>Valor total do crédito (valor da CCB)</b>", f"<b>{brl(v['valor_total_financiado'])}</b>")); k += 1
    cap = "capitalizados mensalmente" if "capitalizacao_nao_pactuada" not in irr else ""
    out.append(linha(f"{k}. Taxa de juros remuneratórios", f"{pct(cond['taxa_am_declarada'])} ao mês · {pct(cond['taxa_aa_declarada'])} ao ano {('(' + cap + ')') if cap else ''}")); k += 1
    out.append(linha(f"{k}. Custo Efetivo Total (CET)", f"{pct(cond['cet_am_declarado'])} ao mês · {pct(cond['cet_aa_declarado'])} ao ano")); k += 1
    out.append(linha(f"{k}. Prazo e parcelas", f"{cond['n_parcelas']} parcelas mensais e sucessivas de {brl(cond['valor_parcela'])}")); k += 1
    out.append(linha(f"{k}. Vencimentos", f"1ª em {dbr(cond['primeiro_vencimento'])} · última em {dbr(cond['ultimo_vencimento'])}")); k += 1
    out.append(linha(f"{k}. Forma de pagamento", cond["forma_pagamento"])); k += 1
    out.append(linha(f"{k}. Canal de contratação", c["canal"])); k += 1
    if not c.get("veiculo"):
        out.append(linha(f"{k}. Crédito em conta do emitente", c["conta_credito"])); k += 1
    out.append(linha(f"{k}. Sistema de amortização", "Tabela Price – parcelas fixas")); k += 1
    out.append(linha(f"{k}. Encargos por atraso", "Juros remuneratórios à taxa contratada, juros moratórios de 1% ao mês e multa de 2% sobre o valor em atraso")); k += 1
    if c.get("veiculo"):
        out.append(linha(f"{k}. Garantia", "Alienação fiduciária do veículo descrito no item III"))
    out.append("</table>")

    # Cláusulas
    cl = []
    cl.append(f"<b>1. PROMESSA DE PAGAMENTO.</b> Pagarei por esta Cédula de Crédito Bancário, emitida nos termos da Lei nº 10.931/2004, ao CREDOR ou à sua ordem, o valor total do crédito indicado no item IV, acrescido dos encargos aqui pactuados, nas datas e valores indicados no quadro acima e na planilha anexa.")
    if "capitalizacao_nao_pactuada" in irr:
        cl.append("<b>2. JUROS REMUNERATÓRIOS.</b> Sobre o valor total do crédito incidirão juros remuneratórios à taxa indicada no item IV, calculados desde a data de emissão até a data de cada vencimento.")
    else:
        cl.append("<b>2. JUROS REMUNERATÓRIOS E CAPITALIZAÇÃO.</b> Sobre o valor total do crédito incidirão juros remuneratórios à taxa indicada no item IV, capitalizados mensalmente. O EMITENTE declara ciência de que a taxa anual contratada é superior ao duodécuplo da taxa mensal, em razão da capitalização, conforme expressamente aqui pactuado.")
    cl.append("<b>3. TRIBUTOS.</b> O Imposto sobre Operações Financeiras (IOF) incidente sobre esta operação é financiado e integra o valor total do crédito, calculado nos termos do Decreto nº 6.306/2007.")
    cl.append("<b>4. CUSTO EFETIVO TOTAL.</b> O EMITENTE declara ter recebido, antes da contratação, a planilha de cálculo do Custo Efetivo Total (CET), elaborada conforme a Resolução CMN nº 3.517/2007, cuja síntese consta do item IV e do Anexo I.")
    if c.get("veiculo"):
        cl.append("<b>5. TARIFAS E DESPESAS.</b> As tarifas indicadas no item IV observam a Resolução CMN nº 3.919/2010. A despesa de registro corresponde ao registro do gravame junto ao órgão de trânsito competente.")
    elif v["tarifas"]:
        cl.append("<b>5. TARIFAS.</b> As tarifas indicadas no item IV observam a Resolução CMN nº 3.919/2010.")
    else:
        cl.append("<b>5. TARIFAS.</b> Não há cobrança de tarifas nesta operação.")
    if seg and not seg["termo_apartado"] and seg["optou"]:
        cl.append(f"<b>6. SEGURO PRESTAMISTA.</b> O EMITENTE contrata, neste ato, seguro prestamista junto à {seg['seguradora']}, seguradora indicada pelo CREDOR, cujo prêmio, indicado no item IV, integra o valor total do crédito. A cobertura vigerá durante todo o prazo desta Cédula.")
    elif seg:
        cl.append("<b>6. SEGURO.</b> A contratação de seguro prestamista é facultativa, não constitui condição para a concessão do crédito e, quando contratada, é formalizada em Termo de Adesão apartado (Anexo II), podendo o EMITENTE escolher seguradora de sua preferência.")
    else:
        cl.append("<b>6. SEGURO.</b> Não foi contratado seguro vinculado a esta operação. Eventual contratação é facultativa e não condiciona a concessão do crédito.")
    if "titulo_capitalizacao" in irr:
        cl.append("<b>6-A. TÍTULO DE CAPITALIZAÇÃO.</b> O EMITENTE adquire, nesta data, título de capitalização de pagamento único, cujo valor indicado no item IV integra o valor total do crédito.")
    if "assistencia_embutida" in irr:
        cl.append("<b>6-B. ASSISTÊNCIA 24H.</b> Integra esta operação plano de assistência 24h veicular com vigência igual ao prazo do financiamento, cujo valor indicado no item IV compõe o valor total do crédito.")
    if c.get("veiculo"):
        cl.append("<b>7. ALIENAÇÃO FIDUCIÁRIA.</b> Em garantia do cumprimento das obrigações desta Cédula, o EMITENTE aliena fiduciariamente ao CREDOR o veículo descrito no item III, nos termos do art. 66-B da Lei nº 4.728/1965 e do Decreto-Lei nº 911/1969, permanecendo como depositário do bem.")
    if mod == "consignado_inss":
        cl.append("<b>7. AUTORIZAÇÃO DE DESCONTO.</b> O EMITENTE autoriza o INSS a descontar mensalmente de seu benefício o valor da parcela indicada no item IV e a repassá-lo ao CREDOR, nos termos da Lei nº 10.820/2003 e da Instrução Normativa PRES/INSS nº 138/2022, observados o teto de juros e a margem consignável vigentes.")
    if mod == "consignado_clt":
        cl.append("<b>7. DESCONTO EM FOLHA.</b> O EMITENTE autoriza o desconto mensal da parcela em sua remuneração, operacionalizado pelo empregador por meio do eSocial, nos termos da Lei nº 10.820/2003 e da regulamentação do programa Crédito do Trabalhador. Poderão ser oferecidos em garantia, nos limites legais, parcela do saldo da conta vinculada do FGTS e da multa rescisória. Em caso de rescisão, as verbas rescisórias poderão ser utilizadas para amortização, nos limites legais.")
    if mod == "consignado_servidor_publico":
        cl.append("<b>7. DESCONTO EM FOLHA.</b> O EMITENTE autoriza o órgão consignante a descontar mensalmente a parcela de sua remuneração e repassá-la ao CREDOR, observada a margem consignável prevista na legislação aplicável ao seu vínculo.")
    cl.append("<b>8. LIQUIDAÇÃO ANTECIPADA.</b> É assegurado ao EMITENTE liquidar antecipadamente esta Cédula, total ou parcialmente, com redução proporcional dos juros, nos termos da Resolução CMN nº 3.516/2007.")
    cl.append("<b>9. PORTABILIDADE.</b> O EMITENTE poderá transferir esta operação para outra instituição, nos termos da regulamentação do Conselho Monetário Nacional, inclusive por meio do Open Finance quando disponível para a modalidade.")
    cl.append("<b>10. INADIMPLEMENTO E VENCIMENTO ANTECIPADO.</b> O atraso no pagamento sujeitará o EMITENTE aos encargos do item IV. A falta de pagamento de qualquer parcela por mais de 30 dias poderá acarretar o vencimento antecipado da dívida, mediante notificação.")
    cl.append("<b>11. SCR E DADOS PESSOAIS.</b> O EMITENTE autoriza o CREDOR a consultar e registrar informações no Sistema de Informações de Crédito do Banco Central (SCR) e a tratar seus dados pessoais para as finalidades desta operação, nos termos da Lei nº 13.709/2018.")
    cl.append(f"<b>12. ATENDIMENTO.</b> SAC: {inst['sac']} · Ouvidoria: {inst['ouvidoria']} · Banco Central: 145. <i>(contatos fictícios)</i>")
    cl.append(f"<b>13. FORO.</b> Fica eleito o foro do domicílio do EMITENTE.")
    out.append("<h2>V. CLÁUSULAS GERAIS</h2><div class='clausulas'>" + "".join(f"<p>{x}</p>" for x in cl) + "</div>")

    ip = f"203.0.113.{int(hashlib.md5(c['id'].encode()).hexdigest()[:2], 16) % 254 + 1}"
    h = hashlib.sha256((c["id"] + c["numero_ccb"]).encode()).hexdigest()
    hora = f"{10 + int(h[0], 16) % 8:02d}:{int(h[1:3], 16) % 60:02d}"
    out.append(f"<div class='box mini'>Assinado eletronicamente pelo EMITENTE em {dbr(c['emissao'])} às {hora}, IP {ip}, "
               f"mediante autenticação por senha e biometria facial. Código de verificação SHA-256: {h[:40]}…</div>")
    out.append(f"<div class='ass'><div>{e['nome']}<br>EMITENTE</div><div>{inst['razao']}<br>CREDOR</div></div>")

    # Anexo I – CET e planilha
    tot_juros = sum(l["juros"] for l in c["tabela"])
    out.append("<div class='quebra'></div><h2>ANEXO I – DEMONSTRATIVO DO CUSTO EFETIVO TOTAL (Res. CMN 3.517/2007)</h2><table>")
    total = v["valor_total_financiado"]
    comp = [("Valor liberado", v["valor_liberado"])] + [(NOME_TARIFA[k_], val) for k_, val in v["tarifas"].items()]
    if v["seguro_premio"] > 0:
        comp.append(("Seguro prestamista", v["seguro_premio"]))
    comp.append(("IOF", v["iof"]))
    out.append("<tr><th>Componente do valor total do crédito</th><th class='num'>Valor</th><th class='num'>% do total</th></tr>")
    for nome_c, val in comp:
        out.append(f"<tr><td>{nome_c}</td><td class='num'>{brl(val)}</td><td class='num'>{pct(val / total * 100)}</td></tr>")
    out.append(f"<tr><td><b>Valor total do crédito</b></td><td class='num'><b>{brl(total)}</b></td><td class='num'>100,00%</td></tr></table>")
    out.append("<table>" + linha("Total de juros no prazo", brl(tot_juros)) +
               linha("Total a pagar (soma das parcelas)", brl(sum(l['parcela'] for l in c['tabela']))) +
               linha("CET", f"{pct(cond['cet_am_declarado'])} a.m. · {pct(cond['cet_aa_declarado'])} a.a.") + "</table>")
    out.append("<h2>PLANILHA DE EVOLUÇÃO DO SALDO DEVEDOR</h2><table class='tab'><tr><th>Nº</th><th>Vencimento</th><th class='num'>Parcela</th><th class='num'>Juros</th><th class='num'>Amortização</th><th class='num'>Saldo devedor</th></tr>")
    for l in c["tabela"]:
        out.append(f"<tr><td>{l['n']}</td><td>{dbr(l['vencimento'])}</td><td class='num'>{brl(l['parcela'])}</td><td class='num'>{brl(l['juros'])}</td><td class='num'>{brl(l['amortizacao'])}</td><td class='num'>{brl(l['saldo'])}</td></tr>")
    out.append("</table>")

    # Anexo II – Termo de adesão ao seguro (apenas quando apartado)
    if seg and seg["termo_apartado"]:
        out.append("<div class='quebra'></div><h2>ANEXO II – TERMO DE ADESÃO AO SEGURO PRESTAMISTA (INSTRUMENTO APARTADO)</h2>")
        out.append(f"<div class='box'>Seguradora: <b>{seg['seguradora']}</b><br>Estipulante: {inst['razao']}<br>"
                   f"Proponente: {e['nome']} – CPF {e['cpf']}<br>Vinculado à CCB nº {c['numero_ccb']}<br><br>"
                   f"O proponente declara que foi informado de que a contratação deste seguro é <b>facultativa</b>, não é condição para a concessão do crédito "
                   f"e pode ser feita com seguradora de sua livre escolha.<br><br>"
                   f"[{'X' if seg['optou'] else ' '}] SIM, desejo contratar o seguro prestamista, com prêmio único de {brl(seg['premio'] if seg['optou'] else r2(v['valor_liberado'] * 0.048))}, financiado junto à operação.<br>"
                   f"[{' ' if seg['optou'] else 'X'}] NÃO desejo contratar o seguro.<br><br>"
                   f"Coberturas: morte e invalidez permanente total por acidente; desemprego involuntário (para empregados CLT). Carência e exclusões conforme condições gerais.</div>")
        out.append(f"<div class='ass'><div>{e['nome']}<br>PROPONENTE – assinado eletronicamente em {dbr(c['emissao'])}</div></div>")

    # Anexo III – laudo
    if c.get("veiculo") and c["veiculo"]["laudo"]:
        vv = c["veiculo"]
        km = f"{random.Random(c['id']).randint(28000, 118000):,} km".replace(",", ".")
        out.append(f"<div class='quebra'></div><h2>ANEXO III – LAUDO DE VISTORIA E AVALIAÇÃO DO BEM</h2>"
                   f"<table>{linha('Laudo nº', vv['laudo'])}{linha('Data da vistoria', dbr(c['emissao']))}"
                   f"{linha('Veículo', vv['descricao'] + ' ' + vv['ano'])}{linha('Placa / Chassi', vv['placa'] + ' / ' + vv['chassi'])}"
                   f"{linha('Quilometragem aferida', km)}"
                   f"{linha('Estado de conservação', 'Bom – sem avarias estruturais aparentes')}"
                   f"{linha('Valor de avaliação', brl(vv['valor']))}{linha('Vistoriador', 'Vistoria Express Ltda. (empresa fictícia)')}</table>")
    out.append("</body></html>")
    return "".join(out)


# ---------------------------------------------------------------- execução

def main():
    if SAIDA.exists():
        shutil.rmtree(SAIDA)
    (SAIDA / "html").mkdir(parents=True)
    (SAIDA / "pdf").mkdir()
    (SAIDA / "gabarito").mkdir()

    todos, linhas_csv = [], []
    for spec in CONTRATOS:
        c, g, irr = montar(spec)
        html = html_contrato(c, irr)
        (SAIDA / "html" / f"{c['id']}.html").write_text(html, encoding="utf-8")
        reg = {"contrato_impresso": {k: c[k] for k in c if k != "tabela"}, "gabarito": g}
        (SAIDA / "gabarito" / f"{c['id']}.json").write_text(json.dumps(reg, ensure_ascii=False, indent=2), encoding="utf-8")
        todos.append(reg)
        linhas_csv.append({
            "id": c["id"], "modalidade": c["modalidade"], "instituicao": c["instituicao"]["razao"], "emissao": c["emissao"],
            "valor_liberado": c["valores"]["valor_liberado"], "valor_total_financiado": c["valores"]["valor_total_financiado"],
            "n_parcelas": c["condicoes"]["n_parcelas"], "valor_parcela": c["condicoes"]["valor_parcela"],
            "taxa_am_declarada": c["condicoes"]["taxa_am_declarada"], "taxa_efetiva_am": g["calculo_real"]["taxa_efetiva_am"],
            "media_bc_am": g["referencia_mercado"]["media_bc_am"], "multiplo_media": g["referencia_mercado"]["multiplo_da_media"],
            "cet_declarado_aa": c["condicoes"]["cet_aa_declarado"], "cet_real_aa": g["calculo_real"]["cet_real_aa"],
            "pago_acima_media_ate_ref": g["referencia_mercado"]["pago_acima_da_media_ate_ref"],
            "pago_acima_media_total": g["referencia_mercado"]["pago_acima_da_media_total_previsto"],
            "limpo": g["limpo"], "sinais": ";".join(s["codigo"] for s in g["sinais_esperados"]),
        })

    (SAIDA / "gabarito_completo.json").write_text(json.dumps(todos, ensure_ascii=False, indent=2), encoding="utf-8")
    with open(SAIDA / "gabarito.csv", "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=list(linhas_csv[0].keys()))
        w.writeheader(); w.writerows(linhas_csv)
    (SAIDA / "referencias_mercado.json").write_text(json.dumps({
        "medias_por_modalidade_e_mes": MEDIAS, "dispersao_entre_instituicoes": DISPERSAO, "tetos": TETOS,
        "iof_pessoa_fisica": IOF_PF, "tarifas": TARIFAS_REFERENCIA, "salario_minimo_2026": SALARIO_MINIMO_2026,
        "data_referencia_dataset": DATA_REFERENCIA.isoformat(),
    }, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"{len(todos)} contratos gerados")


if __name__ == "__main__":
    main()
