using System.Text;

namespace JuroAbusivo.Extracao;

public interface IExtratorTextoPdf
{
    /// <summary>Texto da camada de texto do PDF, página a página. Vazio = PDF escaneado (precisa de OCR).</summary>
    string Extrair(Stream pdf);
}

#if !SEM_PDFPIG
public sealed class ExtratorTextoPdfPig : IExtratorTextoPdf
{
    public string Extrair(Stream pdf)
    {
        using var ms = new MemoryStream();
        pdf.CopyTo(ms);
        using var doc = UglyToad.PdfPig.PdfDocument.Open(ms.ToArray());
        var sb = new StringBuilder();
        foreach (var pagina in doc.GetPages())
        {
            sb.AppendLine($"--- página {pagina.Number} ---");
            // Remonta linhas a partir das palavras (pagina.Text cola tudo sem espaços nas tabelas da CCB).
            var palavras = pagina.GetWords().OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left).ToList();
            double? yAtual = null;
            var linha = new List<string>();
            foreach (var w in palavras)
            {
                if (yAtual is { } y && Math.Abs(y - w.BoundingBox.Bottom) > 3)
                {
                    sb.AppendLine(string.Join(' ', linha));
                    linha.Clear();
                }
                yAtual = w.BoundingBox.Bottom;
                linha.Add(w.Text);
            }
            if (linha.Count > 0) sb.AppendLine(string.Join(' ', linha));
        }
        return sb.ToString();
    }
}
#else
public sealed class ExtratorTextoPdfPig : IExtratorTextoPdf
{
    public string Extrair(Stream pdf) => throw new NotSupportedException("Compilado com SemPdfPig=true: leitura de PDF desativada.");
}
#endif
