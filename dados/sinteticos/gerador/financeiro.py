"""Motor financeiro determinístico: Price com dias corridos, IOF financiado e CET (Res. CMN 3.517/2007)."""
from datetime import date
from dateutil.relativedelta import relativedelta

from mercado import IOF_PF


def r2(x):
    return float(f"{x + 1e-12:.2f}") if x >= 0 else -float(f"{-x + 1e-12:.2f}")


def datas_vencimento(emissao: date, primeiro: date, n: int):
    return [primeiro + relativedelta(months=k) for k in range(n)]


def dias(emissao, vencs):
    return [(v - emissao).days for v in vencs]


def pmt_dias(pv, i_am, ds):
    """Parcela fixa com desconto por dias corridos (base 30): PV = sum PMT*(1+i)^(-d/30)."""
    i = i_am / 100
    fator = sum((1 + i) ** (-d / 30) for d in ds)
    return pv / fator


def tabela_price(pv, i_am, emissao, vencs, pmt):
    i = i_am / 100
    saldo = pv
    linhas = []
    anterior = emissao
    for k, v in enumerate(vencs, 1):
        d = (v - anterior).days
        juros = saldo * ((1 + i) ** (d / 30) - 1)
        amort = pmt - juros
        if k == len(vencs):
            amort = saldo
            parcela = amort + juros
        else:
            parcela = pmt
        saldo = saldo - amort
        linhas.append({"n": k, "vencimento": v.isoformat(), "dias_periodo": d, "parcela": r2(parcela),
                       "juros": r2(juros), "amortizacao": r2(amort), "saldo": r2(max(saldo, 0))})
        anterior = v
    return linhas


def iof_correto(principal, i_am, emissao, vencs, pmt):
    """IOF PF: 0,38% sobre o principal + 0,0082% ao dia sobre cada amortização, limitado a 365 dias."""
    linhas = tabela_price(principal, i_am, emissao, vencs, pmt)
    diario = sum(l["amortizacao"] * IOF_PF["diario"] * min((date.fromisoformat(l["vencimento"]) - emissao).days, IOF_PF["dias_max"])
                 for l in linhas)
    return principal * IOF_PF["adicional_fixo"] + diario


def iof_errado_sem_teto(principal, i_am, emissao, vencs, pmt):
    """Erro plantado: alíquota diária aplicada sobre o principal inteiro até o último vencimento
    (em vez de sobre cada amortização até o seu vencimento), respeitando o teto de 365 dias."""
    total_dias = min((vencs[-1] - emissao).days, IOF_PF["dias_max"])
    return principal * IOF_PF["adicional_fixo"] + principal * IOF_PF["diario"] * total_dias


def montar_operacao(liquido, encargos_financiados, i_am, emissao, vencs, modo_iof="correto", i_parcela=None):
    """Resolve o principal com IOF financiado. Retorna principal, iof, pmt.

    i_parcela: taxa usada de fato para calcular a parcela (para plantar divergência entre taxa declarada e efetiva).
    """
    ds = dias(emissao, vencs)
    taxa_calc = i_parcela if i_parcela is not None else i_am
    principal = liquido + encargos_financiados
    iof = 0.0
    for _ in range(200):
        pmt = pmt_dias(principal, taxa_calc, ds)
        if modo_iof == "correto":
            novo_iof = iof_correto(principal, taxa_calc, emissao, vencs, pmt)
        else:
            novo_iof = iof_errado_sem_teto(principal, taxa_calc, emissao, vencs, pmt)
        novo_principal = liquido + encargos_financiados + novo_iof
        if abs(novo_principal - principal) < 1e-6:
            break
        principal, iof = novo_principal, novo_iof
    principal = r2(liquido + encargos_financiados + novo_iof)
    iof = r2(novo_iof)
    pmt = r2(pmt_dias(principal, taxa_calc, ds))
    return principal, iof, pmt


def _bissecao(f, lo, hi, it=300):
    flo = f(lo)
    for _ in range(it):
        mid = (lo + hi) / 2
        fm = f(mid)
        if (fm > 0) == (flo > 0):
            lo, flo = mid, fm
        else:
            hi = mid
    return (lo + hi) / 2


def cet(liquido_recebido, parcelas, emissao, vencs):
    """CET anual conforme Res. CMN 3.517: FC0 = sum FCj / (1+CET)^((dj-d0)/365). Retorna (% a.m., % a.a.)."""
    ds = dias(emissao, vencs)

    def f(c):
        return sum(p / (1 + c) ** (d / 365) for p, d in zip(parcelas, ds)) - liquido_recebido

    c = _bissecao(f, 0.0, 1000.0)
    aa = c * 100
    am = ((1 + c) ** (1 / 12) - 1) * 100
    return am, aa


def taxa_implicita(principal, pmt, emissao, vencs):
    ds = dias(emissao, vencs)

    def f(i):
        return sum(pmt * (1 + i) ** (-d / 30) for d in ds) - principal

    return _bissecao(f, 1e-9, 2.0) * 100


def aa(i_am):
    return ((1 + i_am / 100) ** 12 - 1) * 100
