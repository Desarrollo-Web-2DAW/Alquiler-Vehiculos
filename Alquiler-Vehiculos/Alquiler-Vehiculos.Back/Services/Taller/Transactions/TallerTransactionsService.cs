using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Taller;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Taller.Transactions;

/// <summary>
/// Casos de uso transaccionales del taller.
/// </summary>
/// <remarks>
/// <para>
/// Los partes (<see cref="IParteTallerRepository"/>) y los vehículos (<see cref="IVehiculoRepository"/>)
/// comparten el contexto del catálogo, así que <see cref="ITransactionManager"/> los envuelve en la
/// misma transacción: si cualquier paso falla, se revierte todo y no queda un parte abierto con el
/// vehículo Disponible, ni un vehículo en Mantenimiento sin parte.
/// </para>
/// <para>
/// Las reservas (<see cref="IReservaRepository"/>) viven en la base de usuarios y no entran en esa
/// transacción. Se consultan antes de cambiar el estado, para responder con el motivo, y otra vez
/// después del cambio y antes del commit, para detectar una reserva creada entre medias.
/// </para>
/// </remarks>
public sealed class TallerTransactionsService(
    IParteTallerRepository parteRepository,
    IVehiculoRepository vehiculoRepository,
    IReservaRepository reservaRepository,
    ITransactionManager transactionManager,
    ILogger<TallerTransactionsService> logger) : ITallerTransactionsService {

    /// <inheritdoc cref="ITallerTransactionsService.AbrirParteAsync" />
    public Task<Result<ParteTaller, DomainError>> AbrirParteAsync(ParteTaller parte, CancellationToken ct = default)
        => transactionManager.ExecuteAsync(async () => {
            var vehiculoId = parte.VehiculoId;
            logger.LogInformation("Abriendo parte de taller para el vehículo {VehiculoId}", vehiculoId);

            // ── Fase 1: validación (solo lectura) para responder con el motivo real ──
            var vehiculo = await vehiculoRepository.GetById(vehiculoId);
            if (vehiculo is null)
                return Result.Failure<ParteTaller, DomainError>(VehiculoError.NotFoundVehiculo(vehiculoId));

            if (!vehiculo.Activo || vehiculo.Estado != EstadoVehiculo.Disponible)
                return Result.Failure<ParteTaller, DomainError>(
                    await ErrorDeEntradaAlTallerAsync(vehiculoId, vehiculo.Estado, ct));

            if (await reservaRepository.VehiculoTieneReservasVivasAsync(vehiculoId))
                return Result.Failure<ParteTaller, DomainError>(ParteTallerError.VehiculoConReservasVivas(vehiculoId));

            // ── Fase 2: escritura dentro de la transacción ──
            // Compare-and-set: solo entra al taller si sigue Disponible en este instante.
            if (!await vehiculoRepository.CambiarEstado(vehiculoId, EstadoVehiculo.Disponible, EstadoVehiculo.Mantenimiento, ct)) {
                var actual = await vehiculoRepository.GetById(vehiculoId);
                return Result.Failure<ParteTaller, DomainError>(actual is null
                    ? VehiculoError.NotFoundVehiculo(vehiculoId)
                    : await ErrorDeEntradaAlTallerAsync(vehiculoId, actual.Estado, ct));
            }

            // El índice único parcial decide si ya había un parte abierto (RF-08).
            if (!await parteRepository.AgregarAsync(parte, ct))
                return Result.Failure<ParteTaller, DomainError>(ParteTallerError.ParteAbiertaExistente(vehiculoId));

            // Una reserva creada entre la fase 1 y el cambio de estado obliga a deshacerlo todo.
            if (await reservaRepository.VehiculoTieneReservasVivasAsync(vehiculoId))
                return Result.Failure<ParteTaller, DomainError>(ParteTallerError.VehiculoConReservasVivas(vehiculoId));

            return Result.Success<ParteTaller, DomainError>(parte);
        }, ct);

    /// <inheritdoc cref="ITallerTransactionsService.CerrarParteAsync" />
    /// <remarks>
    /// Si el vehículo no está en Mantenimiento (dato incoherente heredado, por ejemplo de
    /// cuando los partes vivían en memoria), el parte se cierra igualmente y no se toca el
    /// vehículo: dejar el parte abierto para siempre bloquearía su baja (RF-01) sin motivo.
    /// </remarks>
    public Task<Result<ParteTaller, DomainError>> CerrarParteAsync(Guid parteId, CancellationToken ct = default)
        => transactionManager.ExecuteAsync(async () => {
            logger.LogInformation("Cerrando parte de taller {ParteId}", parteId);

            var parte = await parteRepository.ObtenerPorIdAsync(parteId, ct);
            if (parte is null)
                return Result.Failure<ParteTaller, DomainError>(ParteTallerError.NotFound(parteId));

            if (parte.Estado != EstadoParte.Abierto)
                return Result.Failure<ParteTaller, DomainError>(ParteTallerError.YaCerrada(parteId));

            // RF-05: reparación terminada → Disponible. Compare-and-set desde Mantenimiento.
            if (!await vehiculoRepository.CambiarEstado(parte.VehiculoId, EstadoVehiculo.Mantenimiento, EstadoVehiculo.Disponible, ct))
                logger.LogWarning(
                    "El vehículo {VehiculoId} no estaba en Mantenimiento al cerrar el parte {ParteId}; se cierra el parte sin cambiar su estado",
                    parte.VehiculoId, parteId);

            parte.Estado = EstadoParte.Cerrado;
            await parteRepository.ActualizarAsync(parte, ct);

            return Result.Success<ParteTaller, DomainError>(parte);
        }, ct);

    /// <summary>
    /// Elige el motivo de rechazo de la entrada al taller: si el vehículo ya está en
    /// Mantenimiento por un parte abierto, ese es el motivo (RF-08); si no, su estado.
    /// </summary>
    private async Task<DomainError> ErrorDeEntradaAlTallerAsync(string vehiculoId, EstadoVehiculo estado, CancellationToken ct) {
        if (estado == EstadoVehiculo.Mantenimiento
            && await parteRepository.ObtenerAbiertoPorVehiculoAsync(vehiculoId, ct) is not null)
            return ParteTallerError.ParteAbiertaExistente(vehiculoId);

        return ParteTallerError.VehiculoNoDisponibleParaTaller(vehiculoId, estado.ToString());
    }
}
