namespace JuroAbusivo.Extracao;

/// <summary>Limites de um tipo de documento (contrato ou fatura).</summary>
public sealed record LimitesPdf(int MaxPaginas, int MaxPaginasEscaneado, int PaginasPorLeituraEscaneada);

/// <summary>
/// Resultado da validação. Com <see cref="Erro"/>, a API responde 400 sem gastar cota.
/// <see cref="Texto"/> é o texto já montado, para a extração não ler o PDF de novo.
/// <see cref="Peso"/> é quanto o PDF gasta da cota do dia: 1, ou uma leitura a cada N páginas se for escaneado.
/// </summary>
public sealed record PdfValidado(string? Erro, int Paginas, string Texto, bool Escaneado, int Peso)
{
    public bool Valido => Erro is null;
}

/// <summary>
/// Antes de gastar cota e de chamar a IA: o arquivo é um PDF que abre, e o número de páginas cabe no limite.
/// O PDF escaneado tem limite próprio, porque vai inteiro como imagem para a IA e custa por página.
/// </summary>
public static class ValidadorPdf
{
    /// <summary>A especificação do PDF tolera bytes antes do cabeçalho; os leitores procuram %PDF- no primeiro 1 KB.</summary>
    private const int JanelaCabecalho = 1024;

    public static bool PareceePdf(ReadOnlySpan<byte> bytes) =>
        bytes[..Math.Min(bytes.Length, JanelaCabecalho)].IndexOf("%PDF-"u8) >= 0;

    /// <param name="doDocumento">"do contrato" ou "da fatura", para as mensagens.</param>
    public static string MensagemInvalido(string doDocumento) =>
        $"O arquivo não parece um PDF válido. Envie o PDF original {doDocumento}.";

    public static string MensagemPaginasDemais(int paginas, int limite, string doDocumento) =>
        $"Este PDF tem {paginas} páginas; o limite é {limite}. Envie só as páginas {doDocumento}.";

    public static string MensagemEscaneadoPaginasDemais(int paginas, int limite, string doDocumento) =>
        $"Este PDF escaneado tem {paginas} páginas; o limite para PDF escaneado é {limite}. Envie só as páginas {doDocumento}.";

    public static async Task<PdfValidado> ValidarAsync(IExtratorTextoPdf leitor, byte[] bytes, LimitesPdf limites,
        string doDocumento, TimeSpan espera, CancellationToken ct = default)
    {
        PdfValidado Erro(string msg, int paginas = 0) => new(msg, paginas, "", false, 0);

        if (!PareceePdf(bytes)) return Erro(MensagemInvalido(doDocumento));

        LeituraPdf leitura;
        try { leitura = await leitor.LerComLimiteAsync(bytes, limites.MaxPaginas, espera, ct); }
        catch (Exception e) when (e is not (OperationCanceledException or FilaLeituraPdfCheiaException))
        {
            // PDF corrompido, protegido por senha ou malformado: o PdfPig lança exceções variadas.
            return Erro(MensagemInvalido(doDocumento));
        }

        if (leitura.Texto is null) return Erro(MensagemPaginasDemais(leitura.Paginas, limites.MaxPaginas, doDocumento), leitura.Paginas);

        var escaneado = ExtratorContratoLlm.SemTexto(leitura.Texto);
        if (escaneado && leitura.Paginas > limites.MaxPaginasEscaneado)
            return Erro(MensagemEscaneadoPaginasDemais(leitura.Paginas, limites.MaxPaginasEscaneado, doDocumento), leitura.Paginas);

        var peso = escaneado
            ? Math.Max(1, (int)Math.Ceiling(leitura.Paginas / (double)Math.Max(1, limites.PaginasPorLeituraEscaneada)))
            : 1;
        return new PdfValidado(null, leitura.Paginas, leitura.Texto, escaneado, peso);
    }
}
