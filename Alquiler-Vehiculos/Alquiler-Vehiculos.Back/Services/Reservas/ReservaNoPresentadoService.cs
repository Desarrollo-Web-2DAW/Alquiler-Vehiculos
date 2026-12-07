using Alquiler_Vehiculos.Repositories.Reservas;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Marca automáticamente como <c>NoPresentado</c> las reservas confirmadas cuya fecha de recogida
/// haya quedado atrás más de 24 horas sin haberse recogido, aplicando la penalización de 1 día (RF-39, CU-13).
/// </summary>
public class ReservaNoPresentadoService(
    IReservaRepository reservaRepository,
    IReservaService reservaService,
    TimeProvider timeProvider,
    ILogger<ReservaNoPresentadoService> logger) : IReservaNoPresentadoService {
    private const int HorasMargenRecogida = 24;

    public async Task<int> ProcesarNoPresentadosAsync(CancellationToken ct = default) {
        var limiteUtc = timeProvider.GetUtcNow().UtcDateTime.AddHours(-HorasMargenRecogida);
        var candidatas = await reservaRepository.FindConfirmadasNoPresentadasAsync(limiteUtc);
        if (candidatas.Count == 0) {
            return 0;
        }

        var procesadas = 0;
        foreach (var reserva in candidatas) {
            ct.ThrowIfCancellationRequested();
            try {
                var resultado = await reservaService.MarcarNoPresentadoAsync(reserva.Id);
                if (resultado.IsSuccess) {
                    procesadas++;
                    logger.LogInformation(
                        "Reserva {Codigo} marcada automáticamente como NoPresentado tras superar {Horas}h desde recogida",
                        reserva.Codigo, HorasMargenRecogida);
                } else {
                    logger.LogWarning(
                        "No se pudo marcar NoPresentado automáticamente la reserva {Codigo}: {Error}",
                        reserva.Codigo, resultado.Error.Message);
                }
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) {
                throw;
            } catch (Exception ex) {
                logger.LogError(ex, "Error al procesar NoPresentado automático para la reserva {ReservaId}", reserva.Id);
            }
        }

        return procesadas;
    }
}
