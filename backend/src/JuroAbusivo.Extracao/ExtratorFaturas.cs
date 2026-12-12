using System.Globalization;
using System.Text.RegularExpressions;
using JuroAbusivo.Core.Modelos;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Financeiro;
using static JuroAbusivo.Core.Formato;

namespace JuroAbusivo.Extracao;

/// <summary>
/// Um PDF enviado. O conteúdo só vive na memória durante a requisição (LGPD).
/// <paramref name="Texto"/>: o texto já lido na validação da API, para não ler o PDF de novo (nulo = ler aqui).
/// </summary>
public sealed record ArquivoFatura(string Nome, byte[] Conteudo, string? Texto = null);

/// <summary>Formato de ResultadoExtracaoFaturas em frontend/src/api/tipos.ts, mais o método usado.</summary>
public sealed record ResultadoExtracaoFaturas(
    string Emissor,
    IReadOnlyList<FaturaExtraida> Faturas,
    IReadOnlyList<string> Avisos,
    string Metodo);

public interface IExtratorFaturas
{
    Task<ResultadoExtracaoFaturas> ExtrairAsync(IReadOnlyList<ArquivoFatura> arquivos, CancellationToken ct = default);
}

/// <summary>
/// Caminho real, igual ao dos contratos: cada PDF → texto (<see cref="MontadorTexto"/>) → LLM →
/// <see cref="NormalizadorFatura"/>; depois <see cref="ConsolidadorFaturas"/> junta os meses e confere.
/// PDF sem camada de texto vai como imagem, se o provedor aceitar (Anthropic).
/// O resultado SEMPRE passa por confirmação do usuário na tela antes da análise.
/// </summary>
public sealed class ExtratorFaturasLlm(IExtratorTextoPdf pdf, IClienteLlm llm) : IExtratorFaturas
{
    private const int MaxCaracteres = 30_000;

    /// <summary>Uma nova tentativa quando a primeira resposta não vira fatura.</summary>
    public int Tentativas { get; init; } = 2;

    /// <summary>Chamadas ao LLM em paralelo (a leitura do PDF já é serializada em <see cref="ExtratorTextoPdfPig"/>).</summary>
    public int Paralelo { get; init; } = 4;

    /// <summary>Recebe a falha com o detalhe, para o log do servidor. O usuário só vê uma mensagem genérica.</summary>
    public Action<Exception>? RegistrarFalha { get; init; }

    public async Task<ResultadoExtracaoFaturas> ExtrairAsync(IReadOnlyList<ArquivoFatura> arquivos, CancellationToken ct = default)
    {
        using var vagas = new SemaphoreSlim(Math.Max(1, Paralelo));
        var lidas = await Task.WhenAll(arquivos.Select(async a =>
        {
            await vagas.WaitAsync(ct);
            try { return await LerUma(a, ct); }
            finally { vagas.Release(); }
        }));

        var avisos = lidas.SelectMany(l => l.Avisos).ToList();
        var metodo = lidas.Any(l => l.Metodo == ExtratorContratoLlm.MetodoImagem) ? ExtratorContratoLlm.MetodoImagem : ExtratorContratoLlm.MetodoTexto;
        var (emissor, faturas, avisosConsolidacao) = ConsolidadorFaturas.Consolidar(lidas.Where(l => l.Lida is not null).Select(l => l.Lida!).ToList());
        return new(emissor, faturas, [.. avisos, .. avisosConsolidacao], metodo);
    }

    private sealed record Leitura(FaturaLida? Lida, List<string> Avisos, string Metodo);

    private async Task<Leitura> LerUma(ArquivoFatura arquivo, CancellationToken ct)
    {
        string texto;
        try { texto = arquivo.Texto ?? pdf.Extrair(new MemoryStream(arquivo.Conteudo)); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            RegistrarFalha?.Invoke(e);
            return new(null, [$"{arquivo.Nome}: não consegui abrir o PDF. Confira se o arquivo é um PDF válido."], ExtratorContratoLlm.MetodoTexto);
        }

        var avisos = new List<string>();
        Func<string?, Task<string>> perguntar;
        string metodo;
        if (ExtratorContratoLlm.SemTexto(texto))
        {
            if (llm is not IClienteLlmDocumento doc)
                return new(null, [$"{arquivo.Nome}: o PDF não tem camada de texto (parece escaneado). Para ler PDFs escaneados, use o provedor Anthropic (Llm:Provedor = anthropic)."],
                    ExtratorContratoLlm.MetodoTexto);
            avisos.Add($"{arquivo.Nome}: PDF sem camada de texto, lido como imagem. Confira os valores com atenção redobrada.");
            metodo = ExtratorContratoLlm.MetodoImagem;
            perguntar = erro => doc.CompletarComPdfAsync(PromptFatura.Sistema, arquivo.Conteudo,
                erro is null ? PromptFatura.UsuarioDocumento() : PromptFatura.CorrigirDocumento(erro), ct);
        }
        else
        {
            var h = Seguranca.Higienizar(texto);
            texto = Anonimizador.Anonimizar(h.Texto).Texto;
            if (h.Suspeito) avisos.Add($"{arquivo.Nome}: {Seguranca.AvisoInstrucoes}");
            if (texto.Length > MaxCaracteres)
            {
                avisos.Add($"{arquivo.Nome}: texto truncado em {MaxCaracteres} caracteres.");
                texto = texto[..MaxCaracteres];
            }
            metodo = ExtratorContratoLlm.MetodoTexto;
            perguntar = erro => llm.CompletarAsync(PromptFatura.Sistema,
                erro is null ? PromptFatura.Usuario(texto) : PromptFatura.Corrigir(texto, erro), ct);
        }

        RespostaFatura? r = null;
        var sinalizou = false;
        try
        {
            for (var tentativa = 1; tentativa <= Math.Max(1, Tentativas); tentativa++)
            {
                var resposta = Seguranca.ConferirResposta(await perguntar(tentativa == 1 ? null : r?.Erro));
                sinalizou |= Seguranca.ModeloSinalizou(resposta);
                r = NormalizadorFatura.Normalizar(resposta, arquivo.Nome);
                if (r.Lida is not null) break;
            }
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            RegistrarFalha?.Invoke(e);
            return new(null, [.. avisos, $"{arquivo.Nome}: não foi possível ler a fatura agora. Tente de novo em instantes."], metodo);
        }

        if (sinalizou && !avisos.Any(a => a.Contains(Seguranca.AvisoInstrucoes))) avisos.Insert(0, $"{arquivo.Nome}: {Seguranca.AvisoInstrucoes}");
        avisos.AddRange(r!.Avisos);
        if (r.Lida is null) avisos.Add($"{arquivo.Nome}: não foi possível ler a fatura. {r.Erro}");
        return new(r.Lida, avisos, metodo);
    }
}

/// <summary>
/// Junta as faturas lidas: ordena por mês, descarta mês repetido, completa o pagamento com a fatura seguinte,
/// escolhe o emissor e faz conferências baratas que pegam erro de leitura antes do usuário confirmar.
/// </summary>
public static class ConsolidadorFaturas
{
    public static (string Emissor, List<FaturaExtraida> Faturas, List<string> Avisos) Consolidar(IReadOnlyList<FaturaLida> lidas)
    {
        var avisos = new List<string>();

        var porMes = new List<FaturaLida>();
        foreach (var g in lidas.GroupBy(l => l.Fatura.Mes).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var escolhida = g.First();
            porMes.Add(escolhida);
            if (g.Count() > 1)
                avisos.Add($"Mais de uma fatura de {MesExtenso(g.Key)} ({string.Join(", ", g.Select(l => l.Arquivo))}). Usei {escolhida.Arquivo}.");
        }

        var faturas = new List<FaturaExtraida>();
        for (var i = 0; i < porMes.Count; i++)
        {
            var l = porMes[i];
            var f = l.Fatura;
            if (!l.PagamentoConhecido)
            {
                var seguinte = i + 1 < porMes.Count && porMes[i + 1].Fatura.Mes == MesSeguinte(f.Mes) ? porMes[i + 1] : null;
                if (seguinte?.Fatura.ParcelamentoFatura?.Numero == 1)
                {
                    f = f with { ValorPago = f.Total, SaldoRotativo = 0 };
                    avisos.Add($"Fatura de {MesExtenso(f.Mes)}: parcelada (o parcelamento começa na fatura seguinte).");
                }
                else if (seguinte?.PagamentoRecebidoAnterior is { } pago)
                {
                    var saldo = seguinte.SaldoRotativoAnterior ?? Taxas.R2(Math.Max(0, f.Total - pago));
                    f = f with { ValorPago = pago, SaldoRotativo = saldo };
                    avisos.Add($"Fatura de {MesExtenso(f.Mes)}: pagamento de {Brl(pago)} lido na fatura seguinte. Multa e juros de mora, se houver, entram no saldo do rotativo.");
                }
                else
                {
                    f = f with { ValorPago = f.Total, SaldoRotativo = 0 };
                    avisos.Add($"Fatura de {MesExtenso(f.Mes)}: não achei quanto foi pago. Considerei paga integralmente; corrija na tela se não foi.");
                }
            }
            faturas.Add(f);
        }

        for (var i = 1; i < faturas.Count; i++)
            for (var m = MesSeguinte(faturas[i - 1].Mes); string.CompareOrdinal(m, faturas[i].Mes) < 0; m = MesSeguinte(m))
                avisos.Add($"Falta a fatura de {MesExtenso(m)}. Sem ela, o teto e o padrão 3 em 6 podem ficar incompletos.");

        avisos.AddRange(Conferir(faturas));

        var emissores = porMes.Where(l => l.Emissor is not null).GroupBy(l => l.Emissor!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ToList();
        var emissor = emissores.FirstOrDefault()?.Key ?? "";
        if (emissores.Count > 1)
            avisos.Add($"As faturas parecem ser de emissores diferentes ({string.Join(", ", emissores.Select(g => g.Key))}). Envie as faturas de um cartão por vez.");
        if (emissor.Length == 0 && faturas.Count > 0)
            avisos.Add("Não achei o nome do emissor do cartão. Preencha na tela.");

        return (emissor, faturas, avisos);
    }

    /// <summary>Checagens baratas que pegam alucinação ou leitura trocada antes do usuário confirmar.</summary>
    public static IEnumerable<string> Conferir(IReadOnlyList<FaturaExtraida> faturas)
    {
        for (var i = 0; i < faturas.Count; i++)
        {
            var f = faturas[i];
            var mes = MesExtenso(f.Mes);
            if (f.PagamentoMinimo > f.Total + 0.01)
                yield return $"Fatura de {mes}: o pagamento mínimo ({Brl(f.PagamentoMinimo)}) é maior que o total ({Brl(f.Total)}). Confira.";
            if (f.TaxaRotativoAm > 30)
                yield return $"Fatura de {mes}: taxa do rotativo de {Pct(f.TaxaRotativoAm)} ao mês. Confira se não foi lida a taxa anual.";
            if (f.ValorPago > f.Total + 0.01)
                yield return $"Fatura de {mes}: o valor pago ({Brl(f.ValorPago)}) é maior que o total ({Brl(f.Total)}). Confira.";

            // Juros desta fatura ≈ rotativo da anterior × taxa (só entre meses seguidos).
            if (i > 0 && faturas[i - 1].Mes == MesAnterior(f.Mes) && f.TaxaRotativoAm > 0)
            {
                var esperado = faturas[i - 1].SaldoRotativo * f.TaxaRotativoAm / 100;
                if (Math.Abs(esperado - f.JurosRotativo) > Math.Max(1, esperado * 0.01))
                    yield return $"Fatura de {mes}: juros do rotativo de {Brl(f.JurosRotativo)}, mas {Pct(f.TaxaRotativoAm)} sobre o saldo de {Brl(faturas[i - 1].SaldoRotativo)} daria cerca de {Brl(esperado)}. Confira.";
            }
        }
    }

    private static string MesSeguinte(string aaaaMm) => Deslocar(aaaaMm, 1);
    private static string MesAnterior(string aaaaMm) => Deslocar(aaaaMm, -1);

    private static string Deslocar(string aaaaMm, int meses) =>
        DateOnly.ParseExact(aaaaMm + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).AddMonths(meses).ToString("yyyy-MM", CultureInfo.InvariantCulture);
}

/// <summary>
/// Modo de desenvolvimento/demo: um PDF com "FAT-xxx-AAAA-MM" no nome devolve a fatura do gabarito.
/// Permite usar a tela de upload sem LLM. Nunca usar como métrica de extração.
/// </summary>
public sealed partial class ExtratorFaturasGabarito(string pastaGabarito) : IExtratorFaturas
{
    [GeneratedRegex(@"(FAT-\d{3})-(\d{4}-\d{2})")]
    private static partial Regex NomeFatura();

    public Task<ResultadoExtracaoFaturas> ExtrairAsync(IReadOnlyList<ArquivoFatura> arquivos, CancellationToken ct = default)
    {
        var avisos = new List<string> { "Versão de demonstração: estes são os valores das faturas de exemplo, carregados pelo nome dos arquivos. Os PDFs não foram lidos." };
        var lidas = new List<FaturaLida>();
        var casos = new Dictionary<string, CasoGabaritoCartao?>();
        foreach (var a in arquivos)
        {
            var m = NomeFatura().Match(a.Nome);
            if (!m.Success)
            {
                avisos.Add($"{a.Nome}: nesta versão pública, a leitura automática de PDF está desligada. Só as faturas de exemplo podem ser enviadas (arquivos com FAT-001-AAAA-MM no nome). Use um dos exemplos abaixo.");
                continue;
            }
            var codigo = m.Groups[1].Value;
            if (!casos.TryGetValue(codigo, out var caso))
            {
                var caminho = Path.Combine(pastaGabarito, codigo + ".json");
                casos[codigo] = caso = File.Exists(caminho) ? GabaritoCartao.Carregar(File.ReadAllText(caminho)) : null;
            }
            var fatura = caso?.Conjunto.Faturas.FirstOrDefault(f => f.Mes == m.Groups[2].Value);
            if (fatura is null)
            {
                avisos.Add($"{a.Nome}: não há fatura de {m.Groups[2].Value} no gabarito {codigo}.");
                continue;
            }
            lidas.Add(new FaturaLida(a.Nome, caso!.Conjunto.Emissor, fatura, true, null, null));
        }

        var (emissor, faturas, avisosConsolidacao) = ConsolidadorFaturas.Consolidar(lidas);
        return Task.FromResult(new ResultadoExtracaoFaturas(emissor, faturas, [.. avisos, .. avisosConsolidacao], "gabarito"));
    }
}
