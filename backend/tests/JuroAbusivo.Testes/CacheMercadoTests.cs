using JuroAbusivo.Core.Mercado;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Mercado;

namespace JuroAbusivo.Testes;

/// <summary>
/// O cache em disco do mercado é só atalho. A tela de resultado chama /analisar e /saidas/portabilidade
/// ao mesmo tempo; antes, as duas gravavam o mesmo arquivo e uma delas respondia 500 (IOException no Windows).
/// </summary>
public sealed class CacheMercadoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "juro-abusivo-cache-" + Guid.NewGuid().ToString("N"));

    /// <summary>Faz o papel do SGS/Olinda: responde sempre, para o resultado ir ao cache.</summary>
    private sealed class FonteFalsa : IFonteTaxasMercado
    {
        public Task<TaxaMediaMercado?> MediaDaModalidadeAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default) =>
            Task.FromResult<TaxaMediaMercado?>(new(modalidade, ano, mes, 1.97, "teste"));

        public Task<IReadOnlyList<TaxaInstituicao>> TaxasPorInstituicaoAsync(Modalidade modalidade, int ano, int mes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TaxaInstituicao>>([new("Banco X", "00000000", 1.5, 19.56, 1, "teste")]);
    }

    [Fact]
    public async Task Chamadas_simultaneas_nao_quebram_ao_gravar_o_cache()
    {
        var fonte = new FonteComFallback([new FonteFalsa()], _pasta);

        var tarefas = Enumerable.Range(0, 64).Select(k => Task.Run(async () =>
            k % 2 == 0
                ? (await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 8))!.TaxaAm
                : (await fonte.TaxasPorInstituicaoAsync(Modalidade.AquisicaoVeiculos, 2026, 8))[0].TaxaAm));

        var taxas = await Task.WhenAll(tarefas);

        Assert.All(taxas, t => Assert.True(t is 1.97 or 1.5));
        Assert.Empty(Directory.GetFiles(_pasta, "*.tmp")); // nenhum temporário esquecido
    }

    [Fact]
    public async Task Cache_corrompido_vira_cache_vazio()
    {
        // Grava o cache de verdade e o estraga, para o teste não depender do nome do arquivo.
        var fonte = new FonteComFallback([new FonteFalsa()], _pasta);
        await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 8);
        await File.WriteAllTextAsync(Assert.Single(Directory.GetFiles(_pasta)), "{ meio arquivo");

        var r = await fonte.MediaDaModalidadeAsync(Modalidade.AquisicaoVeiculos, 2026, 8);

        Assert.Equal(1.97, r!.TaxaAm);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
    }
}
