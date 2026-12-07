namespace Alquiler_Vehiculos.Services.Analytics;

/// <summary>
///     Ejecuta diariamente el procesamiento de estadísticas históricas
///     (RF-39).
/// </summary>
public class EstadisticasBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<EstadisticasBackgroundWorker> logger
) : BackgroundService {
    private static readonly TimeOnly HoraEjecucion = new(2, 0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        logger.LogInformation("Trabajador de estadísticas iniciado. Próxima ejecución diaria a las {Hora} UTC.",
            HoraEjecucion);

        while (!stoppingToken.IsCancellationRequested) {
            var espera = CalcularEsperaHastaEjecucion(DateTime.UtcNow);

            try {
                await Task.Delay(espera, stoppingToken);
                await EjecutarPasadaAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
                break;
            }
            catch (Exception ex) {
                logger.LogError(ex, "Error durante el procesamiento nocturno de estadísticas.");
            }
        }

        logger.LogInformation("Trabajador de estadísticas detenido.");
    }

    private static TimeSpan CalcularEsperaHastaEjecucion(DateTime ahoraUtc) {
        var siguienteEjecucion = ahoraUtc.Date
            .Add(HoraEjecucion.ToTimeSpan());

        if (siguienteEjecucion <= ahoraUtc) siguienteEjecucion = siguienteEjecucion.AddDays(1);

        return siguienteEjecucion - ahoraUtc;
    }

    public async Task EjecutarPasadaAsync(CancellationToken ct = default) {
        await using var scope = scopeFactory.CreateAsyncScope();

        var estadisticasService = scope.ServiceProvider
            .GetRequiredService<IEstadisticasService>();

        await estadisticasService.ProcesarEstadisticasAsync(ct);
    }
}