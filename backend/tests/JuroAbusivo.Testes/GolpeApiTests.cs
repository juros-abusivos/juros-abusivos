using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace JuroAbusivo.Testes;

public class GolpeApiTests(FabricaApi fabrica) : IClassFixture<FabricaApi>
{
    private readonly HttpClient _http = fabrica.CreateClient();

    [Theory]
    [InlineData("Olá! Consta em nosso sistema um processo de busca e apreensão do seu veículo. Nosso escritório consegue reduzir sua parcela em 50% com 100% de garantia. Para liberar a revisão é só pagar a taxa de abertura de R$ 380 via PIX hoje. Chama no WhatsApp!",
        "alto", "pagamento_antecipado,promessa_resultado,contato_por_processo,urgencia,canal_informal,sem_oab")]
    [InlineData("Pare de pagar o banco agora! Com a nossa revisão de juros você quita seu financiamento pela metade. Últimas vagas desta semana.",
        "alto", "pare_de_pagar,promessa_resultado,urgencia")]
    [InlineData("Prezado cliente, sua proposta de portabilidade foi registrada sob o protocolo 2026110301. Acompanhe pelo aplicativo oficial do banco ou pelo SAC 0800 que consta no seu contrato.",
        "baixo", "")]
    [InlineData("Faça o pagamento antecipado hoje via WhatsApp.", "alto", "pagamento_antecipado,urgencia,canal_informal")]
    [InlineData("Taxa de abertura. Pare de pagar.", "alto", "pagamento_antecipado,pare_de_pagar")]
    [InlineData("Procure a Dra. Ana, OAB/SP 123.456.", "baixo", "")]
    [InlineData("Procure a Dra. Ana, OAB/SP.", "medio", "sem_oab")]
    public async Task Classifica_mensagem_e_devolve_trechos_do_texto(string mensagem, string risco, string codigos)
    {
        using var resposta = await _http.PostAsJsonAsync("/api/golpe/analisar", new { mensagem });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var resultado = (await resposta.Content.ReadFromJsonAsync<JsonObject>())!;

        Assert.Equal(risco, resultado["risco"]!.GetValue<string>());
        Assert.NotEqual(true, resultado["simulado"]?.GetValue<bool>());
        Assert.NotEmpty(resultado["recomendacoes"]!.AsArray());
        var alertas = resultado["alertas"]!.AsArray();
        Assert.Equal(codigos.Split(',', StringSplitOptions.RemoveEmptyEntries),
            alertas.Select(a => a!["codigo"]!.GetValue<string>()));
        Assert.All(alertas, alerta =>
        {
            var trecho = alerta!["trecho"]!.GetValue<string>();
            Assert.False(string.IsNullOrWhiteSpace(trecho));
            Assert.Contains(trecho, mensagem);
            Assert.Contains(alerta["gravidade"]!.GetValue<string>(), new[] { "baixa", "media", "alta" });
            Assert.False(string.IsNullOrWhiteSpace(alerta["explicacao"]!.GetValue<string>()));
            Assert.False(string.IsNullOrWhiteSpace(alerta["o_que_fazer"]!.GetValue<string>()));
        });
        Assert.Equal(risco == "baixo", resultado["se_ja_pagou"]!.AsArray().Count == 0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\t")]
    public async Task Rejeita_mensagem_vazia(string? mensagem)
    {
        using var resposta = await _http.PostAsJsonAsync("/api/golpe/analisar", new { mensagem });
        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var resultado = (await resposta.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("Informe a mensagem que você recebeu.", resultado["erro"]!.GetValue<string>());
    }
}
