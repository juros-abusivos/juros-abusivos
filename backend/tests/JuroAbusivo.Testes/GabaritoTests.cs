using JuroAbusivo.Core.Analise;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Mercado;

namespace JuroAbusivo.Testes;

/// <summary>
/// Regressão contra os 30 contratos sintéticos. Se um destes quebrar, alguém mudou o motor ou as regras:
/// ou o gabarito estava errado (corrija o gerador), ou o motor regrediu.
/// </summary>
public class GabaritoTests
{
    private static readonly string Pasta = Dados.PastaSinteticos();
    private static readonly AnalisadorContrato Analisador = new(new FonteSemente(Path.Combine(Pasta, "referencias_mercado.json")));

    public static IEnumerable<object[]> Casos() =>
        Directory.GetFiles(Path.Combine(Dados.PastaSinteticos(), "gabarito"), "CTR-*.json").Order().Select(f => new object[] { Path.GetFileName(f) });

    private static CasoGabarito Carregar(string arquivo) =>
        Gabarito.Carregar(File.ReadAllText(Path.Combine(Pasta, "gabarito", arquivo)));

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Taxa_efetiva_e_cet_batem_com_o_gabarito(string arquivo)
    {
        var caso = Carregar(arquivo);
        var r = await Analisador.AnalisarAsync(caso.Contrato, caso.DataReferencia);
        Assert.True(Math.Abs(caso.TaxaEfetivaAm - r.Calculo.TaxaEfetivaAm) < 0.002, $"{caso.Id} taxa {r.Calculo.TaxaEfetivaAm} ≠ {caso.TaxaEfetivaAm}");
        Assert.True(Math.Abs(caso.CetRealAa - r.Calculo.CetRealAa) < Math.Max(0.2, caso.CetRealAa * 0.002), $"{caso.Id} CET {r.Calculo.CetRealAa} ≠ {caso.CetRealAa}");
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Reais_acima_da_media_batem_com_o_gabarito(string arquivo)
    {
        var caso = Carregar(arquivo);
        var r = await Analisador.AnalisarAsync(caso.Contrato, caso.DataReferencia);
        Assert.NotNull(r.Mercado);
        Assert.True(Math.Abs(caso.PagoAcimaTotal - r.Mercado!.PagoAcimaDaMediaTotalPrevisto) <= 1.0, $"{caso.Id} total");
        Assert.True(Math.Abs(caso.PagoAcimaAteRef - r.Mercado.PagoAcimaDaMediaAteRef) <= 1.0, $"{caso.Id} até ref");
    }

    [Theory]
    [MemberData(nameof(Casos))]
    public async Task Sinais_sao_exatamente_os_esperados(string arquivo)
    {
        var caso = Carregar(arquivo);
        var r = await Analisador.AnalisarAsync(caso.Contrato, caso.DataReferencia);
        var obtidos = r.Sinais.Select(s => s.Codigo).Order().ToArray();
        Assert.Equal(caso.SinaisEsperados.Order().ToArray(), obtidos);
    }
}

internal static class Dados
{
    public static string PastaSinteticos()
    {
        if (Environment.GetEnvironmentVariable("JURO_DADOS_SINTETICOS") is { Length: > 0 } env) return env;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var c = Path.Combine(dir.FullName, "dados", "sinteticos");
            if (Directory.Exists(c)) return c;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("dados/sinteticos não encontrada acima de " + AppContext.BaseDirectory);
    }
}
