"""Renderiza os HTML em PDF (Chrome headless) e cria 5 versões 'escaneadas' para testar OCR."""
from pathlib import Path
from playwright.sync_api import sync_playwright

S = Path(__file__).parent / "saida"
AVISO = "DOCUMENTO SINTÉTICO PARA TESTES – SEM VALOR LEGAL – DADOS FICTÍCIOS"
HDR = f"<div style='font-size:7px;width:100%;text-align:center;color:#b00;font-family:Arial'>{AVISO}</div>"
FTR = ("<div style='font-size:7px;width:100%;padding:0 14mm;display:flex;justify-content:space-between;font-family:Arial;color:#444'>"
       f"<span>{AVISO}</span><span>Página <span class='pageNumber'></span> de <span class='totalPages'></span></span></div>")

with sync_playwright() as p:
    b = p.chromium.launch(executable_path="/usr/bin/google-chrome")
    pg = b.new_page()
    for h in sorted((S / "html").glob("*.html")):
        pg.goto(h.resolve().as_uri())
        pg.pdf(path=str(S / "pdf" / f"{h.stem}.pdf"), format="A4", print_background=True, display_header_footer=True,
               header_template=HDR, footer_template=FTR, margin={"top": "16mm", "bottom": "16mm", "left": "13mm", "right": "13mm"})
    b.close()

# versões escaneadas (foto/scanner): ver escanear.py
from escanear import escanear
escanear(S / "pdf", S / "pdf_escaneado")
print("ok")
