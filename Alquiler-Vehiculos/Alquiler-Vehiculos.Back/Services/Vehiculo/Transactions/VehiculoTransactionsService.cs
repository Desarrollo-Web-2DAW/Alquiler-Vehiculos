using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Common;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using CSharpFunctionalExtensions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alquiler_Vehiculos.Services.Vehiculo.Transactions;

/// <summary>
/// Casos de uso transaccionales de Vehículo.
/// Delega el límite transaccional en <see cref="ITransactionManager"/> y traduce
/// la restricción de matrícula duplicada a un conflicto de dominio.
/// Los repositorios guardan cambios dentro del límite transaccional compartido.
/// </summary>
public sealed class VehiculoTransactionsService(
    IVehiculoRepository vehiculoRepository,
    IFotoRepository fotoRepository, // Legacy: solo lo usa UpdateAsync (VehiculoService antiguo)
    IFotoRepositoryRefactor fotoRepositoryRefactor,
    ITransactionManager transactionManager,
    ILogger<VehiculoTransactionsService> logger) : IVehiculoTransactionsService
{

    /// <inheritdoc cref="IVehiculoTransactionsService.RestoreAsync" />
    /// <remarks>
    /// Enfoque mixto de concurrencia: la fase 1 solo <b>lee</b> para responder con el
    /// estado real, y la garantía la da la fase 2, un <c>UPDATE ... WHERE Estado</c> que
    /// solo reactiva un vehículo retirado. Un vehículo reservado, alquilado o en
    /// mantenimiento no se libera por esta vía.
    /// </remarks>
    public Task<Result<VehiculoModel, DomainError>> RestoreAsync(string id, CancellationToken ct = default)
        => transactionManager.ExecuteAsync(async () =>
        {
            logger.LogInformation("Restaurando vehículo {Id}", id);
            
            var vehiculo = await vehiculoRepository.GetById(id);
            if (vehiculo is null)
            {
                return Result.Failure<VehiculoModel, DomainError>(VehiculoError.NotFoundVehiculo(id));
            }

            if (vehiculo.Activo || vehiculo.Estado != EstadoVehiculo.Retirado)
            {
                return Result.Failure<VehiculoModel, DomainError>(
                    VehiculoError.NoRetiradoParaRestaurar(vehiculo.Estado));
            }
            
            var restaurado = await vehiculoRepository.Restore(id);
            if (restaurado is null)
            {
                var ultimo = await vehiculoRepository.GetById(id);
                if (ultimo is null)
                {
                    return Result.Failure<VehiculoModel, DomainError>(VehiculoError.NotFoundVehiculo(id));
                }

                return Result.Failure<VehiculoModel, DomainError>(VehiculoError.NoRetiradoParaRestaurar(ultimo.Estado));
            }

            if (!string.IsNullOrEmpty(restaurado.FotoFk))
            {
                var fotoRestaurada = await fotoRepositoryRefactor.Restore(restaurado.FotoFk);
                if (fotoRestaurada == null)
                {
                    return Result.Failure<VehiculoModel, DomainError>(FotoError.NoSePudoRestaurar(restaurado.FotoFk));
                }
            }
            return Result.Success<VehiculoModel, DomainError>(restaurado);
        }, ct);

    /// <inheritdoc cref="IVehiculoTransactionsService.SoftDeleteAsync" />
    /// <remarks>
    /// La baja del vehículo es un compare-and-set (<c>UPDATE ... WHERE Activo AND Estado = Disponible</c>):
    /// si otro proceso lo reservó o cambió de estado entre las validaciones del servicio y esta
    /// escritura, no se toca ninguna fila. Si falla la baja de la foto, se revierte también la del vehículo.
    /// </remarks>
    public Task<Result<bool, DomainError>> SoftDeleteAsync(string id, CancellationToken ct = default)
        => transactionManager.ExecuteAsync(async () =>
        {
            logger.LogInformation("Dando de baja vehículo {Id}", id);

            var vehiculo = await vehiculoRepository.GetById(id);
            if (vehiculo is null)
                return Result.Failure<bool, DomainError>(VehiculoError.NotFoundVehiculo(id));

            if (!await vehiculoRepository.SoftDelete(id))
            {
                var ultimo = await vehiculoRepository.GetById(id);
                if (ultimo is null)
                    return Result.Failure<bool, DomainError>(VehiculoError.NotFoundVehiculo(id));

                return Result.Failure<bool, DomainError>(VehiculoError.NoDisponibleParaBaja(ultimo.Estado));
            }

            if (!string.IsNullOrEmpty(vehiculo.FotoFk) && !await fotoRepositoryRefactor.SoftDelete(vehiculo.FotoFk))
                return Result.Failure<bool, DomainError>(FotoError.NoSePudoDarDeBaja(vehiculo.FotoFk));

            return Result.Success<bool, DomainError>(true);
        }, ct);

}
