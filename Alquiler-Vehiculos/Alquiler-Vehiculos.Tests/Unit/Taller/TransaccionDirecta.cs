using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Tests.Unit.Taller;

/// <summary>
/// Doble de <see cref="ITransactionManager"/> para tests unitarios: ejecuta la operación sin
/// abrir transacción. La reversión real se prueba en integración con PostgreSQL.
/// </summary>
internal sealed class TransaccionDirecta : ITransactionManager {
    /// <summary>Número de operaciones ejecutadas, para comprobar que se pasó por aquí.</summary>
    public int Ejecuciones { get; private set; }

    public Task<Result<T, DomainError>> ExecuteAsync<T>(
        Func<Task<Result<T, DomainError>>> operation, CancellationToken ct = default) {
        Ejecuciones++;
        return operation();
    }
}
