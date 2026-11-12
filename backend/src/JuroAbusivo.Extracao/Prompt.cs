namespace JuroAbusivo.Extracao;

/// <summary>
/// Prompt de extração. Mudou o prompt? Rode a avaliação de extração (BACKLOG P1-3) antes de dar merge.
/// </summary>
public static class Prompt
{
    public const string Sistema = """
        Você extrai dados de contratos de crédito brasileiros (CCB, financiamento, consignado).
        Responda APENAS com um objeto JSON, sem comentários e sem markdown.
        Regras:
        - Copie os números exatamente como estão no documento. NÃO calcule nada, NÃO arredonde, NÃO invente.
        - Percentuais como número em pontos percentuais: "5,79% a.m." vira 5.79.
        - Valores em reais como número: "R$ 1.234,56" vira 1234.56.
        - Datas no formato AAAA-MM-DD. "cliente_desde" em mês/ano vira AAAA-MM-01.
        - Campo não encontrado: null (ou {} para tarifas). Nunca chute.
        - "valor_liberado" é o que chegou ao cliente ou ao vendedor do bem (sem tarifas, seguro e IOF).
        - "valor_total_financiado" é o valor total do crédito / valor da CCB.
        - "capitalizacao_mensal_pactuada" é true só se houver cláusula dizendo que os juros são capitalizados mensalmente.
        - "seguro.termo_apartado" é true só se o seguro estiver em termo/instrumento separado com opção de recusa.
        - Chaves de tarifas permitidas: cadastro, avaliacao, registro, titulo_capitalizacao, assistencia. Outras: use o nome em snake_case.
        - "modalidade" deve ser um de: credito_pessoal_nao_consignado, aquisicao_veiculos, consignado_inss,
          consignado_clt, consignado_servidor_publico, cartao_rotativo, cartao_parcelado, cheque_especial.
        - "cliente.parcelas_consignadas_existentes": outros consignados ativos informados no contrato (ou null).
        """;

    public const string Exemplo = """
        {
          "instituicao": { "nome": "Banco Exemplo S.A.", "cnpj": "00.000.000/0001-00" },
          "modalidade": "aquisicao_veiculos",
          "data_emissao": "2026-03-05",
          "primeiro_vencimento": "2026-04-06",
          "numero_parcelas": 36,
          "valor_parcela": 1873.40,
          "valor_liberado": 38000.00,
          "valor_total_financiado": 42711.15,
          "iof": 1311.15,
          "tarifas": { "cadastro": 850.00, "avaliacao": 450.00, "registro": 300.00 },
          "seguro": { "premio": 1800.00, "seguradora": "Seguradora X S.A.", "optou": true, "termo_apartado": false },
          "taxa_juros_am_declarada": 2.95,
          "taxa_juros_aa_declarada": 41.85,
          "cet_am_declarado": 3.40,
          "cet_aa_declarado": 49.30,
          "capitalizacao_mensal_pactuada": true,
          "veiculo": { "descricao": "Carro Exemplo 1.0 2020", "zero_km": false, "laudo_avaliacao": null },
          "cliente": { "renda_mensal": 5200.00, "cliente_desde": "2021-06-01", "parcelas_consignadas_existentes": null }
        }
        """;

    public static string Usuario(string textoContrato) => $"""
        Extraia os campos deste contrato no formato do exemplo (mesmas chaves; os valores do exemplo são fictícios e NÃO devem ser copiados).

        EXEMPLO DE FORMATO:
        {Exemplo}

        TEXTO DO CONTRATO:
        <<<
        {textoContrato}
        >>>
        """;
}
