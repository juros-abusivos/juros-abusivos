using System.Text;
using System.Text.RegularExpressions;

namespace JuroAbusivo.Extracao;

/// <summary>Texto sem os dados pessoais e quantos trechos de cada tipo foram trocados (chave: o tipo, como "CPF").</summary>
public sealed record TextoAnonimizado(string Texto, IReadOnlyDictionary<string, int> Contagem)
{
    public int Total => Contagem.Values.Sum();
}

/// <summary>
/// Minimização (LGPD, art. 6º, III): tira do texto do PDF os dados pessoais que a extração não usa, antes de ele ir
/// ao LLM. Roda depois de <see cref="Seguranca.Higienizar"/> e não vale para o PDF escaneado, que vai como imagem.
/// Três passos, em ordem:
///  1. Por rótulo (o <see cref="MontadorTexto"/> separa as colunas com " | "; também vale "Rótulo: valor" numa
///     coluna): o valor da coluna seguinte vira um marcador, e o rótulo fica, para o modelo entender a estrutura.
///     Rótulos que às vezes trazem empresa ("Nome", "Cliente", "Emitente"...) só são mascarados quando o valor parece
///     nome de pessoa. Valor com "R$" ou "%" nunca é mascarado por rótulo.
///  2. O nome achado no passo 1 é trocado no texto inteiro (linha de assinatura, termo do seguro).
///  3. Por padrão, em qualquer linha: e-mail, CPF, cartão, telefone, CEP, IP da assinatura, agência e conta.
/// Fica tudo o que a extração usa: banco e CNPJ, seguradora, valores, taxas, datas, renda, "cliente desde", veículo.
/// Rótulo ou formato não previsto passa: é redução de exposição, não garantia de anonimato.
/// </summary>
public static class Anonimizador
{
    public const string Nome = "NOME";
    public const string Cpf = "CPF";
    public const string Rg = "RG";
    public const string Nascimento = "NASCIMENTO";
    public const string Endereco = "ENDERECO";
    public const string Cep = "CEP";
    public const string Telefone = "TELEFONE";
    public const string Email = "EMAIL";
    public const string Conta = "CONTA";
    public const string Cartao = "CARTAO";
    public const string Ip = "IP";
    public const string Outro = "DADO PESSOAL";

    /// <summary>O que entra no texto no lugar do dado: "[CPF]", "[NOME]"...</summary>
    public static string Marcador(string tipo) => $"[{tipo}]";

    private const RegexOptions Opcoes = RegexOptions.CultureInvariant | RegexOptions.Compiled;
    private static readonly TimeSpan Limite = TimeSpan.FromMilliseconds(250);

    // Rótulos (minúsculos, sem acento, sem a numeração "11. ") e o tipo do valor que vem depois deles.
    private static readonly Dictionary<string, string> Rotulos = new(StringComparer.Ordinal)
    {
        ["nome"] = Nome, ["nome completo"] = Nome, ["nome do cliente"] = Nome, ["nome do emitente"] = Nome,
        ["nome do titular"] = Nome, ["nome do devedor"] = Nome, ["nome da mae"] = Nome, ["nome do pai"] = Nome,
        ["cliente"] = Nome, ["emitente"] = Nome, ["devedor"] = Nome, ["titular"] = Nome, ["avalista"] = Nome,
        ["proponente"] = Nome, ["tomador"] = Nome,
        ["cpf"] = Cpf, ["cpf/mf"] = Cpf,
        ["rg"] = Rg, ["identidade"] = Rg, ["carteira de identidade"] = Rg, ["documento de identidade"] = Rg,
        ["data de nascimento"] = Nascimento, ["nascimento"] = Nascimento,
        ["endereco"] = Endereco, ["endereco residencial"] = Endereco, ["endereco completo"] = Endereco,
        ["residencia"] = Endereco, ["domicilio"] = Endereco, ["logradouro"] = Endereco, ["bairro"] = Endereco,
        ["cep"] = Cep,
        ["telefone"] = Telefone, ["telefones"] = Telefone, ["celular"] = Telefone, ["telefone celular"] = Telefone,
        ["fone"] = Telefone, ["whatsapp"] = Telefone,
        ["e-mail"] = Email, ["email"] = Email,
        ["agencia"] = Conta, ["conta"] = Conta, ["conta corrente"] = Conta, ["conta poupanca"] = Conta,
        ["agencia / conta"] = Conta, ["agencia e conta"] = Conta, ["dados bancarios"] = Conta,
        ["cartao"] = Cartao, ["numero do cartao"] = Cartao,
        ["estado civil"] = Outro, ["profissao"] = Outro, ["ocupacao"] = Outro, ["naturalidade"] = Outro,
        ["matricula"] = Outro, ["numero do beneficio (nb)"] = Outro, ["numero do beneficio"] = Outro, ["nb"] = Outro,
        ["especie"] = Outro, ["especie do beneficio"] = Outro,
        ["empregador"] = Outro, ["empregador / orgao consignante"] = Outro,
        ["placa"] = Outro, ["chassi"] = Outro, ["renavam"] = Outro, ["placa / chassi"] = Outro,
        ["placa / chassi / renavam"] = Outro, ["pis"] = Outro, ["pis/pasep"] = Outro, ["nit"] = Outro,
    };

    private static readonly Regex Numeracao = new(@"^\d{1,3}(?:[.)-]\s*|\s+)", Opcoes, Limite);
    private static readonly Regex RotuloComDoisPontos = new(@"^(?<rotulo>[^:]{2,40}?)\s*:\s*(?<valor>\S.*)$", Opcoes, Limite);
    private static readonly Regex DinheiroOuPercentual = new(@"R\$|%", Opcoes, Limite);
    private static readonly Regex Empresa = new(
        @"\b(?:Ltda|EIRELI|EPP|Banco|Bank|Seguros?|Seguradora|Cooperativa|Financeira|Financiamentos?|Cr[ée]dito|" +
        @"Previd[êe]ncia|Participa[çc][õo]es|Fundo|Caixa|Sociedade|Institui[çc][ãa]o|Corretora|Promotora|" +
        @"Capitaliza[çc][ãa]o|Investimentos?|Administradora|Cons[óo]rcio|Associa[çc][ãa]o|Prefeitura|Governo|" +
        @"Minist[ée]rio|Secretaria|Tribunal|Instituto|INSS)\b|\bS\.\s?A\b|\bS/A\b",
        Opcoes | RegexOptions.IgnoreCase, Limite);

    // Fronteira: o dado não pode ser pedaço de um número maior, de um código (CCB, hash) ou de um valor ("1.234,56").
    private const string Antes = @"(?<![\w./-])";
    private const string Depois = @"(?![\w/-]|[.,]\d)";

    private static readonly (string Tipo, Regex Re)[] Padroes =
    [
        (Email, new(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+", Opcoes, Limite)),
        (Cpf, new(Antes + @"\d{3}\.\d{3}\.\d{3}-\s?\d{2}" + Depois, Opcoes, Limite)),
        // CPF sem pontuação só logo depois da palavra CPF: 11 dígitos soltos podem ser RENAVAM, NB ou outro código.
        (Cpf, new(@"(?<=\bCPF(?:/MF)?\b\W{0,5}(?:n[º°o.]\W{0,3})?)\d{11}(?!\d)", Opcoes | RegexOptions.IgnoreCase, Limite)),
        (Cartao, new(@"(?<![\w*•])(?:\d{4}|[*xX•]{4})(?:[ .-]?(?:\d{4}|[*xX•]{4})){2}[ .-]?\d{4}(?!\w)", Opcoes, Limite)),
        // Telefone só com hífen no número: "(11) 98765-4321", "11 98765-4321", "3456-7890". "0800 000 1010" (SAC do banco)
        // fica, e "2025-2026" (par de anos) também.
        (Telefone, new(Antes + @"(?:\(\d{2}\)\s?|\d{2}\s)?(?!(?:19|20)\d{2}-\s?(?:19|20)\d{2}(?!\d))9?\d{4}-\s?\d{4}" + Depois, Opcoes, Limite)),
        // O PdfPig às vezes separa o CEP: "81556- 878".
        (Cep, new(Antes + @"\d{2}\.?\d{3}-\s?\d{3}" + Depois, Opcoes, Limite)),
        (Ip, new(@"(?<=\bIP\b:?\s{0,2})\d{1,3}(?:\.\d{1,3}){3}(?![\d.])", Opcoes, Limite)),
        (Conta, new(@"(?<=\b(?:Ag[êe]ncia|Ag\.)\s{0,2}(?:n[º°o.]\s{0,2})?:?\s{0,2})(?>\d{1,5})(?:-\s?[\dxX])?(?!\d|[.,]\d)",
            Opcoes | RegexOptions.IgnoreCase, Limite)),
        (Conta, new(@"(?<=\b(?:Conta(?:\s+corrente|\s+poupan[çc]a)?|C/C)\s{0,2}(?:n[º°o.]\s{0,2})?:?\s{0,2})(?>\d[\d.]*)(?:-\s?[\dxX])?(?!\d|[.,]\d)",
            Opcoes | RegexOptions.IgnoreCase, Limite)),
    ];

    /// <summary>
    /// Troca os dados pessoais por marcadores. Se uma expressão estourar o tempo (texto patológico), lança
    /// <see cref="InvalidOperationException"/>: o texto não pode seguir para o LLM sem a anonimização.
    /// </summary>
    public static TextoAnonimizado Anonimizar(string texto)
    {
        var contagem = new Dictionary<string, int>(StringComparer.Ordinal);
        void Contar(string tipo, int n = 1) => contagem[tipo] = contagem.GetValueOrDefault(tipo) + n;

        try
        {
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var linhas = texto.Split('\n');
            for (var i = 0; i < linhas.Length; i++)
                linhas[i] = PorRotulo(linhas[i], nomes, Contar);
            var t = string.Join('\n', linhas);

            foreach (var nome in nomes.OrderByDescending(n => n.Length))
            {
                var re = new Regex(@"(?<!\w)" + string.Join(@"\s+", nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape)) + @"(?!\w)",
                    RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
                var n = 0;
                t = re.Replace(t, _ => { n++; return Marcador(Nome); });
                if (n > 0) Contar(Nome, n);
            }

            linhas = t.Split('\n');
            for (var i = 0; i < linhas.Length; i++)
                foreach (var (tipo, re) in Padroes)
                {
                    var n = 0;
                    linhas[i] = re.Replace(linhas[i], _ => { n++; return Marcador(tipo); });
                    if (n > 0) Contar(tipo, n);
                }

            return new TextoAnonimizado(string.Join('\n', linhas), contagem);
        }
        catch (RegexMatchTimeoutException e)
        {
            throw new InvalidOperationException("Não foi possível retirar os dados pessoais do texto a tempo; o texto não foi enviado.", e);
        }
    }

    private static string PorRotulo(string linha, HashSet<string> nomes, Action<string, int> contar)
    {
        var cel = linha.Split(" | ");
        var mudou = false;

        // "Rótulo | valor": o valor é a coluna seguinte.
        for (var k = 0; k + 1 < cel.Length; k++)
        {
            var rotulo = Normalizar(cel[k]);
            if (!Rotulos.TryGetValue(rotulo, out var tipo)) continue;
            var valor = cel[k + 1].Trim();
            if (Rotulos.ContainsKey(Normalizar(valor))) continue; // cabeçalho de tabela: "Nome | CPF | RG"
            if (!Mascaravel(rotulo, tipo, valor, nomes)) continue;
            cel[k + 1] = Marcador(tipo);
            contar(tipo, 1);
            mudou = true;
            k++;
        }

        // "Rótulo: valor" dentro de uma coluna.
        for (var k = 0; k < cel.Length; k++)
        {
            var m = RotuloComDoisPontos.Match(cel[k]);
            if (!m.Success) continue;
            var rotulo = Normalizar(m.Groups["rotulo"].Value);
            if (!Rotulos.TryGetValue(rotulo, out var tipo) || !Mascaravel(rotulo, tipo, m.Groups["valor"].Value.Trim(), nomes)) continue;
            cel[k] = cel[k][..m.Groups["valor"].Index] + Marcador(tipo);
            contar(tipo, 1);
            mudou = true;
        }

        return mudou ? string.Join(" | ", cel) : linha;
    }

    // "Espécie" também pode ser a espécie do título ("Cédula de Crédito Bancário"): só a do benefício do INSS é dado pessoal.
    private static readonly Regex EspecieDeBeneficio = new(@"^\d{2}\b|aposentad|pens[ãa]o|aux[íi]lio|benef[íi]cio|amparo|invalidez",
        Opcoes | RegexOptions.IgnoreCase, Limite);

    private static bool Mascaravel(string rotulo, string tipo, string valor, HashSet<string> nomes)
    {
        if (valor.Length == 0 || valor.StartsWith('[') || DinheiroOuPercentual.IsMatch(valor)) return false;
        if (rotulo == "especie" && !EspecieDeBeneficio.IsMatch(valor)) return false;
        if (tipo == Cartao && !valor.Any(char.IsAsciiDigit)) return false; // "Cartão | Gama Elo Mais" é o produto, não o número
        if (tipo != Nome) return true;
        if (!PareceNomeDePessoa(valor)) return false;
        nomes.Add(Regex.Replace(valor, @"\s+", " "));
        return true;
    }

    /// <summary>2 a 8 palavras, só letras (e ' . -), sem dígito e sem cara de empresa ("S.A.", "Ltda", "Banco", "Seguros"...).</summary>
    private static bool PareceNomeDePessoa(string v)
    {
        var palavras = v.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return palavras.Length is >= 2 and <= 8
               && v.Length <= 100
               && v.All(c => char.IsLetter(c) || c is ' ' or '\'' or '’' or '.' or '-')
               && !Empresa.IsMatch(v);
    }

    /// <summary>Minúsculo, sem acento, sem numeração inicial, sem ":" final e com espaços simples.</summary>
    private static string Normalizar(string rotulo)
    {
        var s = Numeracao.Replace(rotulo.Trim(), "").TrimEnd(':', ' ');
        var sb = new StringBuilder(s.Length);
        var espaco = false;
        foreach (var c in s.ToLowerInvariant())
        {
            if (char.IsWhiteSpace(c)) { espaco = true; continue; }
            if (espaco && sb.Length > 0) sb.Append(' ');
            espaco = false;
            // Tabela própria: com InvariantGlobalization, Normalize(FormD) não separa os acentos.
            sb.Append(c switch
            {
                'á' or 'à' or 'â' or 'ã' or 'ä' => 'a',
                'é' or 'è' or 'ê' or 'ë' => 'e',
                'í' or 'ì' or 'î' or 'ï' => 'i',
                'ó' or 'ò' or 'ô' or 'õ' or 'ö' => 'o',
                'ú' or 'ù' or 'û' or 'ü' => 'u',
                'ç' => 'c',
                _ => c,
            });
        }
        return sb.ToString();
    }
}
