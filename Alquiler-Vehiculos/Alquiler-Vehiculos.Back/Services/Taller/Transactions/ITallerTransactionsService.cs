using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Taller;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Taller.Transactions;

/// <summary>
/// Casos de uso transaccionales del taller (RF-05, RF-08): el parte y el estado del vehículo
/// cambian juntos o no cambia ninguno.
/// </summary>
public interface ITallerTransactionsService {
    /// <summary>
    /// Abre el parte y pasa el vehículo de Disponible a Mantenimiento en una sola transacción.
    /// </summary>
    /// <param name="parte">Parte nuevo, ya validado y con su tramitador.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>
    /// El parte abierto, o un error: 404 si el vehículo no existe; 409 si no está Disponible,
    /// tiene reservas vivas o ya tiene un parte abierto.
    /// </returns>
    Task<Result<ParteTaller, DomainError>> AbrirParteAsync(ParteTaller parte, CancellationToken ct = default);

    /// <summary>
    /// Cierra el parte y devuelve el vehículo de Mantenimiento a Disponible en una sola transacción.
    /// </summary>
    /// <param name="parteId">Identificador del parte.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>El parte cerrado, o un error: 404 si no existe; 409 si ya estaba cerrado.</returns>
    Task<Result<ParteTaller, DomainError>> CerrarParteAsync(Guid parteId, CancellationToken ct = default);
}
