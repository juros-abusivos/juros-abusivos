using System.Threading.RateLimiting;

namespace JuroAbusivo.Api;

/// <summary>
/// Seção "LimiteLeitura" do appsettings. Só vale com Extracao:Modo = llm: cada PDF lido gasta da chave da Anthropic,
/// e a URL é pública. No modo gabarito não há custo e não há limite.
/// </summary>
public sealed class OpcoesLimiteLeitura
{
    /// <summary>
    /// Envios por endereço IP por hora (um contrato ou um lote de faturas conta como um envio). Segunda barreira:
    /// segura quem manda muitos envios pequenos, inclusive arquivos inválidos, que não chegam ao limite por PDF.
    /// </summary>
    public int PorIpPorHora { get; set; } = 20;

    /// <summary>PDFs por endereço IP por hora (um lote de 12 faturas conta 12). É o limite que protege a cota do dia.</summary>
    public int PdfsPorIpPorHora { get; set; } = 30;

    /// <summary>PDFs lidos com IA por dia, somando todo mundo (uma fatura = um PDF). Protege o limite de gasto da chave.</summary>
    public int PorDia { get; set; } = 300;

    /// <summary>Páginas no máximo de um contrato com camada de texto.</summary>
    public int PaginasContrato { get; set; } = 40;

    /// <summary>Páginas no máximo de uma fatura.</summary>
    public int PaginasFatura { get; set; } = 10;

    /// <summary>Páginas no máximo de um PDF escaneado (vai inteiro como imagem para a IA, e custa por página).</summary>
    public int PaginasEscaneado { get; set; } = 20;

    /// <summary>Um PDF escaneado gasta da cota do dia uma leitura a cada tantas páginas (arredondado para cima).</summary>
    public int PaginasPorLeituraEscaneada { get; set; } = 5;

    /// <summary>Tempo máximo na fila de leitura de PDF. Depois disso, 503.</summary>
    public int EsperaLeituraSegundos { get; set; } = 10;

    /// <summary>
    /// Usar CF-Connecting-IP/True-Client-IP como IP do usuário. Só é seguro atrás do Cloudflare, que sobrescreve esses
    /// cabeçalhos. Sem valor: liga sozinho no Render (variável RENDER = "true", sempre presente lá) e desliga fora dele.
    /// Desligado no Render, todo mundo cairia no mesmo IP interno e o limite viraria global.
    /// </summary>
    public bool? ConfiarCabecalhosCloudflare { get; set; }

    public bool ConfiaNoCloudflare() =>
        ConfiarCabecalhosCloudflare ?? Environment.GetEnvironmentVariable("RENDER") == "true";

    public const string Politica = "leitura-ia";

    public const string MensagemPorIp =
        "Você já enviou muitos arquivos para leitura na última hora. Tente de novo mais tarde ou use um dos exemplos, que não têm limite.";

    public const string MensagemPorDia =
        "A cota diária de leituras com inteligência artificial desta versão pública acabou. Use um dos exemplos ou tente amanhã.";

    public const string MensagemFilaCheia = "Muitas leituras ao mesmo tempo. Tente de novo em instantes.";

    public const string MensagemSemConsentimento = "Marque a caixa de consentimento para enviar o arquivo.";
}

/// <summary>
/// Chave do limite por IP. No Render, o Cloudflare fica na frente e grava o IP do usuário em CF-Connecting-IP
/// (e True-Client-IP), sobrescrevendo o que o cliente mandar. O X-Forwarded-For não serve: o Render só acrescenta
/// entradas, e a última é um IP interno que muda a cada requisição (medido em 30/11/2026: 12 envios, nenhum 429).
/// Fora do Cloudflare esses cabeçalhos são ignorados (o cliente poderia inventá-los) e vale o IP da conexão,
/// já ajustado pelo ForwardedHeaders.
/// </summary>
public static class IpDoCliente
{
    public static readonly string[] Cabecalhos = ["CF-Connecting-IP", "True-Client-IP"];

    public static string Chave(HttpContext http, bool confiarCloudflare)
    {
        if (confiarCloudflare)
            foreach (var nome in Cabecalhos)
                if (System.Net.IPAddress.TryParse(http.Request.Headers[nome].ToString().Trim(), out var ip))
                    return ip.ToString();
        return http.Connection.RemoteIpAddress?.ToString() ?? "sem-ip";
    }
}

/// <summary>
/// Limite de PDFs por IP por hora (janela fixa). O limite por requisição do AddRateLimiter não serve sozinho:
/// um lote de 24 faturas conta como uma requisição. Em memória: reinicia com o servidor.
/// </summary>
public sealed class LimitePdfsPorIp(OpcoesLimiteLeitura opcoes) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limite = PartitionedRateLimiter.Create<string, string>(ip =>
        RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = opcoes.PdfsPorIpPorHora,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
        }));

    /// <summary>Reserva <paramref name="pdfs"/> PDFs para o IP. False se passar do limite da hora (nada é reservado).</summary>
    public bool TentarConsumir(string ip, int pdfs)
    {
        if (pdfs > opcoes.PdfsPorIpPorHora) return false; // AttemptAcquire lança exceção acima do PermitLimit
        using var lease = _limite.AttemptAcquire(ip, pdfs);
        return lease.IsAcquired;
    }

    public void Dispose() => _limite.Dispose();
}

/// <summary>Teto diário global de PDFs lidos com IA. Em memória: reinicia com o servidor e na virada do dia (UTC).</summary>
public sealed class CotaDiariaLeitura(OpcoesLimiteLeitura opcoes, TimeProvider? relogio = null)
{
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;
    private readonly Lock _trava = new();
    private DateOnly _dia;
    private int _usadas;

    /// <summary>Reserva <paramref name="pdfs"/> leituras. False se passar do teto do dia (nada é reservado).</summary>
    public bool TentarConsumir(int pdfs)
    {
        lock (_trava)
        {
            var hoje = DateOnly.FromDateTime(_relogio.GetUtcNow().UtcDateTime);
            if (hoje != _dia) (_dia, _usadas) = (hoje, 0);
            if (_usadas + pdfs > opcoes.PorDia) return false;
            _usadas += pdfs;
            return true;
        }
    }
}
