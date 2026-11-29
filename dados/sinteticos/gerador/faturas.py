"""Gera faturas de cartão de crédito sintéticas (espaço E3) + gabarito.

São os 3 conjuntos do mock do front (frontend/src/api/mocks/cartao.ts), com a mesma regra mês a mês:
  FAT-001 rotativo-longo  pagando o mínimo há 8 meses (passa do teto de 100%)
  FAT-002 tres-em-seis    rotativo em 4 de 6 faturas (padrão da Res. BCB 602, longe do teto)
  FAT-003 parcelou        parcelou uma fatura em 10x e paga o resto em dia (nenhum sinal grave)

Cada fatura mensal vira um PDF (o /api/cartao/extrair recebe vários PDFs). O PDF é a fatura fechada
como o app do emissor a exporta depois do vencimento: traz o quadro "Situação do pagamento" com o valor
pago, multa e juros de mora (quando pagou menos que o mínimo) e o que foi para o rotativo ou parcelado.
Assim cada PDF tem todos os campos da sua FaturaExtraida.

Convenções herdadas do mock (o backend deve seguir as mesmas):
  - mês de referência = mês do vencimento; vencimento no dia 10;
  - multa (2%) e juros de mora (1%) incidem sobre a diferença entre o mínimo e o pago, e entram no rotativo;
  - no mês em que a fatura é parcelada: valor_pago = total e saldo_rotativo = 0;
  - parcelamento_fatura da fatura M é o parcelamento que cobra parcela em M (numero = qual parcela).

Uso: python faturas.py          ->  saida/faturas/{html,gabarito,gabarito.csv}
     python faturas.py --pdf    ->  também saida/faturas/pdf (Chromium do Playwright; CHROME=<caminho> para outro)
"""
import csv
import json
import os
import random
import shutil
import sys
from datetime import date, timedelta
from pathlib import Path

from dateutil.relativedelta import relativedelta

from financeiro import r2
from gerar import CSS, MARCA_SVG, NOMES_F, NOMES_M, SOBRENOMES, brl, cnpj_ficticio, cpf_ficticio, dbr, linha, pct

SAIDA = Path(__file__).parent / "saida" / "faturas"
AVISO = "DOCUMENTO SINTÉTICO PARA TESTES – SEM VALOR LEGAL – DADOS FICTÍCIOS"
DATA_REFERENCIA = date(2026, 11, 10)

# Taxas (% a.m.) — as mesmas do mock do front. Rotativo e parcelamento ainda não estão em mercado.py:
# confirmar no SGS junto com a tarefa 3-2 e, se mudarem, regerar este gabarito.
TAXAS = {
    "rotativo": 15.29,        # média BC set/2026 do rotativo (~451% a.a.), ver fonte abaixo
    "parcelamento": 9.37,     # parcelamento da fatura; valor do mock, sem fonte oficial conferida
    "pessoal": 6.42,          # crédito pessoal não consignado, média BC set/2026 (mercado.py)
    "pessoal_barato": 4.2,    # aproximação: banco entre os 25% mais baratos (mock)
    "consignado_clt": 3.75,   # consignado do trabalhador, média BC set/2026 (mercado.py)
}
FONTE_TAXAS = "https://rankia.com.br/rotativo-cartao-451-ao-ano-divida-recorde-97-bilhoes-novas-regras-bc/"
IOF_MES = 0.0038 + 0.000082 * 30
MULTA, MORA = 0.02, 0.01

EMISSORES = {
    "Banco Fictício Alfa": {"cartao": "Alfa Mastercard Gold", "sac": "0800 000 2020", "ouvidoria": "0800 000 2021"},
    "Banco Digital Fictício Zeta": {"cartao": "Zeta Visa Platinum", "sac": "0800 000 3030", "ouvidoria": "0800 000 3031"},
    "Cooperativa Fictícia Gama": {"cartao": "Gama Elo Mais", "sac": "0800 000 4040", "ouvidoria": "0800 000 4041"},
}

# Cada mês: compras do mês; paga = 'total' | 'minimo' | valor; parcelar = nº de parcelas (opcional).
CONJUNTOS = [
    {
        "codigo": "FAT-001", "id": "rotativo-longo",
        "titulo": "Pagando o mínimo há 8 meses",
        "descricao": "Uma compra grande em março; desde então, só o pagamento mínimo. Os encargos já passaram do valor original.",
        "emissor": "Banco Fictício Alfa", "renda_mensal": 3200, "limite": 5000, "inicio": "2026-03",
        "meses": [
            {"compras": 3400, "paga": 600}, {"compras": 180, "paga": "minimo"}, {"compras": 220, "paga": "minimo"},
            {"compras": 150, "paga": 300}, {"compras": 260, "paga": "minimo"}, {"compras": 140, "paga": "minimo"},
            {"compras": 190, "paga": "minimo"}, {"compras": 210, "paga": "minimo"},
        ],
    },
    {
        "codigo": "FAT-002", "id": "tres-em-seis",
        "titulo": "Rotativo em 4 de 6 faturas",
        "descricao": "Entra e sai do rotativo. Ainda longe do teto, mas já no padrão de risco da Res. BCB 602.",
        "emissor": "Banco Digital Fictício Zeta", "renda_mensal": 4500, "limite": 6000, "inicio": "2026-05",
        "meses": [
            {"compras": 2100, "paga": 1500}, {"compras": 1800, "paga": "total"}, {"compras": 2300, "paga": 1700},
            {"compras": 1900, "paga": "total"}, {"compras": 2600, "paga": 1900}, {"compras": 2000, "paga": 2200},
        ],
    },
    {
        "codigo": "FAT-003", "id": "parcelou",
        "titulo": "Parcelou a fatura uma vez",
        "descricao": "Parcelou uma fatura em 10 vezes e paga o resto em dia. Nenhum sinal grave.",
        "emissor": "Cooperativa Fictícia Gama", "renda_mensal": 5200, "limite": 8000, "inicio": "2026-05",
        "meses": [
            {"compras": 1600, "paga": "total"}, {"compras": 3900, "paga": 900, "parcelar": 10},
            {"compras": 1400, "paga": "total"}, {"compras": 1700, "paga": "total"}, {"compras": 1500, "paga": "total"},
            {"compras": 1650, "paga": "total"},
        ],
    },
]

ESTABELECIMENTOS = [
    "SUPERMERCADO BOM PRECO", "POSTO CENTRAL", "FARMACIA SAUDE", "PADARIA PAO QUENTE", "LOJA MAGAZINE FICTICIA",
    "RESTAURANTE SABOR", "APP TRANSPORTE", "STREAMING VIDEO", "ATACADAO FICTICIO", "LOJA DE ROUPAS MODA",
    "PET SHOP AMIGO", "ACOUGUE BOI BOM", "MATERIAL CONSTRUCAO", "LIVRARIA LETRAS", "OTICA VISAO",
]


def preco(pv, taxa_am_pct, n):
    i = taxa_am_pct / 100
    return pv / n if i == 0 else pv * i / (1 - (1 + i) ** -n)


# ---------------------------------------------------------------- faturas (mesma regra do mock)

def gerar_faturas(inicio, meses):
    """Devolve (faturas no formato FaturaExtraida, detalhes para o PDF)."""
    a0, m0 = map(int, inicio.split("-"))
    rotativo = 0.0
    parc = None
    faturas, detalhes = [], []
    for k, m in enumerate(meses):
        d = date(a0, m0, 10) + relativedelta(months=k)
        mes = f"{d.year}-{d.month:02d}"
        juros = r2(rotativo * TAXAS["rotativo"] / 100)
        iof = r2(rotativo * IOF_MES)
        parcela_mes = parc["parcela"] if parc else 0.0
        total = r2(m["compras"] + rotativo + juros + iof + parcela_mes)
        minimo = r2(max(total * 0.15, min(total, 50)))
        pago = total if m["paga"] == "total" else minimo if m["paga"] == "minimo" else float(m["paga"])
        pago_real = pago
        multa = mora = 0.0
        if pago < minimo:
            multa = r2((minimo - pago) * MULTA)
            mora = r2((minimo - pago) * MORA)
        restante = r2(total - pago + multa + mora)
        novo = dict(parc, numero=parc["numero"] + 1) if parc else None
        if novo and novo["numero"] > novo["de"]:
            novo = None
        parcelado = None
        if m.get("parcelar") and restante > 0:
            parcelado = {"valor": restante, "de": m["parcelar"],
                         "parcela": r2(preco(restante, TAXAS["parcelamento"], m["parcelar"]))}
            novo = {"parcela": parcelado["parcela"], "numero": 1, "de": m["parcelar"]}
            restante = 0.0
            pago = r2(total)
        faturas.append({
            "mes": mes, "vencimento": f"{mes}-10", "total": total, "pagamento_minimo": minimo,
            "valor_pago": r2(pago), "saldo_rotativo": restante, "juros_rotativo": juros, "iof": iof,
            "multa_mora": multa, "juros_mora": mora,
            "parcelamento_fatura": dict(parc) if parc else None,
            "taxa_rotativo_am": TAXAS["rotativo"],
            "taxa_parcelamento_am": TAXAS["parcelamento"] if parc else None,
        })
        detalhes.append({"compras": m["compras"], "rotativo_anterior": rotativo, "pago_real": r2(pago_real),
                         "parcelado": parcelado})
        rotativo = restante
        parc = novo
    return faturas, detalhes


# ---------------------------------------------------------------- análise esperada (mesma regra do mock)

def analisar(emissor, faturas):
    fs = sorted(faturas, key=lambda f: f["mes"])
    ultima = fs[-1]

    # Teto de 100%: encargos desde que a dívida entrou no rotativo, contra o valor que entrou.
    k = next((i for i, f in enumerate(fs) if f["saldo_rotativo"] > 0), -1)
    valor_original = fs[k]["saldo_rotativo"] if k >= 0 else 0.0
    encargos = r2(sum(f["juros_rotativo"] + f["iof"] + f["multa_mora"] + f["juros_mora"] for f in fs[k + 1:])) if k >= 0 else 0.0
    excedente = r2(max(0.0, encargos - valor_original))

    # Res. BCB 602: crédito caro em 3+ das últimas 6 faturas (rotativo, ou parcelamento contratado nela).
    janela = fs[-6:]
    caras = [f for f in janela if f["saldo_rotativo"] > 0 or (f["parcelamento_fatura"] or {}).get("numero") == 1]
    padrao = len(caras) >= 3

    # Saldo do parcelamento = valor presente das parcelas que faltam.
    pf = ultima["parcelamento_fatura"]
    faltam = pf["de"] - pf["numero"] if pf else 0
    ip = TAXAS["parcelamento"] / 100
    saldo_parcelado = r2(pf["parcela"] * (1 - (1 + ip) ** -faltam) / ip) if pf and faltam > 0 else 0.0
    saldo = r2(ultima["saldo_rotativo"] + saldo_parcelado)

    sinais = []
    if excedente > 0:
        sinais.append({"codigo": "teto_rotativo_ultrapassado", "gravidade": "alta",
                       "base": "Lei 14.690/2023 e Res. CMN 5.112/2023: juros e encargos do rotativo e do parcelamento limitados a 100% do valor original"})
    if padrao:
        sinais.append({"codigo": "padrao_vulnerabilidade", "gravidade": "media",
                       "base": "Res. BCB 602/2026 (cliente em situação de vulnerabilidade)"})

    saidas, referencia = [], None
    if saldo > 0:
        so_parc = ultima["saldo_rotativo"] == 0 and ultima["parcelamento_fatura"] is not None
        n = ultima["parcelamento_fatura"]["de"] - ultima["parcelamento_fatura"]["numero"] if so_parc else 12
        if so_parc:
            p = ultima["parcelamento_fatura"]
            referencia = {"codigo": "continuar_parcelamento", "taxa_am": TAXAS["parcelamento"], "prazo_meses": n,
                          "parcela": p["parcela"], "custo_total": r2(p["parcela"] * n), "economia": 0.0, "recomendada": False}
        else:
            folga = max(0.0, valor_original - encargos)
            juros = r2(min(saldo * ((1 + TAXAS["rotativo"] / 100) ** n - 1), folga))
            referencia = {"codigo": "ficar_no_rotativo", "taxa_am": TAXAS["rotativo"], "prazo_meses": n,
                          "parcela": r2((saldo + juros) / n), "custo_total": r2(saldo + juros), "economia": 0.0,
                          "recomendada": False}
        base = referencia["custo_total"]

        def opcao(codigo, taxa):
            parcela = r2(preco(saldo, taxa, n))
            custo = r2(parcela * n)
            return {"codigo": codigo, "taxa_am": taxa, "prazo_meses": n, "parcela": parcela, "custo_total": custo,
                    "economia": r2(base - custo), "recomendada": False}

        if not so_parc:
            saidas.append(opcao("parcelamento_fatura", TAXAS["parcelamento"]))
        saidas.append(opcao("credito_pessoal", TAXAS["pessoal"]))
        saidas.append(opcao("portabilidade", TAXAS["pessoal_barato"]))
        saidas.append(opcao("consignado_clt", TAXAS["consignado_clt"]))
        # Só recomenda saída que economiza; com o teto atingido, nenhuma economiza (DT-02).
        candidatas = [s for s in saidas if s["codigo"] != "consignado_clt" and s["economia"] > 0]
        if candidatas:
            min(candidatas, key=lambda s: s["custo_total"])["recomendada"] = True
        saidas.sort(key=lambda s: s["custo_total"])

    return {
        "emissor": emissor, "saldo_atual": saldo,
        "teto": {"valor_original": valor_original, "encargos_cobrados": encargos, "limite": valor_original,
                 "excedente": excedente, "ultrapassou": excedente > 0, "desde_mes": fs[k]["mes"] if k >= 0 else None},
        "vulnerabilidade": {"padrao": padrao, "faturas_com_credito_caro": len(caras), "janela": len(janela), "minimo": 3,
                            "meses_com_credito_caro": [f["mes"] for f in caras]},
        "referencia": referencia, "saidas": saidas, "sinais": sinais,
    }


# ---------------------------------------------------------------- HTML da fatura

CSS_FATURA = CSS + """
.topo { display: flex; justify-content: space-between; align-items: flex-end; border-bottom: 2px solid #333; padding-bottom: 4px; margin-bottom: 6px; }
.topo .emissor { font-size: 12pt; font-weight: bold; }
.destaque td { font-size: 10pt; }
.total { font-weight: bold; }
"""
MESES = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro",
         "novembro", "dezembro"]


def compras_do_mes(rng, valor, fechamento_ant, fechamento):
    """Quebra o valor do mês em 3 a 6 lançamentos com centavos, somando exatamente o valor."""
    n = rng.randint(3, 6) if valor >= 300 else rng.randint(1, 3)
    pesos = [rng.uniform(0.5, 2.0) for _ in range(n)]
    s = sum(pesos)
    vals = [r2(valor * p / s) for p in pesos[:-1]]
    vals.append(r2(valor - sum(vals)))
    dias = (fechamento - fechamento_ant).days
    datas = sorted(fechamento_ant + timedelta(days=rng.randint(1, dias)) for _ in range(n))
    lojas = rng.sample(ESTABELECIMENTOS, n)
    return list(zip(datas, lojas, vals))


def html_fatura(cj, titular, f, det, ant):
    emi = EMISSORES[cj["emissor"]]
    venc = date.fromisoformat(f["vencimento"])
    fech = venc - timedelta(days=7)
    fech_ant = (venc - relativedelta(months=1)) - timedelta(days=7)
    rng = random.Random(f"{cj['codigo']}-{f['mes']}")
    a, m = map(int, f["mes"].split("-"))

    out = [f"<!DOCTYPE html><html><head><meta charset='utf-8'><style>{CSS_FATURA}</style></head><body>",
           f"<img class='marca' src='{MARCA_SVG}'>",
           f"<div class='topo'><div><div class='emissor'>{cj['emissor']}</div>{emi['cartao']} · CNPJ {titular['cnpj_emissor']}</div>"
           f"<div style='text-align:right'><b>FATURA DO CARTÃO DE CRÉDITO</b><br>Referência: {MESES[m - 1]}/{a}</div></div>"]

    out.append("<h2>TITULAR</h2><table>" + linha("Nome", titular["nome"]) + linha("CPF", titular["cpf"]) +
               linha("Cartão", f"final {titular['final']}") + linha("Limite total", brl(cj["limite"])) + "</table>")

    out.append("<h2>RESUMO DA FATURA</h2><table class='destaque'>" +
               linha("Total desta fatura", f"<b>{brl(f['total'])}</b>") +
               linha("Pagamento mínimo", brl(f["pagamento_minimo"])) +
               linha("Vencimento", dbr(venc)) + linha("Data de fechamento", dbr(fech)) + "</table>")

    linhas = []
    if ant is not None:
        linhas.append(("Total da fatura anterior", ant["total"]))
        linhas.append(("(-) Pagamento recebido", -ant["valor_pago"] if not ant["parcelado"] else -ant["pago_real"]))
        if ant["parcelado"]:
            linhas.append(("(-) Saldo transferido para parcelamento da fatura", -ant["parcelado"]["valor"]))
        if ant["multa_mora"] or ant["juros_mora"]:
            linhas.append(("(+) Multa e juros de mora da fatura anterior", ant["multa_mora"] + ant["juros_mora"]))
    linhas.append((("(=) " if ant is not None else "") + "Saldo financiado no crédito rotativo", det["rotativo_anterior"]))
    linhas.append((f"Juros do rotativo ({pct(f['taxa_rotativo_am'])} a.m.)", f["juros_rotativo"]))
    linhas.append(("IOF sobre o financiamento", f["iof"]))
    pf = f["parcelamento_fatura"]
    if pf:
        linhas.append((f"Parcelamento da fatura – parcela {pf['numero']}/{pf['de']}", pf["parcela"]))
    linhas.append(("Compras e lançamentos do período", det["compras"]))
    out.append("<h2>DEMONSTRATIVO</h2><table><tr><th>Descrição</th><th class='num'>Valor</th></tr>")
    for desc, v in linhas:
        out.append(f"<tr><td>{desc}</td><td class='num'>{brl(v) if v >= 0 else '- ' + brl(-v)}</td></tr>")
    out.append(f"<tr class='total'><td>Total desta fatura</td><td class='num'>{brl(f['total'])}</td></tr></table>")

    out.append("<h2>LANÇAMENTOS DO PERÍODO</h2><table class='tab'><tr><th>Data</th><th>Estabelecimento</th><th class='num'>Valor</th></tr>")
    for d, loja, v in compras_do_mes(rng, det["compras"], fech_ant, fech):
        out.append(f"<tr><td>{d.strftime('%d/%m')}</td><td>{loja}</td><td class='num'>{brl(v)}</td></tr>")
    out.append("</table>")

    out.append("<h2>ENCARGOS E TAXAS</h2><table>" +
               linha("Juros do crédito rotativo", f"{pct(f['taxa_rotativo_am'])} a.m. · {pct(((1 + f['taxa_rotativo_am'] / 100) ** 12 - 1) * 100)} a.a.") +
               (linha("Juros do parcelamento da fatura em curso", f"{pct(f['taxa_parcelamento_am'])} a.m. · {pct(((1 + f['taxa_parcelamento_am'] / 100) ** 12 - 1) * 100)} a.a.")
                if f["taxa_parcelamento_am"] is not None else "") +
               linha("Atraso ou pagamento abaixo do mínimo", "multa de 2% e juros de mora de 1% a.m. sobre o valor não pago do mínimo") +
               linha("IOF", "0,38% + 0,0082% ao dia sobre o saldo financiado") + "</table>")

    # Situação depois do vencimento (fatura fechada exportada pelo app)
    sit = [linha("Pagamento registrado", f"{brl(det['pago_real'])} em {dbr(venc)}")]
    if f["multa_mora"] or f["juros_mora"]:
        sit.append(linha("Pago abaixo do mínimo: multa (2%)", brl(f["multa_mora"])))
        sit.append(linha("Pago abaixo do mínimo: juros de mora (1%)", brl(f["juros_mora"])))
    if det["parcelado"]:
        p = det["parcelado"]
        sit.append(linha("Parcelamento da fatura contratado",
                         f"saldo de {brl(p['valor'])} em {p['de']}x de {brl(p['parcela'])} · {pct(TAXAS['parcelamento'])} a.m."))
        sit.append(linha("Saldo enviado ao crédito rotativo", brl(0)))
    else:
        sit.append(linha("Saldo enviado ao crédito rotativo", brl(f["saldo_rotativo"])))
    out.append("<h2>SITUAÇÃO DO PAGAMENTO</h2><table>" + "".join(sit) + "</table>")

    out.append(f"<div class='box mini'>Pagando só o mínimo, o saldo restante é financiado no crédito rotativo. "
               f"Os juros e encargos do rotativo e do parcelamento da fatura não podem passar de 100% do valor original da dívida "
               f"(Lei 14.690/2023). SAC: {emi['sac']} · Ouvidoria: {emi['ouvidoria']} · Banco Central: 145. <i>(contatos fictícios)</i></div>")
    out.append("</body></html>")
    return "".join(out)


def titular_de(cj):
    rng = random.Random(cj["codigo"])
    nome = f"{rng.choice(NOMES_F + NOMES_M)} {' '.join(rng.sample(SOBRENOMES, 2))}"
    return {"nome": nome, "cpf": cpf_ficticio(rng), "final": f"{rng.randint(0, 9999):04d}",
            "cnpj_emissor": cnpj_ficticio(cj["emissor"])}


# ---------------------------------------------------------------- execução

def renderizar_pdf(pasta_html, pasta_pdf):
    from playwright.sync_api import sync_playwright
    hdr = f"<div style='font-size:7px;width:100%;text-align:center;color:#b00;font-family:Arial'>{AVISO}</div>"
    ftr = ("<div style='font-size:7px;width:100%;padding:0 14mm;display:flex;justify-content:space-between;font-family:Arial;color:#444'>"
           f"<span>{AVISO}</span><span>Página <span class='pageNumber'></span> de <span class='totalPages'></span></span></div>")
    with sync_playwright() as p:
        b = p.chromium.launch(executable_path=os.environ.get("CHROME") or None)
        pg = b.new_page()
        for h in sorted(pasta_html.rglob("*.html")):
            destino = pasta_pdf / h.relative_to(pasta_html).with_suffix(".pdf")
            destino.parent.mkdir(parents=True, exist_ok=True)
            pg.goto(h.resolve().as_uri())
            pg.pdf(path=str(destino), format="A4", print_background=True, display_header_footer=True,
                   header_template=hdr, footer_template=ftr,
                   margin={"top": "16mm", "bottom": "16mm", "left": "13mm", "right": "13mm"})
        b.close()


def main():
    if SAIDA.exists():
        shutil.rmtree(SAIDA)
    (SAIDA / "html").mkdir(parents=True)
    (SAIDA / "gabarito").mkdir()

    linhas_csv = []
    for cj in CONJUNTOS:
        faturas, detalhes = gerar_faturas(cj["inicio"], cj["meses"])
        titular = titular_de(cj)
        pdfs = []
        ant = None
        for f, det in zip(faturas, detalhes):
            nome = f"{cj['codigo']}-{f['mes']}"
            (SAIDA / "html" / cj["codigo"]).mkdir(exist_ok=True)
            (SAIDA / "html" / cj["codigo"] / f"{nome}.html").write_text(html_fatura(cj, titular, f, det, ant), encoding="utf-8")
            pdfs.append(f"{cj['codigo']}/{nome}.pdf")
            ant = dict(f, pago_real=det["pago_real"], parcelado=det["parcelado"])

        analise = analisar(cj["emissor"], faturas)
        conjunto = {"id": cj["id"], "titulo": cj["titulo"], "descricao": cj["descricao"], "emissor": cj["emissor"],
                    "renda_mensal": cj["renda_mensal"], "faturas": faturas}
        reg = {
            "codigo": cj["codigo"],
            "pdfs": pdfs,
            "titular": {"nome": titular["nome"], "cpf": titular["cpf"], "cartao_final": titular["final"], "limite": cj["limite"]},
            "conjunto": conjunto,
            "gabarito": {
                "analise": analise,
                "sinais_esperados": [{"codigo": s["codigo"], "gravidade": s["gravidade"]} for s in analise["sinais"]],
                "limpo": not analise["sinais"],
                "taxas_am": TAXAS, "fonte_taxas": FONTE_TAXAS,
                "data_referencia": DATA_REFERENCIA.isoformat(),
            },
        }
        (SAIDA / "gabarito" / f"{cj['codigo']}.json").write_text(json.dumps(reg, ensure_ascii=False, indent=2), encoding="utf-8")
        t, v = analise["teto"], analise["vulnerabilidade"]
        linhas_csv.append({
            "codigo": cj["codigo"], "id": cj["id"], "emissor": cj["emissor"], "n_faturas": len(faturas),
            "primeiro_mes": faturas[0]["mes"], "ultimo_mes": faturas[-1]["mes"], "saldo_atual": analise["saldo_atual"],
            "valor_original": t["valor_original"], "encargos_cobrados": t["encargos_cobrados"], "excedente": t["excedente"],
            "teto_ultrapassado": t["ultrapassou"], "padrao_vulnerabilidade": v["padrao"],
            "faturas_com_credito_caro": v["faturas_com_credito_caro"],
            "saida_recomendada": next((s["codigo"] for s in analise["saidas"] if s["recomendada"]), ""),
            "sinais": ";".join(s["codigo"] for s in analise["sinais"]),
        })

    with open(SAIDA / "gabarito.csv", "w", newline="", encoding="utf-8") as fcsv:
        w = csv.DictWriter(fcsv, fieldnames=list(linhas_csv[0].keys()))
        w.writeheader()
        w.writerows(linhas_csv)

    if "--pdf" in sys.argv:
        renderizar_pdf(SAIDA / "html", SAIDA / "pdf")
    print(f"{len(CONJUNTOS)} conjuntos, {sum(r['n_faturas'] for r in linhas_csv)} faturas geradas em {SAIDA}")


if __name__ == "__main__":
    main()
