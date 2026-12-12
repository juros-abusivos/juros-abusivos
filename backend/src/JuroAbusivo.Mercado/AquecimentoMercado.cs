using JuroAbusivo.Core.Modelos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JuroAbusivo.Mercado;

/// <summary>
/// Alguns segundos depois de o servidor subir, consulta o Mapa do Juro de cada modalidade no mês atual.
/// Assim o ranking vai para o cache em disco e as APIs do BC fora do ar ficam marcadas antes da primeira visita.
/// Roda em segundo plano: não atrasa o início (o health check do Render é /api/saude) e nenhum erro derruba o app.
/// </summary>
public sealed class AquecimentoMercado(MapaDoJuro mapa, ILogger<AquecimentoMercado> log, TimeProvider? relogio = null) : BackgroundService
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var tempo = relogio ?? TimeProvider.System;
        try { await Task.Delay(Espera, tempo, ct); }
        catch (OperationCanceledException) { return; }

        var hoje = DateOnly.FromDateTime(tempo.GetLocalNow().DateTime);
        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        foreach (var modalidade in Enum.GetValues<Modalidade>())
        {
            if (ct.IsCancellationRequested) return;
            try
            {
                var r = await mapa.ConsultarAsync(modalidade, mes, ct);
                log.LogInformation("Mapa aquecido: {Modalidade}, período {Periodo}, {Linhas} instituições.", modalidade, r.Periodo, r.Linhas.Count);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                log.LogWarning(e, "Não foi possível aquecer o Mapa de {Modalidade}.", modalidade);
            }
        }
    }
}
