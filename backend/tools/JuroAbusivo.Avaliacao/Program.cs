// Avaliação do motor contra o gabarito dos contratos sintéticos.
// Uso: dotnet run --project tools/JuroAbusivo.Avaliacao -- [pasta-dados-sinteticos] [--md relatorio.md] [--contratos <pasta>]
// --contratos: em vez do contrato impresso do gabarito, analisa os contratos extraídos pelo LLM
// (a pasta contrato/ de uma rodada do JuroAbusivo.ExtracaoLote). Casos sem arquivo contam como "não extraído".
using System.Globalization;
using System.Text;
using System.Text.Json;
using JuroAbusivo.Core.Sinteticos;
using JuroAbusivo.Core.Analise;
using JuroAbusivo.Mercado;

var iMd = Array.IndexOf(args, "--md");
var md = iMd >= 0 && iMd + 1 < args.Length ? args[iMd + 1] : null;
var iCt = Array.IndexOf(args, "--contratos");
var pastaContratos = iCt >= 0 && iCt + 1 < args.Length ? args[iCt + 1] : null;
var posicionais = args.Where((a, i) => !a.StartsWith("--") && !(iMd >= 0 && i == iMd + 1) && !(iCt >= 0 && i == iCt + 1)).ToArray();
var pasta = posicionais.FirstOrDefault() ?? AcharPastaDados();

var casos = Gabarito.CarregarPasta(Path.Combine(pasta, "gabarito"));
var fonte = new FonteSemente(Path.Combine(pasta, "referencias_mercado.json"));
var analisador = new AnalisadorContrato(fonte);

var inv = CultureInfo.InvariantCulture;
var linhas = new List<string>();
var falhas = 0;
var (vp, fp, fn) = (0, 0, 0);
var porCodigo = new Dictionary<string, (int Vp, int Fp, int Fn)>();

var naoExtraidos = 0;
foreach (var casoGabarito in casos)
{
    var caso = casoGabarito;
    if (pastaContratos is not null)
    {
        var arq = Path.Combine(pastaContratos, caso.Id + ".json");
        if (!File.Exists(arq))
        {
            naoExtraidos++; falhas++; fn += caso.SinaisEsperados.Count;
            foreach (var cod in caso.SinaisEsperados) { var a = porCodigo.GetValueOrDefault(cod); a.Fn++; porCodigo[cod] = a; }
            linhas.Add($"| {caso.Id} | - | - | - | - | - | não extraído |");
            continue;
        }
        var no = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(arq))!;
        var extraido = (no["contrato"] ?? no).Deserialize<JuroAbusivo.Core.Modelos.ContratoExtraido>(JuroAbusivo.Core.Json.Opcoes)!;
        caso = caso with { Contrato = extraido };
    }
    var r = await analisador.AnalisarAsync(caso.Contrato, caso.DataReferencia);
    var problemas = new List<string>();

    void Checar(string nome, double esperado, double obtido, double tol)
    {
        if (Math.Abs(esperado - obtido) > tol) problemas.Add($"{nome}: esperado {esperado.ToString(inv)}, obtido {obtido.ToString("0.####", inv)}");
    }

    Checar("taxa_efetiva_am", caso.TaxaEfetivaAm, r.Calculo.TaxaEfetivaAm, 0.002);
    // A última parcela do contrato difere em centavos; o gabarito usa a planilha completa. Tolerância relativa de 0,2%.
    Checar("cet_real_aa", caso.CetRealAa, r.Calculo.CetRealAa, Math.Max(0.2, caso.CetRealAa * 0.002));
    if (r.Mercado is { } m)
    {
        Checar("multiplo", caso.MultiploDaMedia, m.MultiploDaMedia, 0.011);
        Checar("pago_acima_total", caso.PagoAcimaTotal, m.PagoAcimaDaMediaTotalPrevisto, 1.0);
        Checar("pago_acima_ate_ref", caso.PagoAcimaAteRef, m.PagoAcimaDaMediaAteRef, 1.0);
    }
    else problemas.Add("sem referência de mercado para o mês");

    var obtidos = r.Sinais.Select(s => s.Codigo).ToHashSet();
    foreach (var cod in caso.SinaisEsperados.Union(obtidos))
    {
        var e = caso.SinaisEsperados.Contains(cod);
        var o = obtidos.Contains(cod);
        var atual = porCodigo.GetValueOrDefault(cod);
        if (e && o) { vp++; atual.Vp++; }
        else if (o) { fp++; atual.Fp++; problemas.Add($"falso positivo: {cod}"); }
        else { fn++; atual.Fn++; problemas.Add($"faltou: {cod}"); }
        porCodigo[cod] = atual;
    }

    if (problemas.Count > 0) falhas++;
    linhas.Add($"| {caso.Id} | {r.Calculo.TaxaEfetivaAm.ToString("F2", inv)}% | {r.Calculo.CetRealAa.ToString("F2", inv)}% | " +
               $"{r.Mercado?.MultiploDaMedia.ToString("F2", inv) ?? "-"} | {r.Mercado?.PagoAcimaDaMediaTotalPrevisto.ToString("F2", inv) ?? "-"} | " +
               $"{(obtidos.Count == 0 ? "limpo" : string.Join(", ", obtidos.Order()))} | {(problemas.Count == 0 ? "OK" : string.Join("; ", problemas))} |");
}

var precisao = vp + fp == 0 ? 1 : (double)vp / (vp + fp);
var recall = vp + fn == 0 ? 1 : (double)vp / (vp + fn);

var sb = new StringBuilder();
sb.AppendLine($"# Avaliação do motor — {casos.Count} contratos sintéticos");
sb.AppendLine();
if (pastaContratos is not null) sb.AppendLine($"- Entrada: contratos extraídos em `{pastaContratos}` ({casos.Count - naoExtraidos} extraídos, {naoExtraidos} não extraídos)");
sb.AppendLine($"- Contratos 100% corretos: **{casos.Count - falhas}/{casos.Count}**");
sb.AppendLine($"- Sinais: precisão **{precisao:P1}**, recall **{recall:P1}** (VP {vp}, FP {fp}, FN {fn})");
sb.AppendLine();
sb.AppendLine("| ID | Taxa efetiva a.m. | CET real a.a. | x média | R$ acima da média (total) | Sinais | Resultado |");
sb.AppendLine("|---|---|---|---|---|---|---|");
linhas.ForEach(l => sb.AppendLine(l));
sb.AppendLine();
sb.AppendLine("| Sinal | VP | FP | FN |");
sb.AppendLine("|---|---|---|---|");
foreach (var (cod, (a, b, c)) in porCodigo.OrderBy(kv => kv.Key)) sb.AppendLine($"| {cod} | {a} | {b} | {c} |");

Console.WriteLine(sb.ToString());
if (md is not null) File.WriteAllText(md, sb.ToString());
return falhas == 0 ? 0 : 1;

static string AcharPastaDados()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        var candidato = Path.Combine(dir.FullName, "dados", "sinteticos");
        if (Directory.Exists(candidato)) return candidato;
        dir = dir.Parent;
    }
    throw new DirectoryNotFoundException("Pasta dados/sinteticos não encontrada. Passe o caminho como argumento.");
}
