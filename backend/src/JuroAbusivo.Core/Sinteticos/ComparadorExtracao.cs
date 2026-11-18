using System.Globalization;
using System.Text;
using JuroAbusivo.Core.Modelos;

namespace JuroAbusivo.Core.Sinteticos;

public enum GrupoCampo
{
    /// <summary>Entra direto na taxa efetiva, no CET ou na régua de mercado.</summary>
    Calculo,
    /// <summary>Não entra na conta, mas decide algum sinal (seguro sem termo, capitalização, zero km, margem...).</summary>
    Sinais,
    /// <summary>Só identificação ou exibição.</summary>
    Identificacao,
}

/// <summary>Resultado de um campo em um contrato. Aplicavel = o gabarito ou a extração têm valor.</summary>
public sealed record ComparacaoCampo(string Campo, GrupoCampo Grupo, bool Aplicavel, bool Correto, string Esperado, string Obtido);

/// <summary>
/// Compara, campo a campo, o contrato extraído com o contrato impresso do gabarito (tarefa 1-3).
/// Regras:
///  - um campo só conta quando o gabarito ou a extração trazem valor: dois vazios não inflam a acurácia
///    e um valor inventado conta como erro;
///  - números: diferença de até 0,011 (centavos e taxas com 2 casas);
///  - laudo de avaliação: só se existe ou não (é o que o sinal usa);
///  - texto livre (nome do banco, seguradora, descrição do veículo): sem acento e sem pontuação, e vale
///    se um contém o outro ("Ford Ka SE 1.0 2017/2018" bate com "Ford Ka SE 1.0");
///  - CNPJ: só os dígitos; tarifas: o dicionário inteiro (mesmas chaves e valores).
/// </summary>
public static class ComparadorExtracao
{
    public const double Tolerancia = 0.011;

    public static IReadOnlyList<ComparacaoCampo> Comparar(ContratoExtraido esperado, ContratoExtraido obtido)
    {
        var r = new List<ComparacaoCampo>();
        var e = esperado;
        var o = obtido;

        // Entram no cálculo
        Enum(r, "modalidade", GrupoCampo.Calculo, e.Modalidade, o.Modalidade);
        Data(r, "data_emissao", GrupoCampo.Calculo, e.DataEmissao, o.DataEmissao);
        Data(r, "primeiro_vencimento", GrupoCampo.Calculo, e.PrimeiroVencimento, o.PrimeiroVencimento);
        Num(r, "numero_parcelas", GrupoCampo.Calculo, e.NumeroParcelas, o.NumeroParcelas);
        Num(r, "valor_parcela", GrupoCampo.Calculo, e.ValorParcela, o.ValorParcela);
        Num(r, "valor_liberado", GrupoCampo.Calculo, e.ValorLiberado, o.ValorLiberado);
        Num(r, "valor_total_financiado", GrupoCampo.Calculo, e.ValorTotalFinanciado, o.ValorTotalFinanciado);
        Num(r, "iof", GrupoCampo.Calculo, NuloSeZero(e.Iof), NuloSeZero(o.Iof));
        Tarifas(r, e.Tarifas, o.Tarifas);
        Num(r, "seguro.premio", GrupoCampo.Calculo, NuloSeZero(e.Seguro?.Premio), NuloSeZero(o.Seguro?.Premio));
        Num(r, "taxa_juros_am_declarada", GrupoCampo.Calculo, e.TaxaJurosAmDeclarada, o.TaxaJurosAmDeclarada);
        Num(r, "taxa_juros_aa_declarada", GrupoCampo.Calculo, e.TaxaJurosAaDeclarada, o.TaxaJurosAaDeclarada);
        Num(r, "cet_am_declarado", GrupoCampo.Calculo, e.CetAmDeclarado, o.CetAmDeclarado);
        Num(r, "cet_aa_declarado", GrupoCampo.Calculo, e.CetAaDeclarado, o.CetAaDeclarado);

        // Decidem sinais
        Bool(r, "seguro.optou", GrupoCampo.Sinais, e.Seguro?.Optou, o.Seguro?.Optou);
        Bool(r, "seguro.termo_apartado", GrupoCampo.Sinais, e.Seguro?.TermoApartado, o.Seguro?.TermoApartado);
        Bool(r, "capitalizacao_mensal_pactuada", GrupoCampo.Sinais, e.CapitalizacaoMensalPactuada, o.CapitalizacaoMensalPactuada);
        Bool(r, "veiculo.zero_km", GrupoCampo.Sinais, e.Veiculo?.ZeroKm, o.Veiculo?.ZeroKm);
        Presenca(r, "veiculo.laudo_avaliacao", GrupoCampo.Sinais, e.Veiculo?.LaudoAvaliacao, o.Veiculo?.LaudoAvaliacao);
        Num(r, "cliente.renda_mensal", GrupoCampo.Sinais, e.Cliente.RendaMensal, o.Cliente.RendaMensal);
        Data(r, "cliente.cliente_desde", GrupoCampo.Sinais, e.Cliente.ClienteDesde, o.Cliente.ClienteDesde);
        Num(r, "cliente.parcelas_consignadas_existentes", GrupoCampo.Sinais,
            e.Cliente.ParcelasConsignadasExistentes, o.Cliente.ParcelasConsignadasExistentes);

        // Identificação
        Texto(r, "instituicao.nome", GrupoCampo.Identificacao, e.Instituicao.Nome, o.Instituicao.Nome);
        Cnpj(r, e.Instituicao.Cnpj, o.Instituicao.Cnpj);
        Texto(r, "seguro.seguradora", GrupoCampo.Identificacao, e.Seguro?.Seguradora, o.Seguro?.Seguradora);
        Texto(r, "veiculo.descricao", GrupoCampo.Identificacao, e.Veiculo?.Descricao, o.Veiculo?.Descricao);

        return r;
    }

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static double? NuloSeZero(double? v) => v is null or 0 ? null : v;

    static void Add(List<ComparacaoCampo> r, string campo, GrupoCampo g, string? esp, string? obt, bool correto) =>
        r.Add(new(campo, g, esp is not null || obt is not null, correto, esp ?? "∅", obt ?? "∅"));

    static void Num(List<ComparacaoCampo> r, string campo, GrupoCampo g, double? e, double? o) =>
        Add(r, campo, g, e?.ToString("0.####", Inv), o?.ToString("0.####", Inv),
            e is null ? o is null : o is not null && Math.Abs(e.Value - o.Value) <= Tolerancia);

    static void Data(List<ComparacaoCampo> r, string campo, GrupoCampo g, DateOnly? e, DateOnly? o) =>
        Add(r, campo, g, e?.ToString("yyyy-MM-dd", Inv), o?.ToString("yyyy-MM-dd", Inv), e == o);

    static void Bool(List<ComparacaoCampo> r, string campo, GrupoCampo g, bool? e, bool? o) =>
        Add(r, campo, g, e?.ToString().ToLowerInvariant(), o?.ToString().ToLowerInvariant(), e == o);

    static void Enum<T>(List<ComparacaoCampo> r, string campo, GrupoCampo g, T e, T o) where T : struct, System.Enum =>
        Add(r, campo, g, e.ToString(), o.ToString(), e.Equals(o));

    static void Texto(List<ComparacaoCampo> r, string campo, GrupoCampo g, string? e, string? o)
    {
        var (ne, no) = (Normalizar(e), Normalizar(o));
        var correto = ne is null ? no is null : no is not null && (ne == no || no.Contains(ne) || ne.Contains(no));
        Add(r, campo, g, string.IsNullOrWhiteSpace(e) ? null : e, string.IsNullOrWhiteSpace(o) ? null : o, correto);
    }

    // O sinal "avaliação sem laudo" só olha se há laudo; o texto do laudo varia e não importa.
    static void Presenca(List<ComparacaoCampo> r, string campo, GrupoCampo g, string? e, string? o)
    {
        var (te, to) = (!string.IsNullOrWhiteSpace(e), !string.IsNullOrWhiteSpace(o));
        r.Add(new(campo, g, te || to, te == to, te ? "presente" : "∅", to ? "presente" : "∅"));
    }

    static void Cnpj(List<ComparacaoCampo> r, string? e, string? o)
    {
        static string? Digitos(string? s) => s is null ? null : new string(s.Where(char.IsDigit).ToArray()) is { Length: > 0 } d ? d : null;
        var (de, dob) = (Digitos(e), Digitos(o));
        Add(r, "instituicao.cnpj", GrupoCampo.Identificacao, de is null ? null : e, dob is null ? null : o, de == dob);
    }

    static void Tarifas(List<ComparacaoCampo> r, Dictionary<string, double> e, Dictionary<string, double> o)
    {
        static Dictionary<string, double> Uteis(Dictionary<string, double> d) => d.Where(kv => kv.Value != 0).ToDictionary();
        var (ue, uo) = (Uteis(e), Uteis(o));
        static string? Fmt(Dictionary<string, double> d) => d.Count == 0 ? null :
            string.Join(", ", d.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value.ToString("0.##", Inv)}"));
        var correto = ue.Count == uo.Count && ue.All(kv => uo.TryGetValue(kv.Key, out var v) && Math.Abs(v - kv.Value) <= Tolerancia);
        Add(r, "tarifas", GrupoCampo.Calculo, Fmt(ue), Fmt(uo), correto);
    }

    // Sem acento, sem pontuação, minúsculo, espaços simples. Mapa explícito: a API roda com InvariantGlobalization.
    const string ComAcento = "áàâãäéèêëíìîïóòôõöúùûüçñ";
    const string SemAcento = "aaaaaeeeeiiiiooooouuuucn";

    public static string? Normalizar(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var sb = new StringBuilder(s.Length);
        var espaco = false;
        foreach (var c0 in s.ToLowerInvariant())
        {
            var i = ComAcento.IndexOf(c0);
            var c = i >= 0 ? SemAcento[i] : c0;
            if (char.IsLetterOrDigit(c)) { sb.Append(c); espaco = false; }
            else if (!espaco && sb.Length > 0) { sb.Append(' '); espaco = true; }
        }
        return sb.ToString().TrimEnd() is { Length: > 0 } t ? t : null;
    }
}
