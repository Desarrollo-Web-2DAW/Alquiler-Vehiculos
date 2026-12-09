using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Vehiculo;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Vehiculo.Transactions;

/// <summary>
/// Casos de uso transaccionales de la entidad Vehículo.
/// </summary>
public interface IVehiculoTransactionsService {
    /// <summary>Restaura un vehículo retirado y su foto asociada.</summary>
    Task<Result<VehiculoModel, DomainError>> RestoreAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// Da de baja lógica un vehículo disponible y su foto asociada en una única transacción:
    /// o se dan de baja los dos, o ninguno.
    /// </summary>
    Task<Result<bool, DomainError>> SoftDeleteAsync(string id, CancellationToken ct = default);
}
