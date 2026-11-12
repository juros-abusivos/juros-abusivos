"""Renderiza os HTML em PDF (Chrome headless) e cria 5 versões 'escaneadas' para testar OCR."""
import random
from pathlib import Path
from playwright.sync_api import sync_playwright
import pypdfium2 as pdfium
from PIL import Image, ImageFilter, ImageOps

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

# versões escaneadas (foto/scanner): páginas 1-2, leve rotação, ruído e blur
(S / "pdf_escaneado").mkdir(exist_ok=True)
for cid in ["CTR-001", "CTR-002", "CTR-003", "CTR-017", "CTR-024"]:
    rng = random.Random(cid)
    doc = pdfium.PdfDocument(str(S / "pdf" / f"{cid}.pdf"))
    imgs = []
    for i in range(min(2, len(doc))):
        im = doc[i].render(scale=1.6).to_pil().convert("L")
        im = im.rotate(rng.uniform(-1.4, 1.4), expand=True, fillcolor=245)
        im = im.filter(ImageFilter.GaussianBlur(0.6))
        px = im.load()
        w, h = im.size
        for _ in range(w * h // 60):
            x, y = rng.randrange(w), rng.randrange(h)
            px[x, y] = max(0, min(255, px[x, y] + rng.randint(-60, 60)))
        im = ImageOps.autocontrast(im, cutoff=1)
        imgs.append(im.convert("RGB"))
    imgs[0].save(S / "pdf_escaneado" / f"{cid}_escaneado.pdf", save_all=True, append_images=imgs[1:], resolution=150)
print("ok")