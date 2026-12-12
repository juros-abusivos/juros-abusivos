namespace JuroAbusivo.Extracao;

/// <summary>Resultado da leitura com limite: o total de páginas e o texto, ou texto nulo se passou do limite (não foi lido).</summary>
public sealed record LeituraPdf(int Paginas, string? Texto);

public interface IExtratorTextoPdf
{
    /// <summary>Texto pronto para o LLM. Vazio (ou quase) = PDF escaneado, sem camada de texto: precisa de OCR.</summary>
    string Extrair(Stream pdf);

    /// <summary>Palavras com posição, página a página (para depuração e para a ferramenta de lote).</summary>
    IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf);

    /// <summary>
    /// Leitura para a API: conta as páginas e só monta o texto se couberem em <paramref name="maxPaginas"/>.
    /// Espera no máximo <paramref name="espera"/> na fila de leitura; depois lança <see cref="FilaLeituraPdfCheiaException"/>.
    /// O padrão serve para os dublês dos testes, que não têm fila.
    /// </summary>
    Task<LeituraPdf> LerComLimiteAsync(byte[] pdf, int maxPaginas, TimeSpan espera, CancellationToken ct = default)
    {
        var paginas = LerPaginas(new MemoryStream(pdf)).Count;
        return Task.FromResult(paginas > maxPaginas ? new LeituraPdf(paginas, null) : new LeituraPdf(paginas, Extrair(new MemoryStream(pdf))));
    }
}

/// <summary>A fila de leitura de PDF ficou ocupada por mais tempo que o permitido. A API responde 503.</summary>
public sealed class FilaLeituraPdfCheiaException() : Exception("Fila de leitura de PDF ocupada além do tempo máximo.");

/// <summary>
/// Uma leitura de PDF por vez. Leituras simultâneas com o PdfPig falharam nos primeiros PDFs de um lote paralelo
/// ("No XObject with name /X4 found on page 1"), e os mesmos arquivos leram bem sozinhos: corrida na inicialização da
/// biblioteca. Um semáforo no lugar do lock permite esperar com tempo máximo: um PDF pesado não deixa os outros
/// pendurados para sempre. O PdfPig não aceita cancelamento: uma leitura que começou vai até o fim; a proteção
/// principal é o limite de páginas.
/// </summary>
public sealed class FilaLeituraPdf
{
    public static readonly FilaLeituraPdf Global = new();

    private readonly SemaphoreSlim _vaga = new(1, 1);

    public void Esperar() => _vaga.Wait();

    public async Task EsperarAsync(TimeSpan espera, CancellationToken ct)
    {
        if (!await _vaga.WaitAsync(espera, ct)) throw new FilaLeituraPdfCheiaException();
    }

    public void Liberar() => _vaga.Release();
}

/// <summary>
/// Adaptador fino: o PdfPig só entrega as palavras com a caixa de cada uma.
/// Toda a montagem do texto (linhas, colunas, cabeçalho, planilhas) está em <see cref="MontadorTexto"/>,
/// que não depende do PdfPig e tem testes próprios.
/// </summary>
public sealed class ExtratorTextoPdfPig(OpcoesTexto? opcoes = null, FilaLeituraPdf? fila = null) : IExtratorTextoPdf
{
    private readonly FilaLeituraPdf _fila = fila ?? FilaLeituraPdf.Global;

    public string Extrair(Stream pdf) => MontadorTexto.Montar(LerPaginas(pdf), opcoes);

#if !SEM_PDFPIG
    public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf)
    {
        using var ms = new MemoryStream();
        pdf.CopyTo(ms);
        var bytes = ms.ToArray();
        _fila.Esperar();
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(bytes);
            return doc.GetPages().Select(Converter).ToList();
        }
        finally { _fila.Liberar(); }
    }

    public async Task<LeituraPdf> LerComLimiteAsync(byte[] pdf, int maxPaginas, TimeSpan espera, CancellationToken ct = default)
    {
        await _fila.EsperarAsync(espera, ct);
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
            var total = doc.NumberOfPages;
            if (total > maxPaginas) return new LeituraPdf(total, null);
            var paginas = Enumerable.Range(1, total).Select(i => Converter(doc.GetPage(i))).ToList();
            return new LeituraPdf(total, MontadorTexto.Montar(paginas, opcoes));
        }
        finally { _fila.Liberar(); }
    }

    static PaginaPdf Converter(UglyToad.PdfPig.Content.Page p) => new(
        p.Number,
        p.Width,
        p.Height,
        p.GetWords()
            .Select(w => new PalavraPdf(w.Text, w.BoundingBox.Left, w.BoundingBox.Right, w.BoundingBox.Bottom, w.BoundingBox.Top))
            .ToList());
#else
    public IReadOnlyList<PaginaPdf> LerPaginas(Stream pdf) =>
        throw new NotSupportedException("Compilado com SemPdfPig=true: leitura de PDF desativada.");

    public Task<LeituraPdf> LerComLimiteAsync(byte[] pdf, int maxPaginas, TimeSpan espera, CancellationToken ct = default) =>
        throw new NotSupportedException("Compilado com SemPdfPig=true: leitura de PDF desativada.");
#endif
}
