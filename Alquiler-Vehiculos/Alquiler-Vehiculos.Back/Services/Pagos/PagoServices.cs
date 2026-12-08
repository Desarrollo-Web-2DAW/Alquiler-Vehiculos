using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Pagos;
using Alquiler_Vehiculos.Errors.Reservas;
using Alquiler_Vehiculos.Mappers.Pagos;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Validators.Pagos;
using CSharpFunctionalExtensions;
using FluentValidation;
using Microsoft.AspNetCore.SignalR;

namespace Alquiler_Vehiculos.Services.Pagos;

/// <summary>
///     Servicio de cobros de reservas (RF-21, RF-22, RF-37, CU-10, CU-11, CU-20).
///     Valida tarjeta de crédito y Luhn mediante DI, cifra con AES-GCM sin guardar el CVC,
///     y garantiza como máximo un pago Aprobado por reserva con transacción y UX_pagos_reserva_aprobado (23505).
/// </summary>
public class PagoService(
    IPagoRepository pagoRepository,
    IReservaRepository reservaRepository,
    ITarjetaService tarjetaService,
    IPasarelaPagoService pasarelaService,
    IOficinaService oficinaService,
    ICatalogoReservaProvider catalogoProvider,
    IEmailNotifier emailNotifier,
    IValidator<DatosTarjetaDto> tarjetaValidator,
    ILogger<PagoService> logger,
    TimeProvider? timeProvider = null,
    IHubContext<NotificacionesHub>? hubContext = null
) : IPagoService {
    private readonly TimeProvider _reloj = timeProvider ?? TimeProvider.System;

    public async Task<Result<IReadOnlyList<PagoResponseDto>, DomainError>> FindByReservaIdAsync(Guid reservaId) {
        var reserva = await reservaRepository.FindByIdAsync(reservaId);
        if (reserva is null)
            return Result.Failure<IReadOnlyList<PagoResponseDto>, DomainError>(ReservaError.NotFound(reservaId));

        var pagos = await pagoRepository.FindByReservaIdAsync(reservaId);
        return Result.Success<IReadOnlyList<PagoResponseDto>, DomainError>(
            pagos.Select(p => p.ToDto()).ToList());
    }

    public async Task<Result<PagoResponseDto, DomainError>> PagarReservaAsync(
        Guid reservaId,
        PagarReservaDto dto,
        Guid? usuarioId = null) {
        // 1. Validación de tarjeta de crédito, Luhn, caducidad y CVC (RF-21)
        var datosTarjeta = new DatosTarjetaDto(
            dto.TipoMedio, dto.NumeroTarjeta, dto.MesCaducidad, dto.AnioCaducidad, dto.Cvc);
        var validacion = await tarjetaValidator.ValidateAsync(datosTarjeta);
        if (!validacion.IsValid) {
            var errores = validacion.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            return Result.Failure<PagoResponseDto, DomainError>(ValidationError.WithFieldErrors(errores));
        }

        // 2. Comprobaciones de negocio previas (estado, doble cobro rápido y plazo 30 min)
        var reserva = await reservaRepository.FindByIdAsync(reservaId, true);
        if (reserva is null) return Result.Failure<PagoResponseDto, DomainError>(ReservaError.NotFound(reservaId));

        if (await pagoRepository.ExistsPagoAprobadoAsync(reservaId))
            return Result.Failure<PagoResponseDto, DomainError>(PagoError.ReservaYaPagada(reservaId));

        var transicion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Confirmada);
        if (transicion.IsFailure) return Result.Failure<PagoResponseDto, DomainError>(transicion.Error);

        // CU-10: gana el reloj (si vencieron los 30 min ya no puede confirmarse)
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        if (reserva.ExpiraEn.HasValue && ahora >= reserva.ExpiraEn.Value)
            return Result.Failure<PagoResponseDto, DomainError>(
                new ConflictError("RESERVA_CADUCADA", "El plazo de 30 minutos para pagar esta reserva ha expirado"));

        // 3. Cifrado AES-GCM y extracción segura (RF-22: el CVC no se persiste ni se loguea jamás)
        var cifrada = tarjetaService.CifrarNumero(dto.NumeroTarjeta);
        var marca = tarjetaService.DetectarMarca(dto.NumeroTarjeta);
        var ultimos4 = tarjetaService.ObtenerUltimosCuatro(dto.NumeroTarjeta);

        // 4. Llamada a la pasarela de pago
        var cobro = await pasarelaService.CobrarAsync(dto.NumeroTarjeta, reserva.PrecioTotal, reserva.Divisa);

        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = reserva.PrecioTotal,
            Divisa = reserva.Divisa,
            Estado = cobro.Aprobado ? EstadoPago.Aprobado : EstadoPago.Rechazado,
            Fecha = ahora,
            MarcaTarjeta = marca,
            UltimosCuatroDigitos = ultimos4,
            NumeroTarjeta = cifrada,
            ReferenciaPasarela = cobro.ReferenciaPasarela,
            MotivoRechazo = cobro.MotivoRechazo
        };

        // CU-11: si la pasarela rechaza, guardamos el intento y la reserva sigue Pendiente
        if (!cobro.Aprobado) {
            await pagoRepository.SaveAsync(pago);
            logger.LogWarning("Pago rechazado en reserva {ReservaId}: {Motivo}", reserva.Id, cobro.MotivoRechazo);
            return Result.Failure<PagoResponseDto, DomainError>(
                PagoError.PagoRechazado(cobro.MotivoRechazo ?? "Cobro rechazado por la pasarela"));
        }

        // 5. Transacción ACID (apuntes 15.2.3 / PedidosService.cs): Pago Aprobado + Reserva Confirmada
        await using var tx = await reservaRepository.BeginTransactionAsync();
        try {
            var (guardado, conflictoDobleCobro) = await pagoRepository.SaveAsync(pago);
            if (conflictoDobleCobro || !guardado) {
                await tx.RollbackAsync();
                await pasarelaService.ReembolsarAsync(cobro.ReferenciaPasarela, pago.Importe);
                return Result.Failure<PagoResponseDto, DomainError>(PagoError.ReservaYaPagada(reservaId));
            }

            reserva.Estado = EstadoReserva.Confirmada;
            reserva.HistorialEstados.Add(new CambioEstadoReserva {
                ReservaId = reserva.Id,
                EstadoAnterior = EstadoReserva.Pendiente,
                EstadoNuevo = EstadoReserva.Confirmada,
                RealizadoPorUsuarioId = usuarioId,
                Motivo = $"Pago aprobado ({pago.ReferenciaPasarela})",
                FechaCambio = ahora
            });

            var resUpdate = await reservaRepository.UpdateAsync(reserva);
            if (resUpdate != ResultadoGuardadoReserva.Ok) {
                await tx.RollbackAsync();
                await pasarelaService.ReembolsarAsync(cobro.ReferenciaPasarela, pago.Importe);
                return Result.Failure<PagoResponseDto, DomainError>(
                    new ConflictError("CONFLICTO_CONCURRENCIA",
                        "La reserva cambió de estado durante el cobro; se ha revertido el cargo"));
            }

            var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);
            var polizaId = reserva.Lineas
                .FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId;

            var eventoPago = new Evento {
                Id = Guid.NewGuid(),
                ReservaId = reserva.Id,
                VehiculoId = reserva.VehiculoId,
                Tipo = TipoEvento.PagoAprobado,
                Fecha = ahora,
                Importe = pago.Importe,
                Marca = vehiculo?.Marca ?? string.Empty,
                Modelo = vehiculo?.Modelo ?? string.Empty,
                TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                PolizaId = polizaId,
                NombrePoliza = reserva.NombrePolizaCongelada
            };

            var eventoConfirmacion = new Evento {
                Id = Guid.NewGuid(),
                ReservaId = reserva.Id,
                VehiculoId = reserva.VehiculoId,
                Tipo = TipoEvento.ReservaConfirmada,
                Fecha = ahora,
                Importe = reserva.PrecioTotal,
                Marca = vehiculo?.Marca ?? string.Empty,
                Modelo = vehiculo?.Modelo ?? string.Empty,
                TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                PolizaId = polizaId,
                NombrePoliza = reserva.NombrePolizaCongelada
            };

            await reservaRepository.SaveEventsAsync([
                eventoPago,
                eventoConfirmacion
            ]);

            await tx.CommitAsync();
        }
        catch {
            await tx.RollbackAsync();
            await pasarelaService.ReembolsarAsync(cobro.ReferenciaPasarela, pago.Importe);
            throw;
        }

        await NotificarPagoAprobadoAsync(reserva, pago);
        await EnviarNotificacionSignalRAsync(NotificacionEventos.EstadoReservaCambiado, new {
            reservaId = reserva.Id,
            codigo = reserva.Codigo,
            vehiculoId = reserva.VehiculoId,
            estadoAnterior = EstadoReserva.Pendiente.ToString(),
            estadoNuevo = EstadoReserva.Confirmada.ToString(),
            motivo = $"Pago aprobado ({pago.ReferenciaPasarela})",
            fecha = ahora
        });

        logger.LogInformation("Pago aprobado {Referencia} y reserva {Codigo} confirmada", pago.ReferenciaPasarela,
            reserva.Codigo);
        return Result.Success<PagoResponseDto, DomainError>(pago.ToDto());
    }

    private async Task EnviarNotificacionSignalRAsync<T>(string nombreEvento, T datos) {
        if (hubContext is null) return;
        try {
            await hubContext.SendToTrabajadoresAsync(nombreEvento, datos, CancellationToken.None);
        }
        catch (Exception ex) {
            logger.LogError(ex, "No se pudo enviar la notificación SignalR {NombreEvento}", nombreEvento);
        }
    }

    private async Task NotificarPagoAprobadoAsync(Reserva reserva, Pago pago) {
        var oficinaRes = await oficinaService.ObtenerAsync();
        var oficina = oficinaRes.IsSuccess ? oficinaRes.Value : null;
        var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);

        await emailNotifier.NotificarPagoAprobadoAsync(new PagoAprobadoEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            Importe = pago.Importe,
            MarcaTarjeta = pago.MarcaTarjeta,
            UltimosCuatroDigitos = pago.UltimosCuatroDigitos,
            FechaPago = new DateTimeOffset(DateTime.SpecifyKind(pago.Fecha, DateTimeKind.Utc)),
            FechaRecogida = new DateTimeOffset(DateTime.SpecifyKind(reserva.FechaRecogida, DateTimeKind.Utc)),
            VehiculoDescripcion = vehiculo is not null
                ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})"
                : reserva.VehiculoId
        });
    }
}