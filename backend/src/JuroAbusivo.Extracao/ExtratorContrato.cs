using System.Diagnostics;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;

namespace JuroAbusivo.Extracao;

public sealed record ResultadoExtracao(
    ContratoExtraido? Contrato,
    IReadOnlyList<string> Avisos,
    string Metodo,
    int CaracteresLidos);

/// <summary>Resultado com o que é útil para depurar e medir: texto enviado, resposta crua, tentativas e tempo.</summary>
public sealed record ExtracaoDetalhada(
    ResultadoExtracao Resultado,
    string Texto,
    string? RespostaBruta,
    int Tentativas,
    TimeSpan Duracao);

public interface IExtratorContrato
{
    Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default);
}

/// <summary>
/// Caminho real: texto do PDF (montado por <see cref="MontadorTexto"/>) → LLM → <see cref="NormalizadorResposta"/> → conferências.
/// O resultado SEMPRE passa por confirmação do usuário na tela antes da análise.
/// </summary>
public sealed class ExtratorContratoLlm(IExtratorTextoPdf pdf, IClienteLlm llm) : IExtratorContrato
{
    private const int MaxCaracteres = 60_000;

    /// <summary>Uma nova tentativa quando a primeira resposta não vira contrato (modelos pequenos às vezes erram o formato).</summary>
    public int Tentativas { get; init; } = 2;

    /// <summary>
    /// Recebe a falha do provedor de IA com o detalhe (status e corpo da resposta), para o log do servidor.
    /// O usuário só vê <see cref="MensagemFalhaLeitura"/>: o detalhe interno do provedor não vai para a tela.
    /// </summary>
    public Action<Exception>? RegistrarFalha { get; init; }

    public const string MensagemFalhaLeitura =
        "Não foi possível ler o contrato agora. Tente de novo em instantes ou use um contrato de exemplo.";

    public async Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default) =>
        (await ExtrairDetalhadoAsync(arquivo, ct)).Resultado;

    public const string MetodoTexto = "llm";
    public const string MetodoImagem = "llm_imagem";

    /// <summary>Menos que isso de letras e dígitos = o PDF não tem camada de texto (escaneado).</summary>
    public const int MinimoCaracteresTexto = 200;

    public static bool SemTexto(string texto) => texto.Count(char.IsLetterOrDigit) < MinimoCaracteresTexto;

    public async Task<ExtracaoDetalhada> ExtrairDetalhadoAsync(Stream arquivo, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await arquivo.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        return await ExtrairDeBytesAsync(bytes, pdf.Extrair(new MemoryStream(bytes)), ct);
    }

    /// <summary>Com camada de texto: manda o texto montado. Escaneado: manda o PDF como imagem, se o cliente aceitar.</summary>
    public Task<ExtracaoDetalhada> ExtrairDeBytesAsync(byte[] bytesPdf, string texto, CancellationToken ct = default) =>
        SemTexto(texto) && llm is IClienteLlmDocumento
            ? ExtrairDoDocumentoAsync(bytesPdf, ct)
            : ExtrairDoTextoAsync(texto, ct);

    public async Task<ExtracaoDetalhada> ExtrairDoTextoAsync(string texto, CancellationToken ct = default)
    {
        var relogio = Stopwatch.StartNew();
        var avisos = new List<string>();

        if (SemTexto(texto))
            return new(new(null, ["O PDF não tem camada de texto (parece escaneado). Para ler PDFs escaneados, use o provedor Anthropic (Llm:Provedor = anthropic), que lê as páginas como imagem."], MetodoTexto, texto.Length),
                texto, null, 0, relogio.Elapsed);

        var h = Seguranca.Higienizar(texto);
        texto = Anonimizador.Anonimizar(h.Texto).Texto;
        if (h.Suspeito) avisos.Add(Seguranca.AvisoInstrucoes);
        if (texto.Length > MaxCaracteres)
        {
            avisos.Add($"Texto truncado em {MaxCaracteres} caracteres.");
            texto = texto[..MaxCaracteres];
        }

        return await Perguntar(erro => llm.CompletarAsync(Prompt.Sistema, erro is null ? Prompt.Usuario(texto) : Prompt.Corrigir(texto, erro), ct),
            avisos, MetodoTexto, texto, relogio);
    }

    /// <summary>PDF escaneado: o modelo lê as páginas como imagem. Mesma normalização, re-tentativa e conferências.</summary>
    public async Task<ExtracaoDetalhada> ExtrairDoDocumentoAsync(byte[] bytesPdf, CancellationToken ct = default)
    {
        var relogio = Stopwatch.StartNew();
        if (llm is not IClienteLlmDocumento doc)
            return new(new(null, ["O provedor de LLM configurado não lê PDF como imagem. Use Llm:Provedor = anthropic."], MetodoImagem, 0), "", null, 0, relogio.Elapsed);

        var avisos = new List<string> { "PDF sem camada de texto: lido como imagem. Confira os valores com atenção redobrada." };
        return await Perguntar(erro => doc.CompletarComPdfAsync(Prompt.Sistema, bytesPdf, erro is null ? Prompt.UsuarioDocumento() : Prompt.CorrigirDocumento(erro), ct),
            avisos, MetodoImagem, "", relogio);
    }

    async Task<ExtracaoDetalhada> Perguntar(Func<string?, Task<string>> perguntar, List<string> avisos, string metodo, string texto, Stopwatch relogio)
    {
        string? resposta = null;
        RespostaNormalizada? r = null;
        var tentativa = 0;
        var sinalizou = false;
        try
        {
            while (tentativa < Math.Max(1, Tentativas))
            {
                tentativa++;
                resposta = Seguranca.ConferirResposta(await perguntar(tentativa == 1 ? null : r?.Erro));
                sinalizou |= Seguranca.ModeloSinalizou(resposta);
                r = NormalizadorResposta.Normalizar(resposta);
                if (r.Contrato is not null) break;
            }
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            RegistrarFalha?.Invoke(e);
            return new(new(null, [.. avisos, MensagemFalhaLeitura], metodo, texto.Length),
                texto, resposta, tentativa, relogio.Elapsed);
        }

        // O aviso de instruções vai primeiro: é o que o usuário mais precisa ver na conferência.
        if (sinalizou && !avisos.Contains(Seguranca.AvisoInstrucoes)) avisos.Insert(0, Seguranca.AvisoInstrucoes);
        else if (avisos.Remove(Seguranca.AvisoInstrucoes)) avisos.Insert(0, Seguranca.AvisoInstrucoes);
        avisos.AddRange(r!.Avisos);
        if (r.Contrato is null)
            return new(new(null, [.. avisos, r.Erro ?? "Não foi possível ler o contrato."], metodo, texto.Length), texto, resposta, tentativa, relogio.Elapsed);

        avisos.AddRange(Conferir(r.Contrato));
        return new(new(r.Contrato, avisos, metodo, texto.Length), texto, resposta, tentativa, relogio.Elapsed);
    }

    /// <summary>Checagens baratas que pegam alucinação antes do usuário confirmar.</summary>
    public static IEnumerable<string> Conferir(ContratoExtraido c)
    {
        var soma = c.ValorLiberado + c.Tarifas.Values.Sum() + (c.Seguro is { Optou: true } s ? s.Premio : 0) + c.Iof;
        if (Math.Abs(soma - c.ValorTotalFinanciado) > 1)
            yield return $"Liberado + tarifas + seguro + IOF = {Formato.Brl(soma)}, mas o total financiado lido foi {Formato.Brl(c.ValorTotalFinanciado)}. Confira os valores.";
        if (c.ValorParcela * c.NumeroParcelas <= c.ValorTotalFinanciado)
            yield return "A soma das parcelas não cobre o valor financiado. Confira parcela e prazo.";
        if (c.TaxaJurosAmDeclarada is > 30)
            yield return "Taxa mensal acima de 30%: confira se não foi lida a taxa anual no lugar da mensal.";
        if (c.PrimeiroVencimento <= c.DataEmissao)
            yield return "O primeiro vencimento está antes da emissão. Confira as datas.";
    }
}

/// <summary>
/// Modo de desenvolvimento/demo: se o nome do arquivo contém "CTR-xxx", devolve o contrato do gabarito.
/// Permite construir frontend e análise sem LLM rodando. Nunca usar como métrica de extração.
/// </summary>
public sealed class ExtratorGabarito(string pastaGabarito) : IExtratorContrato
{
    /// <summary>Dita na tela: o modo gabarito não lê o PDF, e isso não pode parecer leitura (demo pública).</summary>
    public const string MensagemSemLeitura =
        "Nesta versão pública, a leitura automática de PDF está desligada. Só os contratos de exemplo podem ser enviados " +
        "(arquivos com CTR-001 a CTR-030 no nome). Use um dos exemplos abaixo.";

    public Task<ResultadoExtracao> ExtrairAsync(Stream arquivo, string nomeArquivo, CancellationToken ct = default)
    {
        var m = System.Text.RegularExpressions.Regex.Match(nomeArquivo, @"CTR-\d{3}");
        var caminho = Path.Combine(pastaGabarito, m.Value + ".json");
        if (!m.Success || !File.Exists(caminho))
            return Task.FromResult(new ResultadoExtracao(null, [MensagemSemLeitura], "gabarito", 0));
        var caso = Gabarito.Carregar(File.ReadAllText(caminho));
        return Task.FromResult(new ResultadoExtracao(caso.Contrato,
            [$"Versão de demonstração: estes são os valores do contrato de exemplo {m.Value}, carregados pelo nome do arquivo. O PDF não foi lido."],
            "gabarito", 0));
    }
}
