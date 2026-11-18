"""Cria as 5 versões 'escaneadas' (foto/scanner) para testar a leitura por imagem (BACKLOG 1-4).

Páginas incluídas: 1 e 2 (quadro-resumo e cláusulas) e, se houver, a página do laudo de vistoria
(Anexo III). Sem o laudo, a versão escaneada perderia um dado que o contrato tem, e o motor acusaria
"avaliação sem laudo" por falha do conjunto de teste, não da leitura.
Cada página recebe leve rotação, desfoque e ruído, com semente fixa por contrato (saída reprodutível).

Uso: python escanear.py [pasta_dos_pdfs] [pasta_de_saida]
     padrão: ../pdf → ../pdf_escaneado (os PDFs já publicados em dados/sinteticos)
"""
import random
import sys
from pathlib import Path

import pypdfium2 as pdfium
from PIL import ImageFilter, ImageOps

CONTRATOS = ["CTR-001", "CTR-002", "CTR-003", "CTR-017", "CTR-024"]
AQUI = Path(__file__).parent


def paginas(doc) -> list[int]:
    idx = list(range(min(2, len(doc))))
    for i in range(2, len(doc)):
        texto = doc[i].get_textpage().get_text_range()
        if "LAUDO DE VISTORIA" in texto.upper():
            idx.append(i)
    return idx


def escanear(origem: Path, destino: Path) -> None:
    destino.mkdir(parents=True, exist_ok=True)
    for cid in CONTRATOS:
        rng = random.Random(cid)
        doc = pdfium.PdfDocument(str(origem / f"{cid}.pdf"))
        imgs = []
        for i in paginas(doc):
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
        imgs[0].save(destino / f"{cid}_escaneado.pdf", save_all=True, append_images=imgs[1:], resolution=150)
        print(f"{cid}: páginas {[i + 1 for i in paginas(doc)]}")


if __name__ == "__main__":
    origem = Path(sys.argv[1]) if len(sys.argv) > 1 else AQUI.parent / "pdf"
    destino = Path(sys.argv[2]) if len(sys.argv) > 2 else AQUI.parent / "pdf_escaneado"
    escanear(origem, destino)
