namespace Alquiler_Vehiculos.Services.Reservas;

public class ReservaCaducidadWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ReservaCaducidadWorker> logger
    ) : BackgroundService {

    private readonly int _executionIntervalMinutes = 1;

    protected async override Task ExecuteAsync(CancellationToken stoppingToken) {
        TimeSpan interval = TimeSpan.FromMinutes(_executionIntervalMinutes);
        while (!stoppingToken.IsCancellationRequested) {
            try {
                await Task.Delay(interval, stoppingToken);
                await EjecutarPasadaAsync(stoppingToken);
            } catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
                break;
            } catch (Exception ex) {
                logger.LogError(ex, "Error en ReservaCaducidadWorker");
            }
        }
    }
    public async Task<int> EjecutarPasadaAsync(CancellationToken ct = default) {
        await using var scope = scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IReservaCaducidadService>();
        return await service.ProcesarCaducadasAsync(ct);
    }
}
