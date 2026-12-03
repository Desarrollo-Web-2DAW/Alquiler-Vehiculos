using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;

namespace Alquiler_Vehiculos.Services.Reservas;

public class ReservaCaducidadService (
    IReservaCaducadaRepository repo, 
    IEmailNotifier emailService, 
    TimeProvider timeProvider, 
    ILogger<ReservaCaducidadService> logger) : IReservaCaducidadService{
    
    public async Task<int> ProcesarCaducadasAsync(CancellationToken ct = default) {
        var ahora = timeProvider.GetUtcNow().UtcDateTime;
        var corte = ahora.AddMinutes(-ReservasConstantes.MinutosCaducidadPendiente);

        var candidatas = await repo.ObtenerPendientesParaCaducarAsync(corte);
        if (candidatas.Count == 0) {
            return 0;
        }

        var caducadas = 0;
        foreach (var reserva in candidatas) {
            ct.ThrowIfCancellationRequested();
            if (reserva.TienePagoAprobado) continue;
            if (reserva.CreatedAt > corte) continue;
            if (ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Caducada).IsFailure) {
                continue;
            }
            try {
                var actualizada = await repo.ComprobarEstadoReservaAsync(reserva.ReservaId, ahora);
                if (!actualizada) continue;
                caducadas++;
                logger.LogInformation(
                    "Reserva {ReservaId} ({Codigo}) caducada automáticamente tras {Minutos} min sin pago aprobado",
                    reserva.ReservaId, reserva.CodigoReferencia, ReservasConstantes.MinutosCaducidadPendiente);
                await emailService.NotificarReservaCaducadaAsync(new ReservaCaducadaEmail {
                    CodigoReferencia = reserva.CodigoReferencia,
                    ClienteNombre = reserva.ClienteNombre,
                    ClienteEmail = reserva.ClienteEmail,
                    VehiculoDescripcion = reserva.VehiculoDescripcion,
                    FechaRecogida = reserva.FechaRecogida,
                    FechaDevolucion = reserva.FechaDevolucion
                }, ct);
            } catch (OperationCanceledException) when (ct.IsCancellationRequested) {
                throw;
            } catch (Exception ex) {
                // RF-35: un fallo en una reserva o correo no detiene el resto del lote.
                logger.LogError(ex, "Error al caducar la reserva {ReservaId}", reserva.ReservaId);
            }
        }
        return caducadas;
    }
}