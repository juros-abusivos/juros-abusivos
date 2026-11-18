// Avaliação do motor contra o gabarito dos contratos sintéticos.
// Uso: dotnet run --project tools/JuroAbusivo.Avaliacao -- [pasta-dados-sinteticos] [--md relatorio.md] [--contratos <pasta>]
// --contratos: em vez do contrato impresso do gabarito, analisa os contratos extraídos pelo LLM
// (a pasta contrato/ de uma rodada do JuroAbusivo.ExtracaoLote). Casos sem arquivo contam como "não extraído".
// Com --contratos, o relatório também traz a acurácia da extração campo a campo (tarefa 1-3).
// --so-extraidos: avalia só os casos com arquivo na pasta (para os 5 escaneados).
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
// --so-extraidos: com --contratos, avalia só os casos que têm arquivo (ex.: os 5 PDFs escaneados).
var soExtraidos = args.Contains("--so-extraidos");
var pasta = posicionais.FirstOrDefault() ?? AcharPastaDados();

var casos = Gabarito.CarregarPasta(Path.Combine(pasta, "gabarito"));
if (soExtraidos && pastaContratos is not null)
    casos = [.. casos.Where(c => File.Exists(Path.Combine(pastaContratos, c.Id + ".json")))];
var fonte = new FonteSemente(Path.Combine(pasta, "referencias_mercado.json"));
var analisador = new AnalisadorContrato(fonte);

var inv = CultureInfo.InvariantCulture;
var linhas = new List<string>();
var falhas = 0;
var (vp, fp, fn) = (0, 0, 0);
var porCodigo = new Dictionary<string, (int Vp, int Fp, int Fn)>();

var naoExtraidos = 0;
var comparacoes = new List<(string Id, ComparacaoCampo C)>();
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
        comparacoes.AddRange(ComparadorExtracao.Comparar(caso.Contrato, extraido).Select(c => (caso.Id, c)));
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
sb.AppendLine(pastaContratos is null
    ? $"# Avaliação do motor — {casos.Count} contratos sintéticos"
    : $"# Avaliação ponta a ponta (PDF → LLM → motor) — {casos.Count} contratos sintéticos");
sb.AppendLine();
if (pastaContratos is not null)
{
    sb.AppendLine($"- Entrada: contratos extraídos em `{pastaContratos}` ({casos.Count - naoExtraidos} extraídos, {naoExtraidos} não extraídos)");
    if (ModeloDaRodada(pastaContratos) is { } modelo) sb.AppendLine($"- Extração feita por: `{modelo}`");
}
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

if (pastaContratos is not null) EscreverExtracao(sb);

Console.WriteLine(sb.ToString());
if (md is not null) File.WriteAllText(md, sb.ToString());
return falhas == 0 ? 0 : 1;

void EscreverExtracao(StringBuilder sb)
{
    var aplicaveis = comparacoes.Where(x => x.C.Aplicavel).ToList();
    string Pct(int a, int n) => n == 0 ? "-" : ((double)a / n).ToString("P1", inv);
    int Ok(IEnumerable<(string Id, ComparacaoCampo C)> l) => l.Count(x => x.C.Correto);

    var extraidos = comparacoes.Select(x => x.Id).Distinct().ToList();
    var calculoPerfeito = extraidos.Count(id => aplicaveis.Where(x => x.Id == id && x.C.Grupo == GrupoCampo.Calculo).All(x => x.C.Correto));
    var nomesGrupo = new Dictionary<GrupoCampo, string>
    {
        [GrupoCampo.Calculo] = "Entram no cálculo",
        [GrupoCampo.Sinais] = "Decidem sinais",
        [GrupoCampo.Identificacao] = "Identificação",
    };

    sb.AppendLine();
    sb.AppendLine("## Extração campo a campo");
    sb.AppendLine();
    sb.AppendLine("Compara o que o LLM extraiu com o contrato impresso do gabarito. Um campo só conta quando o gabarito ou a extração têm valor.");
    sb.AppendLine();
    sb.AppendLine($"- Acurácia geral: **{Pct(Ok(aplicaveis), aplicaveis.Count)}** ({Ok(aplicaveis)}/{aplicaveis.Count} campos)");
    foreach (var (g, nome) in nomesGrupo)
    {
        var l = aplicaveis.Where(x => x.C.Grupo == g).ToList();
        sb.AppendLine($"- {nome}: **{Pct(Ok(l), l.Count)}** ({Ok(l)}/{l.Count})");
    }
    sb.AppendLine($"- Contratos com todos os campos de cálculo certos: **{calculoPerfeito}/{casos.Count}**");
    sb.AppendLine();
    sb.AppendLine("| Campo | Grupo | Certos | Acurácia | Contratos com erro |");
    sb.AppendLine("|---|---|---|---|---|");
    foreach (var grupoCampo in aplicaveis.GroupBy(x => x.C.Campo).OrderBy(gc => gc.First().C.Grupo))
    {
        var l = grupoCampo.ToList();
        var erros = l.Where(x => !x.C.Correto).Select(x => x.Id).ToList();
        sb.AppendLine($"| {grupoCampo.Key} | {nomesGrupo[l[0].C.Grupo]} | {Ok(l)}/{l.Count} | {Pct(Ok(l), l.Count)} | {(erros.Count == 0 ? "" : string.Join(", ", erros))} |");
    }

    var errados = aplicaveis.Where(x => !x.C.Correto).ToList();
    if (errados.Count == 0) return;
    sb.AppendLine();
    sb.AppendLine("| Contrato | Campo | Gabarito | Extraído |");
    sb.AppendLine("|---|---|---|---|");
    foreach (var (id, c) in errados.OrderBy(x => x.Id).ThenBy(x => x.C.Campo))
        sb.AppendLine($"| {id} | {c.Campo} | {c.Esperado.Replace("|", "/")} | {c.Obtido.Replace("|", "/")} |");
}

// A ExtracaoLote grava resumo.json ao lado de contrato/, com o modelo usado.
static string? ModeloDaRodada(string pastaContratos)
{
    try
    {
        var resumo = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pastaContratos).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))!, "resumo.json");
        return File.Exists(resumo) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(resumo))?["modelo"]?.GetValue<string>() : null;
    }
    catch (Exception) { return null; }
}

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
