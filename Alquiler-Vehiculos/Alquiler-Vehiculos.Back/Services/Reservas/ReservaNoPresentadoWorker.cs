namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Tarea programada periódica que detecta reservas confirmadas no recogidas en plazo (RF-39, CU-13).
/// Delega toda la lógica en <see cref="IReservaNoPresentadoService"/> para poder probarse sin esperar reloj (RF-40).
/// </summary>
public class ReservaNoPresentadoWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ReservaNoPresentadoWorker> logger) : BackgroundService {
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while (!stoppingToken.IsCancellationRequested) {
            try {
                await Task.Delay(Intervalo, stoppingToken);
                await EjecutarPasadaAsync(stoppingToken);
            } catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
                break;
            } catch (Exception ex) {
                logger.LogError(ex, "Error en ReservaNoPresentadoWorker");
            }
        }
    }

    public async Task<int> EjecutarPasadaAsync(CancellationToken ct = default) {
        await using var scope = scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IReservaNoPresentadoService>();
        return await service.ProcesarNoPresentadosAsync(ct);
    }
}
