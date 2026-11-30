namespace JuroAbusivo.Api;

/// <summary>
/// Seção "LimiteLeitura" do appsettings. Só vale com Extracao:Modo = llm: cada PDF lido gasta da chave da Anthropic,
/// e a URL é pública. No modo gabarito não há custo e não há limite.
/// </summary>
public sealed class OpcoesLimiteLeitura
{
    /// <summary>Envios de PDF por endereço IP por hora (contrato ou lote de faturas contam como um envio).</summary>
    public int PorIpPorHora { get; set; } = 10;

    /// <summary>PDFs lidos com IA por dia, somando todo mundo (uma fatura = um PDF). Protege o limite de gasto da chave.</summary>
    public int PorDia { get; set; } = 300;

    public const string Politica = "leitura-ia";

    public const string MensagemPorIp =
        "Você já enviou muitos arquivos para leitura na última hora. Tente de novo mais tarde ou use um dos exemplos, que não têm limite.";

    public const string MensagemPorDia =
        "A cota diária de leituras com inteligência artificial desta versão pública acabou. Use um dos exemplos ou tente amanhã.";
}

/// <summary>
/// Chave do limite por IP. No Render, o Cloudflare fica na frente e grava o IP do usuário em CF-Connecting-IP
/// (e True-Client-IP), sobrescrevendo o que o cliente mandar. O X-Forwarded-For não serve: o Render só acrescenta
/// entradas, e a última é um IP interno que muda a cada requisição (medido em 30/11/2026: 12 envios, nenhum 429).
/// Sem esses cabeçalhos (rodando local ou atrás de outro proxy), vale o IP da conexão, já ajustado pelo ForwardedHeaders.
/// </summary>
public static class IpDoCliente
{
    public static readonly string[] Cabecalhos = ["CF-Connecting-IP", "True-Client-IP"];

    public static string Chave(HttpContext http)
    {
        foreach (var nome in Cabecalhos)
            if (System.Net.IPAddress.TryParse(http.Request.Headers[nome].ToString().Trim(), out var ip))
                return ip.ToString();
        return http.Connection.RemoteIpAddress?.ToString() ?? "sem-ip";
    }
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
