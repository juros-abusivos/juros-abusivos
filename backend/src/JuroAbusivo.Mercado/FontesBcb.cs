using JuroAbusivo.Core;
using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Financeiro;

namespace JuroAbusivo.Mercado;

/// <summary>
/// SGS do Banco Central: taxa média mensal por modalidade.
/// GET {base}bcdata.sgs.{codigo}/dados?formato=json&amp;dataInicial=01/09/2026&amp;dataFinal=30/09/2026
/// Exemplo da série mensal 25471: [{"data":"01/09/2026","valor":"1.96"}]
/// </summary>
public sealed class FonteSgs(HttpClient http, OpcoesMercado opcoes) : IFonteTaxasMercado
{
    public async Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
    {
        if (!opcoes.SeriesSgs.TryGetValue(modalidade, out var serie)) return null;

        var ini = new DateOnly(ano, mes, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        var url = $"{opcoes.SgsBaseUrl}bcdata.sgs.{serie.Codigo}/dados?formato=json" +
                  $"&dataInicial={ini:dd/MM/yyyy}&dataFinal={fim:dd/MM/yyyy}";

        var pontos = await http.GetFromJsonAsync<List<PontoSgs>>(url, ct);
        var ponto = pontos?.FirstOrDefault();
        if (ponto is null || !double.TryParse(ponto.Valor, NumberStyles.Float, CultureInfo.InvariantCulture, out var valor))
            return null;

        var am = serie.Unidade == UnidadeTaxa.AoAno ? Taxas.AnualParaMensal(valor) : valor;
        return new TaxaMediaMercado(modalidade, ano, mes, am, $"BC/SGS série {serie.Codigo} ({mes:00}/{ano})");
    }

    public Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TaxaInstituicao>>([]);

    private sealed record PontoSgs(string Data, string Valor);
}

/// <summary>
/// Olinda taxaJuros v2: taxa por instituição, média de 5 dias úteis.
/// Usa o primeiro período que começa no mês da contratação.
/// Consulta as taxas de pessoa física.
/// </summary>
public sealed class FonteOlinda(HttpClient http, OpcoesMercado opcoes) : IFonteTaxasMercado
{
    public Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default) =>
        Task.FromResult<TaxaMediaMercado?>(null);

    public async Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
    {
        if (!opcoes.ModalidadesOlinda.TryGetValue(modalidade, out var nome)) return [];

        var ini = new DateOnly(ano, mes, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        var filtro = $"Segmento eq 'PESSOA FÍSICA' and Modalidade eq '{nome}' and InicioPeriodo ge '{ini:yyyy-MM-dd}' and InicioPeriodo le '{fim:yyyy-MM-dd}'";
        var url = $"{opcoes.OlindaBaseUrl}TaxasJurosDiariaPorInicioPeriodo?$format=json&$top=1000" +
                  $"&$filter={Uri.EscapeDataString(filtro)}&$orderby=InicioPeriodo,Posicao";

        var resp = await http.GetFromJsonAsync<RespostaOData>(url, ct);
        if (resp?.Value is not { Count: > 0 } linhas) return [];

        var primeiroPeriodo = linhas.Min(l => l.InicioPeriodo)!;
        return linhas
            .Where(l => l.InicioPeriodo == primeiroPeriodo)
            .Select(l => new TaxaInstituicao(l.InstituicaoFinanceira ?? "?", l.Cnpj8, l.TaxaJurosAoMes, l.TaxaJurosAoAno, l.Posicao,
                $"{l.InicioPeriodo} a {l.FimPeriodo}"))
            .OrderBy(t => t.Posicao)
            .ToList();
    }

    private sealed record RespostaOData([property: JsonPropertyName("value")] List<LinhaOlinda>? Value);

    private sealed record LinhaOlinda(
        string? InicioPeriodo, string? FimPeriodo, string? Segmento, string? Modalidade, int Posicao,
        string? InstituicaoFinanceira, double TaxaJurosAoMes, double TaxaJurosAoAno,
        [property: JsonPropertyName("cnpj8")] string? Cnpj8);
}

/// <summary>
/// Ordem de consulta: cache em disco → APIs do BC → semente local.
/// Qualquer falha de rede cai para a próxima. A demo nunca quebra por causa do BC fora do ar.
/// <para>
/// Também lembra, em memória, o que não deu certo: uma API do BC que voltou vazia (mês ainda não publicado)
/// ou que falhou (fora do ar, timeout) não é consultada de novo para a mesma chave até a janela passar.
/// Sem isso, com o SGS fora do ar, toda visita esperava o timeout inteiro antes de cair na semente.
/// Fica em memória, não em disco: no Render o disco é apagado a cada deploy, e um novo processo deve tentar de novo.
/// </para>
/// </summary>
public sealed class FonteComFallback(
    IReadOnlyList<IFonteTaxasMercado> fontes,
    string? pastaCache = null,
    TimeSpan? janelaVazio = null,
    TimeSpan? janelaFalha = null,
    TimeProvider? relogio = null) : IFonteTaxasMercado
{
    private readonly TimeSpan _janelaVazio = janelaVazio ?? TimeSpan.FromHours(6);
    private readonly TimeSpan _janelaFalha = janelaFalha ?? TimeSpan.FromMinutes(15);
    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;

    /// <summary>"fonte|chave" → não consultar essa fonte para essa chave antes deste instante.</summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> _naoTentarAntes = new();

    public async Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
    {
        // As médias antigas de veículos foram calculadas com a série anual 20749.
        var chave = $"media_sgs_{modalidade}_{ano:0000}-{mes:00}";
        if (LerCache<TaxaMediaMercado>(chave) is { } c) return c;
        for (var i = 0; i < fontes.Count; i++)
        {
            var f = fontes[i];
            if (Pular(i, chave)) continue;
            try
            {
                var r = await f.MediaDaModalidadeAsync(modalidade, ano, mes, ct);
                if (r is null) { Marcar(f, i, chave, _janelaVazio); continue; }
                if (f is not FonteSemente) GravarCache(chave, r);
                return r;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
            {
                if (!ct.IsCancellationRequested) Marcar(f, i, chave, _janelaFalha);
            }
        }
        return null;
    }

    public async Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
    {
        var chave = $"ranking_{modalidade}_{ano:0000}-{mes:00}";
        if (LerCache<List<TaxaInstituicao>>(chave) is { Count: > 0 } c) return c;
        for (var i = 0; i < fontes.Count; i++)
        {
            var f = fontes[i];
            if (Pular(i, chave)) continue;
            try
            {
                var r = await f.TaxasPorInstituicaoAsync(modalidade, ano, mes, ct);
                if (r.Count == 0) { Marcar(f, i, chave, _janelaVazio); continue; }
                if (f is not FonteSemente) GravarCache(chave, r);
                return r;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
            {
                // Cancelamento da própria requisição (o usuário fechou a página) não é falha da fonte.
                if (!ct.IsCancellationRequested) Marcar(f, i, chave, _janelaFalha);
            }
        }
        return [];
    }

    private bool Pular(int fonte, string chave) =>
        _naoTentarAntes.TryGetValue($"{fonte}|{chave}", out var ate) && _relogio.GetUtcNow() < ate;

    // A semente é local e instantânea: não há o que poupar.
    private void Marcar(IFonteTaxasMercado f, int fonte, string chave, TimeSpan janela)
    {
        if (f is not FonteSemente) _naoTentarAntes[$"{fonte}|{chave}"] = _relogio.GetUtcNow() + janela;
    }

    // O cache é só atalho: falha ao ler ou gravar vira "sem cache", nunca 500. A tela de resultado chama
    // /analisar e /saidas/portabilidade ao mesmo tempo, e as duas gravavam o mesmo arquivo (IOException no Windows).

    private T? LerCache<T>(string chave) where T : class
    {
        if (pastaCache is null) return null;
        var arq = Path.Combine(pastaCache, chave + ".json");
        try { return File.Exists(arq) ? JsonSerializer.Deserialize<T>(File.ReadAllText(arq), Json.Opcoes) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void GravarCache<T>(string chave, T valor)
    {
        if (pastaCache is null) return;
        // Grava num arquivo temporário e troca de uma vez: quem lê nunca vê o arquivo pela metade.
        var tmp = Path.Combine(pastaCache, $"{chave}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(pastaCache);
            File.WriteAllText(tmp, JsonSerializer.Serialize(valor, Json.Opcoes));
            File.Move(tmp, Path.Combine(pastaCache, chave + ".json"), overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(tmp); } catch (IOException) { }
        }
    }
}
