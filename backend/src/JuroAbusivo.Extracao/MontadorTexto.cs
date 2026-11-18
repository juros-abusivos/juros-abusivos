using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace JuroAbusivo.Extracao;

/// <summary>Uma palavra com sua caixa, em coordenadas PDF (origem no canto inferior esquerdo, em pontos).</summary>
public sealed record PalavraPdf(string Texto, double X0, double X1, double Y0, double Y1)
{
    public double Altura => Math.Max(0.1, Y1 - Y0);
    public double CentroY => (Y0 + Y1) / 2;
}

public sealed record PaginaPdf(int Numero, double Largura, double Altura, IReadOnlyList<PalavraPdf> Palavras);

public sealed record OpcoesTexto
{
    /// <summary>Remove linhas repetidas no topo/rodapé da maioria das páginas (aviso, "Página X de Y").</summary>
    public bool RemoverCabecalhoRodape { get; init; } = true;

    /// <summary>Separa colunas de tabela com " | " quando o espaço entre palavras é grande.</summary>
    public bool SepararColunas { get; init; } = true;

    /// <summary>Junta ao rótulo (ou ao valor) a continuação que quebrou para a linha de baixo.</summary>
    public bool JuntarContinuacoes { get; init; } = true;

    /// <summary>
    /// Encurta sequências longas de linhas numéricas (planilha de evolução do saldo devedor).
    /// Elas não têm nenhum campo que a extração precise e são metade do texto: custam contexto e tempo do LLM.
    /// </summary>
    public bool EncurtarTabelasNumericas { get; init; } = true;
    public int LinhasNumericasParaEncurtar { get; init; } = 8;
    public int ManterInicio { get; init; } = 3;
    public int ManterFim { get; init; } = 1;

    /// <summary>Espaço horizontal, em múltiplos da altura da fonte, a partir do qual duas palavras estão em colunas diferentes.</summary>
    public double FatorColuna { get; init; } = 1.6;
}

/// <summary>
/// Transforma palavras posicionadas em texto que um LLM lê bem:
/// uma linha por linha visual, colunas separadas por " | ", rótulos de tabela inteiros na mesma linha do valor,
/// sem cabeçalho e rodapé repetidos e sem a planilha de evolução inteira.
/// Não depende do PdfPig: o adaptador só converte as palavras (ver <see cref="ExtratorTextoPdfPig"/>).
/// </summary>
public static class MontadorTexto
{
    private sealed class Segmento(double x0, double x1, string texto)
    {
        public double X0 { get; } = x0;
        public double X1 { get; set; } = x1;
        public string Texto { get; set; } = texto;
    }

    private sealed class Linha(double topo, double base_, double altura, List<Segmento> segmentos)
    {
        public double Topo { get; } = topo;
        public double Base { get; set; } = base_;
        public double Altura { get; } = altura;
        public List<Segmento> Segmentos { get; } = segmentos;
        public string Texto(bool separar) => string.Join(separar ? " | " : " ", Segmentos.Select(s => s.Texto));
    }

    public static string Montar(IReadOnlyList<PaginaPdf> paginas, OpcoesTexto? opcoes = null)
    {
        var o = opcoes ?? new OpcoesTexto();
        var linhasPorPagina = paginas.Select(p => (Pagina: p, Linhas: AgruparLinhas(p, o))).ToList();

        var repetidas = o.RemoverCabecalhoRodape ? LinhasRepetidas(linhasPorPagina, o) : [];

        // Linhas de todas as páginas numa lista só, com o marcador de página entre elas:
        // assim uma planilha que atravessa a quebra de página é encurtada de uma vez.
        var todas = new List<string>();
        foreach (var (pagina, linhas) in linhasPorPagina)
        {
            var textos = linhas
                .Where(l => !repetidas.Contains(Assinatura(l.Texto(o.SepararColunas))))
                .Select(l => Limpar(l.Texto(o.SepararColunas)))
                .Where(t => t.Length > 0)
                .ToList();
            if (textos.Count == 0) continue;
            todas.Add(MarcadorPagina(pagina.Numero));
            todas.AddRange(textos);
        }
        if (o.EncurtarTabelasNumericas) todas = Encurtar(todas, o);

        var sb = new StringBuilder();
        foreach (var t in todas) sb.AppendLine(t);
        return sb.ToString();
    }

    // ---------------------------------------------------------------- linhas e colunas

    private static List<Linha> AgruparLinhas(PaginaPdf p, OpcoesTexto o)
    {
        var palavras = p.Palavras.Where(w => !string.IsNullOrWhiteSpace(w.Texto)).ToList();
        if (palavras.Count == 0) return [];

        // 1. Agrupa por linha visual: palavras cujo centro vertical cai dentro da faixa da linha corrente.
        var brutas = new List<List<PalavraPdf>>();
        foreach (var w in palavras.OrderByDescending(w => w.CentroY).ThenBy(w => w.X0))
        {
            var alvo = brutas.LastOrDefault();
            if (alvo is not null)
            {
                var centro = alvo.Average(a => a.CentroY);
                var tol = Math.Max(1.5, 0.45 * alvo.Average(a => a.Altura));
                if (Math.Abs(w.CentroY - centro) <= tol) { alvo.Add(w); continue; }
            }
            brutas.Add([w]);
        }

        // 2. Dentro da linha, separa em segmentos (colunas) pelo espaço horizontal.
        //    Passo 1: espaço grande (FatorColuna × altura da fonte) separa colunas com folga.
        //    Passo 2: um x onde 3+ linhas da página começam uma coluna é borda de coluna; uma palavra que começa
        //    ali, depois de um espaço maior que o normal entre palavras, também abre segmento. Isso pega o rótulo
        //    que quase encosta no valor ("(Credi Já R$ 105,00").
        var ordenadasPorLinha = brutas.Select(g => g.OrderBy(w => w.X0).ToList()).ToList();
        var bordas = BordasDeColuna(ordenadasPorLinha, o);

        var linhas = new List<Linha>();
        foreach (var ordenadas in ordenadasPorLinha)
        {
            var altura = Mediana(ordenadas.Select(w => w.Altura));
            var segs = new List<Segmento>();
            foreach (var w in ordenadas)
            {
                var ultimo = segs.LastOrDefault();
                var espaco = ultimo is null ? double.MaxValue : w.X0 - ultimo.X1;
                var naBorda = bordas.Any(x => Math.Abs(x - w.X0) <= 1.5) && espaco >= 0.6 * altura;
                if (ultimo is not null && espaco < o.FatorColuna * altura && !naBorda)
                {
                    ultimo.Texto += " " + w.Texto;
                    ultimo.X1 = Math.Max(ultimo.X1, w.X1);
                }
                else segs.Add(new Segmento(w.X0, w.X1, w.Texto));
            }
            linhas.Add(new Linha(ordenadas.Max(w => w.Y1), ordenadas.Min(w => w.Y0), altura, segs));
        }

        return o.JuntarContinuacoes ? JuntarContinuacoes(linhas) : linhas;
    }

    /// <summary>Posições x em que 3 ou mais linhas da página começam uma coluna (depois de um espaço grande).</summary>
    private static List<double> BordasDeColuna(List<List<PalavraPdf>> linhas, OpcoesTexto o)
    {
        var inicios = new List<double>();
        foreach (var l in linhas)
        {
            var altura = Mediana(l.Select(w => w.Altura));
            for (var k = 1; k < l.Count; k++)
                if (l[k].X0 - l[k - 1].X1 >= o.FatorColuna * altura) inicios.Add(l[k].X0);
        }
        return inicios
            .GroupBy(x => Math.Round(x))
            .Where(g => g.Count() >= 3)
            .Select(g => g.Average())
            .ToList();
    }

    /// <summary>
    /// Numa tabela rótulo | valor, um rótulo longo quebra e a sobra cai na linha de baixo, sozinha, alinhada com
    /// o início do rótulo. Essa sobra volta para o rótulo (o mesmo vale para um valor que quebrou).
    /// Texto corrido não é afetado: lá a linha anterior tem um segmento só.
    /// </summary>
    private static List<Linha> JuntarContinuacoes(List<Linha> linhas)
    {
        var saida = new List<Linha>();
        foreach (var l in linhas)
        {
            var ant = saida.LastOrDefault();
            if (ant is not null && ant.Segmentos.Count >= 2 && l.Segmentos.Count == 1)
            {
                var s = l.Segmentos[0];
                var pertoVerticalmente = ant.Base - l.Topo < 0.9 * Math.Max(ant.Altura, l.Altura);
                var alvo = ant.Segmentos.FirstOrDefault(a => Math.Abs(a.X0 - s.X0) < 2.5);
                var proxima = alvo is null ? null : ant.Segmentos.SkipWhile(a => a != alvo).Skip(1).FirstOrDefault();
                var cabeNaColuna = alvo is not null && (proxima is null || s.X1 < proxima.X0);
                if (pertoVerticalmente && cabeNaColuna)
                {
                    alvo!.Texto += " " + s.Texto;
                    ant.Base = l.Base;
                    continue;
                }
            }
            saida.Add(l);
        }
        return saida;
    }

    // ---------------------------------------------------------------- cabeçalho e rodapé

    private static HashSet<string> LinhasRepetidas(List<(PaginaPdf Pagina, List<Linha> Linhas)> paginas, OpcoesTexto o)
    {
        if (paginas.Count < 2) return [];
        var contagem = new Dictionary<string, int>();
        foreach (var (pagina, linhas) in paginas)
        {
            var margem = 0.1 * pagina.Altura;
            var vistas = linhas
                .Where(l => l.Topo > pagina.Altura - margem || l.Base < margem)
                .Select(l => Assinatura(l.Texto(o.SepararColunas)))
                .ToHashSet();
            foreach (var v in vistas) contagem[v] = contagem.GetValueOrDefault(v) + 1;
        }
        var minimo = Math.Max(2, (int)Math.Ceiling(paginas.Count * 0.6));
        return contagem.Where(kv => kv.Value >= minimo).Select(kv => kv.Key).ToHashSet();
    }

    /// <summary>Texto da linha com dígitos trocados por #, para "Página 1 de 4" e "Página 2 de 4" serem a mesma linha.</summary>
    private static string Assinatura(string texto) => Regex.Replace(texto.Trim().ToLowerInvariant(), @"\d+", "#");

    // ---------------------------------------------------------------- planilhas numéricas

    private static string MarcadorPagina(int n) => $"--- página {n} ---";
    private static bool EhMarcador(string linha) => linha.StartsWith("--- página ", StringComparison.Ordinal);

    private static readonly Regex Numero = new(@"^(R\$)?-?[\d.]+(,\d+)?%?$|^\d{2}/\d{2}/\d{4}$", RegexOptions.Compiled);

    private static bool EhLinhaNumerica(string linha)
    {
        var tokens = linha.Split([' ', '|'], StringSplitOptions.RemoveEmptyEntries).Where(t => t != "R$").ToList();
        if (tokens.Count < 3) return false;
        return tokens.Count(t => Numero.IsMatch(t)) >= 0.8 * tokens.Count;
    }

    private static List<string> Encurtar(List<string> linhas, OpcoesTexto o)
    {
        var saida = new List<string>();
        var i = 0;
        while (i < linhas.Count)
        {
            if (!EhLinhaNumerica(linhas[i])) { saida.Add(linhas[i]); i++; continue; }

            // Sequência de linhas numéricas; marcadores de página no meio não interrompem.
            var indices = new List<int>();
            var j = i;
            while (j < linhas.Count && (EhLinhaNumerica(linhas[j]) || EhMarcador(linhas[j])))
            {
                if (!EhMarcador(linhas[j])) indices.Add(j);
                j++;
            }
            var fim = indices[^1] + 1; // marcadores depois da última linha numérica ficam para fora

            if (indices.Count >= o.LinhasNumericasParaEncurtar)
            {
                var mantidasInicio = indices.Take(o.ManterInicio).ToHashSet();
                var mantidasFim = indices.TakeLast(o.ManterFim).ToHashSet();
                var omitidas = indices.Count - mantidasInicio.Count - mantidasFim.Count;
                var avisou = false;
                for (var k = i; k < fim; k++)
                {
                    if (mantidasInicio.Contains(k) || mantidasFim.Contains(k)) saida.Add(linhas[k]);
                    else if (!avisou && !EhMarcador(linhas[k]))
                    {
                        saida.Add($"[... {omitidas} linhas da tabela omitidas ...]");
                        avisou = true;
                    }
                }
            }
            else
            {
                for (var k = i; k < fim; k++) saida.Add(linhas[k]);
            }
            i = fim;
        }
        return saida;
    }

    // ---------------------------------------------------------------- utilidades

    private static string Limpar(string s)
    {
        s = s.Normalize(NormalizationForm.FormC)
            .Replace(' ', ' ')
            .Replace("ﬁ", "fi").Replace("ﬂ", "fl");
        return Regex.Replace(s, @"[ \t]{2,}", " ").Trim();
    }

    private static double Mediana(IEnumerable<double> v)
    {
        var a = v.Order().ToArray();
        return a.Length == 0 ? 0 : a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
    }

    /// <summary>Estimativa grosseira de tokens (≈ 3,5 caracteres por token em português), para avisar sobre o contexto do modelo.</summary>
    public static int EstimarTokens(string texto) => (int)Math.Ceiling(texto.Length / 3.5);

    internal static string Invariante(double d) => d.ToString(CultureInfo.InvariantCulture);
}
