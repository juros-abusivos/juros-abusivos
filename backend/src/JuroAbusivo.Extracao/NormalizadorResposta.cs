using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using JuroAbusivo.Core;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Extracao;

public sealed record RespostaNormalizada(ContratoExtraido? Contrato, IReadOnlyList<string> Avisos, string? Erro);

/// <summary>
/// Converte a resposta do LLM em <see cref="ContratoExtraido"/> tolerando o que modelos pequenos costumam fazer:
/// cercas de markdown, texto antes do JSON, "R$ 1.234,56" e "3,89% a.m." como texto, datas dd/mm/aaaa,
/// modalidade por extenso, tarifas com outros nomes, "sim"/"não" no lugar de booleanos.
/// Nunca inventa valor: o que não dá para converter vira null e entra nos avisos.
/// </summary>
public static class NormalizadorResposta
{
    private static readonly string[] Dinheiro =
        ["valor_parcela", "valor_liberado", "valor_total_financiado", "iof"];
    private static readonly string[] Percentuais =
        ["taxa_juros_am_declarada", "taxa_juros_aa_declarada", "cet_am_declarado", "cet_aa_declarado"];
    private static readonly string[] Obrigatorios =
        ["instituicao", "modalidade", "data_emissao", "primeiro_vencimento", "numero_parcelas", "valor_parcela", "valor_liberado", "valor_total_financiado"];

    public static RespostaNormalizada Normalizar(string resposta)
    {
        var avisos = new List<string>();
        var bruto = RecortarJson(resposta);
        if (bruto is null) return new(null, avisos, "A resposta do LLM não contém um objeto JSON.");

        JsonObject o;
        try
        {
            o = JsonNode.Parse(bruto, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })?.AsObject()
                ?? throw new JsonException("vazio");
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return new(null, avisos, $"JSON inválido na resposta do LLM: {e.Message}");
        }

        // instituição
        if (o["instituicao"] is JsonValue nomeSolto) o["instituicao"] = new JsonObject { ["nome"] = nomeSolto.ToString() };

        // modalidade
        if (o["modalidade"] is JsonValue m)
        {
            var mod = Modalidade(m.ToString());
            if (mod is null) avisos.Add($"Modalidade não reconhecida: \"{m}\". Escolha na tela de conferência.");
            o["modalidade"] = mod;
        }

        // números
        foreach (var k in Dinheiro.Concat(Percentuais)) o[k] = NumeroOuNull(o[k], k, avisos);
        o["numero_parcelas"] = NumeroOuNull(o["numero_parcelas"], "numero_parcelas", avisos) is { } n
            ? JsonValue.Create((int)Math.Round(n.GetValue<double>())) : null;

        // datas
        foreach (var k in new[] { "data_emissao", "primeiro_vencimento" }) o[k] = DataOuNull(o[k], k, avisos);

        // tarifas
        var tarifas = new JsonObject();
        if (o["tarifas"] is JsonObject t)
            foreach (var (chave, valor) in t)
                if (NumeroOuNull(valor, $"tarifas.{chave}", avisos) is { } v && v.GetValue<double>() > 0)
                    tarifas[ChaveTarifa(chave)] = v.GetValue<double>() + (tarifas[ChaveTarifa(chave)]?.GetValue<double>() ?? 0);
        o["tarifas"] = tarifas;

        // seguro
        if (o["seguro"] is JsonObject s)
        {
            s["premio"] = NumeroOuNull(s["premio"], "seguro.premio", avisos) ?? JsonValue.Create(0.0);
            var premio = s["premio"]!.GetValue<double>();
            s["optou"] = Booleano(s["optou"]) ?? premio > 0;
            if (Booleano(s["termo_apartado"]) is { } apartado) s["termo_apartado"] = apartado;
            else
            {
                // Sem informação, não acusa venda casada: o usuário confirma na tela.
                s["termo_apartado"] = true;
                if (premio > 0) avisos.Add("Não foi possível saber se o seguro veio em termo separado. Confira na tela.");
            }
            if (premio == 0 && s["optou"]!.GetValue<bool>() == false && s["seguradora"] is null) o["seguro"] = null;
        }
        else if (o["seguro"] is not null) o["seguro"] = null;

        o["capitalizacao_mensal_pactuada"] = Booleano(o["capitalizacao_mensal_pactuada"]);

        // veículo
        if (o["veiculo"] is JsonObject ve)
        {
            ve["zero_km"] = Booleano(ve["zero_km"]) ?? false;
            if (ve["laudo_avaliacao"] is JsonValue l && Regex.IsMatch(l.ToString(), @"^\s*[—–\-]*\s*$|^(n[ãa]o|nenhum|sem)", RegexOptions.IgnoreCase))
                ve["laudo_avaliacao"] = null;
        }
        else if (o["veiculo"] is not null) o["veiculo"] = null;

        // cliente
        if (o["cliente"] is not JsonObject) o["cliente"] = new JsonObject();
        var cli = (JsonObject)o["cliente"]!;
        cli["renda_mensal"] = NumeroOuNull(cli["renda_mensal"], "cliente.renda_mensal", avisos);
        cli["parcelas_consignadas_existentes"] = NumeroOuNull(cli["parcelas_consignadas_existentes"], "cliente.parcelas_consignadas_existentes", avisos);
        cli["cliente_desde"] = DataOuNull(cli["cliente_desde"], "cliente.cliente_desde", avisos, primeiroDoMes: true);

        ValidarSaida(o, avisos);

        var faltando = Obrigatorios.Where(k => o[k] is null).ToList();
        if (faltando.Count > 0)
            return new(null, avisos, $"O LLM não encontrou campos obrigatórios: {string.Join(", ", faltando)}.");

        try
        {
            return new(o.Deserialize<ContratoExtraido>(Json.Opcoes), avisos, null);
        }
        catch (JsonException e)
        {
            return new(null, avisos, $"JSON com formato inesperado: {e.Message}");
        }
    }

    /// <summary>
    /// Segurança da saída (ver <see cref="Seguranca"/>): o que o modelo devolve é tratado como não confiável.
    /// Texto livre é limpo e limitado (vai para a tela e para os documentos enviados ao banco), o CNPJ precisa
    /// ser válido, números fora de faixa plausível viram null e só as chaves conhecidas seguem adiante.
    /// </summary>
    internal static void ValidarSaida(JsonObject o, List<string> avisos)
    {
        string? Texto(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n?.ToString();
        void Num(JsonObject alvo, string k, double min, double max, string campo)
        {
            var v = alvo[k] is JsonValue jv && jv.TryGetValue<double>(out var d) ? d : (double?)null;
            alvo[k] = Seguranca.Faixa(v, min, max, campo, avisos) is { } ok ? JsonValue.Create(ok) : null;
        }

        // Só as chaves do formato pedido; o resto (inclusive a marca documento_com_instrucoes) fica para trás.
        foreach (var k in o.Select(p => p.Key).Where(k => !ChavesConhecidas.Contains(k)).ToList()) o.Remove(k);

        if (o["instituicao"] is JsonObject inst)
        {
            // Nome descartado vira vazio (não null): o resto do contrato continua legível e o usuário preenche na tela.
            var nome = Seguranca.LimparTexto(Texto(inst["nome"]), 120, "instituicao.nome", avisos) ?? "";
            o["instituicao"] = new JsonObject { ["nome"] = nome, ["cnpj"] = Seguranca.Cnpj(Texto(inst["cnpj"]), avisos) };
        }
        else o["instituicao"] = null;

        foreach (var k in Dinheiro) Num(o, k, 0, 50_000_000, k);
        Num(o, "taxa_juros_am_declarada", 0, 100, "taxa_juros_am_declarada");
        Num(o, "cet_am_declarado", 0, 100, "cet_am_declarado");
        Num(o, "taxa_juros_aa_declarada", 0, 100_000, "taxa_juros_aa_declarada");
        Num(o, "cet_aa_declarado", 0, 100_000, "cet_aa_declarado");
        if (o["numero_parcelas"] is JsonValue np && np.TryGetValue<int>(out var parcelas) && parcelas is < 1 or > 600)
        {
            avisos.Add($"O número de parcelas lido ({parcelas}) está fora do esperado e foi descartado. Confira na tela.");
            o["numero_parcelas"] = null;
        }

        // Tarifas: chaves curtas e no máximo 15 itens; valores plausíveis.
        if (o["tarifas"] is JsonObject tarifas)
        {
            var limpas = new JsonObject();
            foreach (var (chave, valor) in tarifas.Take(15))
            {
                var c = Regex.Replace(chave, @"[^a-z0-9_]", "");
                if (c.Length is 0 or > 40 || Seguranca.EhInstrucao(chave.Replace('_', ' ')))
                {
                    avisos.Add("Uma das tarifas lidas tem um nome que não parece de contrato e foi descartada. Confira na tela.");
                    continue;
                }
                if (Seguranca.Faixa(valor?.GetValue<double>(), 0, 1_000_000, $"tarifas.{c}", avisos) is { } v) limpas[c] = v;
            }
            if (tarifas.Count > 15) avisos.Add("O contrato lido tem tarifas demais; só as 15 primeiras foram consideradas. Confira na tela.");
            o["tarifas"] = limpas;
        }

        if (o["seguro"] is JsonObject s)
        {
            s["seguradora"] = Seguranca.LimparTexto(Texto(s["seguradora"]), 120, "seguro.seguradora", avisos);
            Num(s, "premio", 0, 10_000_000, "seguro.premio");
            s["premio"] ??= JsonValue.Create(0.0);
        }

        if (o["veiculo"] is JsonObject ve)
        {
            ve["descricao"] = Seguranca.LimparTexto(Texto(ve["descricao"]), 160, "veiculo.descricao", avisos);
            ve["laudo_avaliacao"] = Seguranca.LimparTexto(Texto(ve["laudo_avaliacao"]), 40, "veiculo.laudo_avaliacao", avisos);
        }

        if (o["cliente"] is JsonObject cli)
        {
            Num(cli, "renda_mensal", 0, 10_000_000, "cliente.renda_mensal");
            Num(cli, "parcelas_consignadas_existentes", 0, 10_000_000, "cliente.parcelas_consignadas_existentes");
        }
    }

    private static readonly HashSet<string> ChavesConhecidas =
    [
        "instituicao", "modalidade", "data_emissao", "primeiro_vencimento", "numero_parcelas", "valor_parcela",
        "valor_liberado", "valor_total_financiado", "iof", "tarifas", "seguro", "taxa_juros_am_declarada",
        "taxa_juros_aa_declarada", "cet_am_declarado", "cet_aa_declarado", "capitalizacao_mensal_pactuada",
        "veiculo", "cliente",
    ];

    // ---------------------------------------------------------------- partes

    /// <summary>Do primeiro "{" ao último "}": descarta cercas de markdown e texto em volta.</summary>
    public static string? RecortarJson(string s)
    {
        var a = s.IndexOf('{');
        var b = s.LastIndexOf('}');
        return a >= 0 && b > a ? s[a..(b + 1)] : null;
    }

    /// <summary>Número a partir de 1234.56, "1.234,56", "R$ 1.234,56", "3,89%", "3,89% a.m.".</summary>
    public static double? Numero(string texto)
    {
        var t = texto.Trim();
        if (t.Length == 0) return null;
        var m = Regex.Match(t, @"-?\d[\d.,]*");
        if (!m.Success) return null;
        var s = m.Value.TrimEnd('.', ',');
        if (s.Contains(',')) s = s.Replace(".", "").Replace(',', '.'); // pt-BR: ponto de milhar, vírgula decimal
        else if (Regex.IsMatch(s, @"^\d{1,3}(\.\d{3})+$")) s = s.Replace(".", ""); // "1.234" sem centavos
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    internal static JsonNode? NumeroOuNull(JsonNode? no, string campo, List<string> avisos)
    {
        if (no is null) return null;
        if (no is JsonValue v && v.TryGetValue<double>(out var d)) return JsonValue.Create(d);
        if (no is JsonValue s && s.TryGetValue<string>(out var texto))
        {
            if (Numero(texto) is { } n) return JsonValue.Create(n);
            if (!string.IsNullOrWhiteSpace(texto) && !Regex.IsMatch(texto, @"^\s*(null|n/?a|—|-)\s*$", RegexOptions.IgnoreCase))
                avisos.Add($"Valor não numérico em {campo}: \"{texto}\".");
            return null;
        }
        avisos.Add($"Valor não numérico em {campo}.");
        return null;
    }

    /// <summary>Data ISO a partir de AAAA-MM-DD, DD/MM/AAAA, MM/AAAA ou AAAA-MM.</summary>
    public static string? Data(string texto, bool primeiroDoMes = false)
    {
        var t = texto.Trim();
        Match m;
        if ((m = Regex.Match(t, @"^(\d{4})-(\d{2})-(\d{2})")).Success) return Montar(m.Groups[1].Value, m.Groups[2].Value, primeiroDoMes ? "01" : m.Groups[3].Value);
        if ((m = Regex.Match(t, @"^(\d{1,2})/(\d{1,2})/(\d{4})$")).Success) return Montar(m.Groups[3].Value, m.Groups[2].Value, primeiroDoMes ? "01" : m.Groups[1].Value);
        if ((m = Regex.Match(t, @"^(\d{1,2})/(\d{4})$")).Success) return Montar(m.Groups[2].Value, m.Groups[1].Value, "01");
        if ((m = Regex.Match(t, @"^(\d{4})-(\d{2})$")).Success) return Montar(m.Groups[1].Value, m.Groups[2].Value, "01");
        return null;

        static string? Montar(string a, string mes, string d) =>
            DateOnly.TryParseExact($"{a}-{mes.PadLeft(2, '0')}-{d.PadLeft(2, '0')}", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var r)
                ? r.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }

    internal static JsonNode? DataOuNull(JsonNode? no, string campo, List<string> avisos, bool primeiroDoMes = false)
    {
        if (no is not JsonValue v || !v.TryGetValue<string>(out var s) || string.IsNullOrWhiteSpace(s)) return null;
        if (Data(s, primeiroDoMes) is { } iso) return JsonValue.Create(iso);
        avisos.Add($"Data não reconhecida em {campo}: \"{s}\".");
        return null;
    }

    internal static bool? Booleano(JsonNode? no)
    {
        if (no is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out var b)) return b;
        if (v.TryGetValue<string>(out var s))
        {
            s = s.Trim().ToLowerInvariant();
            if (s is "true" or "sim" or "s" or "yes" or "x") return true;
            if (s is "false" or "não" or "nao" or "n" or "no") return false;
        }
        return null;
    }

    /// <summary>Modalidade em snake_case a partir do código ou de uma descrição ("Financiamento de veículo – CDC").</summary>
    public static string? Modalidade(string texto)
    {
        var t = texto.Trim().ToLowerInvariant();
        var codigos = Enum.GetNames<Modalidade>().Select(SnakeCase).ToHashSet();
        if (codigos.Contains(t)) return t;
        if (t.Contains("veículo") || t.Contains("veiculo") || t.Contains("cdc")) return "aquisicao_veiculos";
        if (t.Contains("inss") || t.Contains("previdenci") || t.Contains("benefício")) return "consignado_inss";
        if (t.Contains("clt") || t.Contains("trabalhador") || t.Contains("privado")) return "consignado_clt";
        if (t.Contains("servidor") || t.Contains("público") || t.Contains("publico")) return "consignado_servidor_publico";
        if (t.Contains("rotativo")) return "cartao_rotativo";
        if (t.Contains("fatura")) return "cartao_parcelado";
        if (t.Contains("cheque")) return "cheque_especial";
        if (t.Contains("pessoal") || t.Contains("empréstimo") || t.Contains("emprestimo")) return "credito_pessoal_nao_consignado";
        return null;
    }

    /// <summary>"Tarifa de avaliação do bem" → "avaliacao"; nomes desconhecidos viram snake_case sem acento.</summary>
    public static string ChaveTarifa(string chave)
    {
        var k = SemAcento(chave.ToLowerInvariant());
        if (k.Contains("cadastro")) return TiposTarifa.Cadastro;
        if (k.Contains("avalia")) return TiposTarifa.Avaliacao;
        if (k.Contains("registro") || k.Contains("gravame")) return TiposTarifa.Registro;
        if (k.Contains("capitaliza")) return TiposTarifa.TituloCapitalizacao;
        if (k.Contains("assist")) return TiposTarifa.Assistencia;
        return Regex.Replace(k, @"[^a-z0-9]+", "_").Trim('_');
    }

    private static string SnakeCase(string pascal) => Regex.Replace(pascal, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();

    // Mapa explícito: com InvariantGlobalization (configuração do projeto), Normalize(FormD) não decompõe acentos.
    private const string ComAcento = "áàâãäéèêëíìîïóòôõöúùûüçñ";
    private const string SemAcentoMapa = "aaaaaeeeeiiiiooooouuuucn";

    private static string SemAcento(string s) =>
        new(s.Select(c => ComAcento.IndexOf(c) is var i and >= 0 ? SemAcentoMapa[i] : c).ToArray());
}
