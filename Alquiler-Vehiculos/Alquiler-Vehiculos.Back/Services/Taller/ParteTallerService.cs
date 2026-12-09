using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Taller;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Taller;
using Alquiler_Vehiculos.Errors.Usuarios;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Usuarios.Trabajadores;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Taller.Transactions;
using CSharpFunctionalExtensions;
using FluentValidation;
using Microsoft.AspNetCore.SignalR;

namespace Alquiler_Vehiculos.Services.Taller;

/// <summary>
///     Servicio de partes de taller con patrón Result (RF-08).
///     El orden de las comprobaciones es: primero quién (permiso del tramitador),
///     luego qué (los datos) y al final las reglas de negocio del parte.
/// </summary>
/// <param name="repository">Almacén de partes, para las consultas.</param>
/// <param name="tallerTransactions">Apertura y cierre de partes junto al estado del vehículo (RF-05).</param>
/// <param name="abrirParteValidator">Reglas de formato de la apertura.</param>
/// <param name="logger">Registro de operaciones del taller.</param>
public class ParteTallerService(
    IParteTallerRepository repository,
    ITallerTransactionsService tallerTransactions,
    IValidator<AbrirParteDto> abrirParteValidator,
    ILogger<ParteTallerService> logger,
    IHubContext<NotificacionesHub> hubContext,
    AppDbContextUsuarios usuariosContext,
    IVehiculoRepository vehiculoRepository,
    ICacheService? cacheService = null
) : IParteTallerService {
    public async Task<Result<ParteTallerDto, DomainError>> AbrirParteAsync(
        Trabajador tramitador, AbrirParteDto dto, CancellationToken ct = default) {
        var permiso = ComprobarTramitador(tramitador);
        if (permiso.IsFailure) return Result.Failure<ParteTallerDto, DomainError>(permiso.Error);

        var validacion = await abrirParteValidator.ValidateAsync(dto, ct);
        if (!validacion.IsValid) {
            var errores = validacion.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            return Result.Failure<ParteTallerDto, DomainError>(ParteTallerError.ValidacionConCampos(errores));
        }

        var nuevo = new ParteTaller {
            QuienLoTramita = tramitador.Id,
            VehiculoId = dto.VehiculoId,
            Descripcion = dto.Descripcion
        };

        // RF-05 y RF-08: el parte y el paso del vehículo a Mantenimiento van en una transacción.
        var abierto = await tallerTransactions.AbrirParteAsync(nuevo, ct);
        if (abierto.IsFailure) {
            logger.LogWarning("No se abrió el parte para el vehículo {VehiculoId}: {Error}", dto.VehiculoId,
                abierto.Error);
            return Result.Failure<ParteTallerDto, DomainError>(abierto.Error);
        }

        // La notificación sale solo tras el commit: nunca se avisa de un cambio revertido.
        var parte = abierto.Value;
        await RegistrarEventoTallerYLimpiarCacheAsync(
            parte.VehiculoId,
            TipoEvento.EntradaTaller,
            parte.Fecha,
            ct);
        await EnviarNotificacionAsync(
            NotificacionEventos.VehiculoEntradaTaller,
            new {
                parte.VehiculoId,
                parte.Descripcion,
                parte.Fecha
            });

        logger.LogInformation(
            "Parte {ParteId} abierto para el vehículo {VehiculoId} por el trabajador {TrabajadorId}",
            parte.Id, parte.VehiculoId, tramitador.Id);
        return Result.Success<ParteTallerDto, DomainError>(ParteTallerDto.Desde(parte));
    }

    public async Task<Result<ParteTallerDto, DomainError>> CerrarParteAsync(
        Guid parteId, Trabajador tramitador, CancellationToken ct = default) {
        var permiso = ComprobarTramitador(tramitador);
        if (permiso.IsFailure) return Result.Failure<ParteTallerDto, DomainError>(permiso.Error);

        // RF-05 y RF-08: el cierre y la vuelta del vehículo a Disponible van en una transacción.
        var cerrado = await tallerTransactions.CerrarParteAsync(parteId, ct);
        if (cerrado.IsFailure) {
            logger.LogWarning("No se cerró el parte {ParteId}: {Error}", parteId, cerrado.Error);
            return Result.Failure<ParteTallerDto, DomainError>(cerrado.Error);
        }

        var parte = cerrado.Value;
        var fechaSalida = DateTime.UtcNow;
        await RegistrarEventoTallerYLimpiarCacheAsync(
            parte.VehiculoId,
            TipoEvento.SalidaTaller,
            fechaSalida,
            ct);
        await EnviarNotificacionAsync(
            NotificacionEventos.VehiculoSalidaTaller,
            new {
                parte.VehiculoId,
                parte.Descripcion,
                Fecha = fechaSalida
            });

        logger.LogInformation(
            "Parte {ParteId} cerrado para el vehículo {VehiculoId} por el trabajador {TrabajadorId}",
            parte.Id, parte.VehiculoId, tramitador.Id);
        return Result.Success<ParteTallerDto, DomainError>(ParteTallerDto.Desde(parte));
    }

    public async Task<Result<ParteTallerDto, DomainError>> ObtenerPorIdAsync(
        Guid id, CancellationToken ct = default) {
        var parte = await repository.ObtenerPorIdAsync(id, ct);
        if (parte is null) return Result.Failure<ParteTallerDto, DomainError>(ParteTallerError.NotFound(id));
        return Result.Success<ParteTallerDto, DomainError>(ParteTallerDto.Desde(parte));
    }

    public async Task<Result<IReadOnlyList<ParteTallerDto>, DomainError>> ListarAbiertosAsync(
        CancellationToken ct = default) {
        var abiertos = await repository.ObtenerAbiertosAsync(ct);
        return Result.Success<IReadOnlyList<ParteTallerDto>, DomainError>(
            abiertos.Select(ParteTallerDto.Desde).ToList());
    }

    public async Task<Result<IReadOnlyList<ParteTallerDto>, DomainError>> ListarPorVehiculoAsync(
        string vehiculoId, CancellationToken ct = default) {
        var validacionVehiculo = ComprobarVehiculo(vehiculoId);
        if (validacionVehiculo.IsFailure)
            return Result.Failure<IReadOnlyList<ParteTallerDto>, DomainError>(validacionVehiculo.Error);

        var historial = await repository.ObtenerPorVehiculoAsync(vehiculoId, ct);
        return Result.Success<IReadOnlyList<ParteTallerDto>, DomainError>(historial.Select(ParteTallerDto.Desde)
            .ToList());
    }

    public async Task<Result<bool, DomainError>> TienePartesAbiertosAsync(
        string vehiculoId, CancellationToken ct = default) {
        var validacionVehiculo = ComprobarVehiculo(vehiculoId);
        if (validacionVehiculo.IsFailure) return Result.Failure<bool, DomainError>(validacionVehiculo.Error);

        var abierto = await repository.ObtenerAbiertoPorVehiculoAsync(vehiculoId, ct);
        return Result.Success<bool, DomainError>(abierto is not null);
    }

    /// <summary>
    ///     Comprueba quién tramita: solo un <c>Mecanico</c> activo abre y cierra partes (RF-08, RF-12).
    /// </summary>
    private static Result<bool, DomainError> ComprobarTramitador(Trabajador tramitador) {
        if (tramitador.Tipo != TipoTrabajador.Mecanico)
            return Result.Failure<bool, DomainError>(ParteTallerError.SoloMecanico(tramitador.Id));
        if (!tramitador.Activo || tramitador.IsDeleted)
            return Result.Failure<bool, DomainError>(TrabajadorError.TrabajadorInactivo(tramitador.Id));
        return Result.Success<bool, DomainError>(true);
    }

    /// <summary>Comprueba que la consulta traiga un vehículo identificado.</summary>
    private static Result<bool, DomainError> ComprobarVehiculo(string vehiculoId) {
        if (string.IsNullOrWhiteSpace(vehiculoId))
            return Result.Failure<bool, DomainError>(
                ParteTallerError.ValidacionConCampos(new Dictionary<string, string[]> {
                    [nameof(vehiculoId)] = ["El vehículo es obligatorio"]
                }));
        return Result.Success<bool, DomainError>(true);
    }

    private async Task EnviarNotificacionAsync<T>(
        string nombreEvento,
        T datos) {
        try {
            await hubContext.SendToTrabajadoresAsync(
                nombreEvento,
                datos,
                CancellationToken.None);
        }
        catch (Exception ex) {
            logger.LogError(
                ex,
                "No se pudo enviar la notificación SignalR {NombreEvento}",
                nombreEvento);
        }
    }

    /// <summary>
    ///     Registra en PostgreSQL un evento analítico de entrada o salida del taller e invalida la caché afectada (RNF-02).
    /// </summary>
    private async Task RegistrarEventoTallerYLimpiarCacheAsync(string vehiculoId, TipoEvento tipo, DateTime fecha,
        CancellationToken ct) {
        var vehiculo = await vehiculoRepository.GetById(vehiculoId);

        if (vehiculo is null)
            throw new InvalidOperationException($"No se encontró el vehículo {vehiculoId} al registrar {tipo}.");

        var evento = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = null,
            VehiculoId = vehiculo.Id,
            Tipo = tipo,
            Fecha = fecha,
            Marca = vehiculo.Marca,
            Modelo = vehiculo.Modelo,
            TipoCategoria = vehiculo.Carroceria.ToString()
        };

        usuariosContext.Eventos.Add(evento);
        await usuariosContext.SaveChangesAsync(ct);

        if (cacheService is not null) {
            try {
                await cacheService.RemoveAsync($"vehiculo:id:{vehiculo.Id}");
                await cacheService.RemoveAsync($"vehiculo:matricula:{vehiculo.Matrícula}");
                await cacheService.RemoveByTagAsync("disponibilidad");
            }
            catch (Exception ex) {
                logger.LogWarning(ex, "No se pudo invalidar caché tras {TipoEvento} para vehículo {VehiculoId}",
                    tipo, vehiculoId);
            }
        }

        logger.LogInformation("Evento analítico {TipoEvento} registrado para el vehículo {VehiculoId}", tipo,
            vehiculoId);
    }
}