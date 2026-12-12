using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Mercado;

namespace JuroAbusivo.Testes;

/// <summary>
/// Medição de 12/12/2026: com o SGS fora do ar, toda visita ao Mapa esperava o timeout inteiro (15 s) antes de cair
/// na semente, porque falha e resposta vazia não ficavam guardadas. Agora a API que falhou ou voltou vazia
/// é pulada para a mesma chave até a janela passar.
/// </summary>
public sealed class CacheNegativoMercadoTests
{
    private static readonly TimeSpan JanelaVazio = TimeSpan.FromHours(6);
    private static readonly TimeSpan JanelaFalha = TimeSpan.FromMinutes(15);

    private sealed class Relogio(DateTimeOffset agora) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = agora;
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    /// <summary>Faz o papel do SGS/Olinda e conta quantas vezes foi chamada.</summary>
    private sealed class FonteContada(Func<int, Task> comportamento, bool vazia = false) : IFonteTaxasMercado
    {
        private int _chamadas;
        public int Chamadas => _chamadas;

        public async Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
        {
            await comportamento(Interlocked.Increment(ref _chamadas));
            return vazia ? null : new(modalidade, ano, mes, 1.97, "api");
        }

        public async Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default)
        {
            await comportamento(Interlocked.Increment(ref _chamadas));
            return vazia ? [] : [new("Banco API", "00000000", 1.5, 19.56, 1, "api")];
        }
    }

    private static readonly Func<int, Task> Normal = _ => Task.CompletedTask;
    private static readonly Func<int, Task> Timeout = _ => Task.FromException(new TaskCanceledException("timeout do HttpClient"));

    private static FonteSemente Semente() =>
        new(Path.Combine(Dados.PastaSinteticos(), "referencias_mercado.json"),
            Path.Combine(Dados.PastaSinteticos(), "..", "mercado", "ranking_instituicoes.json"));

    private static FonteComFallback Fallback(IFonteTaxasMercado api, Relogio relogio) =>
        new([api, Semente()], pastaCache: null, JanelaVazio, JanelaFalha, relogio);

    [Fact]
    public async Task Resposta_vazia_nao_e_consultada_de_novo_dentro_da_janela()
    {
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        var api = new FonteContada(Normal, vazia: true);
        var fonte = Fallback(api, relogio);

        await fonte.TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 12);
        relogio.Agora += JanelaVazio - TimeSpan.FromMinutes(1);
        await fonte.TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 12);
        Assert.Equal(1, api.Chamadas);

        relogio.Agora += TimeSpan.FromMinutes(2);
        await fonte.TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 12);
        Assert.Equal(2, api.Chamadas);
    }

    [Fact]
    public async Task Timeout_nao_e_repetido_dentro_da_janela_e_cai_na_semente()
    {
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        var api = new FonteContada(Timeout);
        var fonte = Fallback(api, relogio);

        var primeira = await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);
        relogio.Agora += JanelaFalha - TimeSpan.FromSeconds(1);
        var segunda = await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);

        Assert.Equal(1, api.Chamadas);
        Assert.NotNull(primeira);              // a semente responde
        Assert.Equal(primeira!.TaxaAm, segunda!.TaxaAm);

        relogio.Agora += TimeSpan.FromSeconds(2);
        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);
        Assert.Equal(2, api.Chamadas);
    }

    [Fact]
    public async Task Falha_numa_chave_nao_afeta_outra()
    {
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        var api = new FonteContada(Timeout);
        var fonte = Fallback(api, relogio);

        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);
        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 8);
        await fonte.MediaDaModalidadeAsync(Modalidade.ConsignadoInss, 2026, 9);

        Assert.Equal(3, api.Chamadas);
    }

    [Fact]
    public async Task Fonte_lenta_que_falhou_nao_faz_a_proxima_visita_esperar()
    {
        // A 1ª chamada espera a API até o timeout; a 2ª vai direto para a semente.
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        var api = new FonteContada(async n =>
        {
            await Task.Delay(n == 1 ? 50 : 10_000);
            throw new TaskCanceledException("timeout do HttpClient");
        });
        var fonte = Fallback(api, relogio);
        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);

        var tempo = System.Diagnostics.Stopwatch.StartNew();
        var r = await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);

        Assert.NotNull(r);
        Assert.True(tempo.Elapsed < TimeSpan.FromSeconds(1), $"levou {tempo.Elapsed}");
        Assert.Equal(1, api.Chamadas);
    }

    [Fact]
    public async Task Cancelamento_da_requisicao_nao_marca_a_fonte_como_falha()
    {
        var relogio = new Relogio(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();
        var api = new FonteContada(Timeout);
        var fonte = Fallback(api, relogio);

        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9, cancelado.Token);
        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 9);

        Assert.Equal(2, api.Chamadas);
    }

    [Fact]
    public async Task Resposta_com_dado_continua_indo_para_o_cache_em_disco()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "juro-abusivo-cache-neg-" + Guid.NewGuid().ToString("N"));
        try
        {
            var api = new FonteContada(Normal);
            var fonte = new FonteComFallback([api, Semente()], pasta);

            await fonte.TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 10);
            var r = await new FonteComFallback([Semente()], pasta).TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 10);

            Assert.Equal("Banco API", Assert.Single(r).Instituicao);
        }
        finally
        {
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }
}
