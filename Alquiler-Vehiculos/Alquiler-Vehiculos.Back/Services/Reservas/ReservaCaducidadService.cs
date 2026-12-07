using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Microsoft.AspNetCore.SignalR;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Servicio de caducidad automática de reservas pendientes tras 30 minutos sin pago (RF-38, RF-37, CU-12).
/// </summary>
public class ReservaCaducidadService(
    IReservaRepository repo,
    IPagoRepository pagoRepository,
    ICatalogoReservaProvider catalogoReservaProvider,
    IEmailNotifier emailService,
    TimeProvider timeProvider,
    ICacheService? cacheService,
    ILogger<ReservaCaducidadService> logger) : IReservaCaducidadService {
    ILogger<ReservaCaducidadService> logger,
    IOficinaService? oficinaService = null,
    IHubContext<NotificacionesHub>? hubContext = null) : IReservaCaducidadService {
    private const string TagDisponibilidad = "disponibilidad";

    public async Task<int> ProcesarCaducadasAsync(CancellationToken ct = default) {
        var ahora = timeProvider.GetUtcNow().UtcDateTime;


        var candidatas = (await repo.FindPendientesCaducadasAsync(ahora)).ToList();
        if (candidatas.Count == 0) return 0;

        var caducadas = 0;
        foreach (var reserva in candidatas) {
            ct.ThrowIfCancellationRequested();
            if (await IntentarCaducarReserva(reserva, ahora, ct)) caducadas++;
        }

        if (caducadas > 0) await InvalidarCacheDisponibilidadAsync(ct);
            if (await IntentarCaducarReserva(reserva, ahora, ct)) {
                caducadas++;
            }
        }

        if (caducadas > 0) {
            await InvalidarCacheDisponibilidadAsync(ct);
        }

        return caducadas;
    }

    private async Task<bool> IntentarCaducarReserva(Reserva reserva, DateTime ahora, CancellationToken ct) {
        var fechaExpirada =
            reserva.ExpiraEn ?? reserva.CreatedAt.AddMinutes(ReservasConstantes.MinutosCaducidadPendiente);
        if (fechaExpirada > ahora)
            return false;

        if (ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Caducada).IsFailure)
            return false;

        var caducadaEnBd = false;
        try {
            if (await pagoRepository.ExistsPagoAprobadoAsync(reserva.Id))
                return false;

            var vehiculo = await catalogoReservaProvider.FindVehiculoByIdAsync(reserva.VehiculoId);

            reserva.Estado = EstadoReserva.Caducada;
            reserva.HistorialEstados.Add(new CambioEstadoReserva {
                ReservaId = reserva.Id,
                EstadoAnterior = EstadoReserva.Pendiente,
                EstadoNuevo = EstadoReserva.Caducada,
                Motivo =
                    $"Caducada automáticamente tras {ReservasConstantes.MinutosCaducidadPendiente} min sin pago aprobado",
                FechaCambio = ahora
            });

            // RF-43: registrar la caducidad para su posterior exportación a Cassandra.
            var evento = new Evento {
                Id = Guid.NewGuid(),
                ReservaId = reserva.Id,
                VehiculoId = reserva.VehiculoId,
                Tipo = TipoEvento.Caducidad,
                Fecha = ahora,
                Importe = reserva.PrecioTotal,
                Marca = vehiculo?.Marca ?? string.Empty,
                Modelo = vehiculo?.Modelo ?? string.Empty,
                TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                PolizaId = reserva.Lineas
                    .FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId,
                NombrePoliza = reserva.NombrePolizaCongelada
            };

            var guardado = await repo.UpdateWithEventAsync(reserva, evento);
            if (guardado != ResultadoGuardadoReserva.Ok) return false;

            caducadaEnBd = true;
            if (vehiculo is not null)
                await SincronizarVehiculoAsync(vehiculo.Id, vehiculo.Estado, reserva.Id);
            var vehiculo = await catalogoReservaProvider.FindVehiculoByIdAsync(reserva.VehiculoId);
            if (vehiculo is not null) {
                await SincronizarVehiculoAsync(vehiculo.Id, vehiculo.Estado, reserva.Id, ahora, ct);
            }

            logger.LogInformation(
                "Reserva {ReservaId} ({Codigo}) caducada automáticamente tras {Minutos} min sin pago aprobado",
                reserva.Id, reserva.Codigo, ReservasConstantes.MinutosCaducidadPendiente);

            await EnviarNotificacionSignalRAsync(NotificacionEventos.ReservaCaducada, new {
                reservaId = reserva.Id,
                codigo = reserva.Codigo,
                vehiculoId = reserva.VehiculoId,
                matricula = vehiculo?.Matricula,
                estadoAnterior = EstadoReserva.Pendiente.ToString(),
                estadoNuevo = EstadoReserva.Caducada.ToString(),
                fecha = ahora
            }, ct);

            await NotificarCaducidadAsync(reserva, vehiculo, ct);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) {
            throw;
        }
        catch (Exception ex) {
            // RF-35: un fallo en una reserva o correo no detiene el resto del lote.
            logger.LogError(ex, "Error al caducar la reserva {ReservaId}", reserva.Id);
            return caducadaEnBd;
        }
    }

    private async Task SincronizarVehiculoAsync(string vehiculoId, string estadoActualVehiculo, Guid reservaId) {
        var tieneReservas = await repo.VehiculoTieneReservasVivasAsync(vehiculoId, reservaId);
        var nuevoEstado =
            ReservaEstadoServices.CalcularNuevoEstadoVehiculo(EstadoReserva.Caducada, estadoActualVehiculo,
                tieneReservas);
        if (nuevoEstado is not null)
            await catalogoReservaProvider.ActualizarEstadoVehiculoAsync(vehiculoId, nuevoEstado);
    private async Task SincronizarVehiculoAsync(
        string vehiculoId, string estadoActualVehiculo, Guid reservaId, DateTime ahora, CancellationToken ct) {
        var tieneReservas = await repo.VehiculoTieneReservasVivasAsync(vehiculoId, excluirReservaId: reservaId);
        var nuevoEstado = ReservaEstadoServices.CalcularNuevoEstadoVehiculo(
            EstadoReserva.Caducada, estadoActualVehiculo, tieneReservas);

        if (nuevoEstado is not null) {
            await catalogoReservaProvider.ActualizarEstadoVehiculoAsync(vehiculoId, nuevoEstado);
            if (nuevoEstado == "Disponible") {
                await EnviarNotificacionSignalRAsync(NotificacionEventos.VehiculoDisponible, new {
                    vehiculoId,
                    reservaId,
                    fecha = ahora
                }, ct);
            }
        }
    }

    private async Task NotificarCaducidadAsync(Reserva reserva, VehiculoCatalogoDto? vehiculo, CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(reserva.Cliente?.Email))
            return;

        var oficina = oficinaService is not null
            ? await oficinaService.ObtenerAsync(ct)
            : default;
        var datosOficina = oficina.IsSuccess ? oficina.Value : null;

        await emailService.NotificarReservaCaducadaAsync(new ReservaCaducadaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}".Trim(),
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = datosOficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = datosOficina?.Direccion ?? string.Empty,
            OficinaTelefono = datosOficina?.Telefono ?? string.Empty,
            OficinaHorario = datosOficina?.HorarioFormateado ?? string.Empty,
            VehiculoDescripcion = vehiculo is not null
                ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})"
                : reserva.VehiculoId,
            FechaRecogida = DateOnly.FromDateTime(reserva.FechaRecogida),
            FechaDevolucion = DateOnly.FromDateTime(reserva.FechaDevolucion)
        }, ct);
    }

    private async Task EnviarNotificacionSignalRAsync<T>(string nombreEvento, T datos, CancellationToken ct) {
        if (hubContext is null) return;
        try {
            await hubContext.SendToTrabajadoresAsync(nombreEvento, datos, ct);
        } catch (Exception ex) {
            logger.LogError(ex, "No se pudo enviar la notificación SignalR {NombreEvento}", nombreEvento);
        }
    }

    private async Task InvalidarCacheDisponibilidadAsync(CancellationToken ct) {
        if (cacheService is null) return;
        try {
            await cacheService.RemoveByTagAsync(TagDisponibilidad, ct);
        }
        catch (Exception ex) {
            logger.LogWarning(ex, "Caché no disponible al invalidar etiqueta '{Tag}'", TagDisponibilidad);
        }
    }
}