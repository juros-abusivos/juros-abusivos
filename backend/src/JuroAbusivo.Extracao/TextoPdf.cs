namespace JuroAbusivo.Extracao;

public interface IExtratorTextoPdf
{
    /// <summary>Texto pronto para o LLM. Vazio (ou quase) = PDF escaneado, sem camada de texto: precisa de OCR.</summary>
    string Extrair(Stream pdf);

    /// <summary>Palavras com posição, página a página (para depuração e para a ferramenta de lote).</summary>
    IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf);
}

/// <summary>
/// Adaptador fino: o PdfPig só entrega as palavras com a caixa de cada uma.
/// Toda a montagem do texto (linhas, colunas, cabeçalho, planilhas) está em <see cref="MontadorTexto"/>,
/// que não depende do PdfPig e tem testes próprios.
/// </summary>
public sealed class ExtratorTextoPdfPig(OpcoesTexto? opcoes = null) : IExtratorTextoPdf
{
    public string Extrair(Stream pdf) => MontadorTexto.Montar(LerPaginas(pdf), opcoes);

#if !SEM_PDFPIG
    // Leituras simultâneas com o PdfPig falharam nos primeiros PDFs de um lote paralelo
    // ("No XObject with name /X4 found on page 1"), e os mesmos arquivos leram bem sozinhos:
    // corrida na inicialização da biblioteca. Ler um PDF leva menos de 1 s, então serializar não pesa.
    static readonly object Trava = new();

    public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf)
    {
        using var ms = new MemoryStream();
        pdf.CopyTo(ms);
        var bytes = ms.ToArray();
        lock (Trava) return Ler(bytes);
    }

    static IReadOnlyList<PaginaPdf> Ler(byte[] bytes)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(bytes);
        return doc.GetPages()
            .Select(p => new PaginaPdf(
                p.Number,
                p.Width,
                p.Height,
                p.GetWords()
                    .Select(w => new PalavraPdf(w.Text, w.BoundingBox.Left, w.BoundingBox.Right, w.BoundingBox.Bottom, w.BoundingBox.Top))
                    .ToList()))
            .ToList();
    }
#else
    public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf) =>
        throw new NotSupportedException("Compilado com SemPdfPig=true: leitura de PDF desativada.");
#endif
}
