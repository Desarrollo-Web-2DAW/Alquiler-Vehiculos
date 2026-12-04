using Alquiler_Vehiculos.Repositories.Common;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Repositories.Poliza;

/// <summary>Operaciones de persistencia de pólizas con baja lógica.</summary>
public interface IPolizaRepository : ICrud<PolizaModel, Guid> {
    /// <summary>Obtiene la póliza básica activa, no eliminada y con incremento diario cero.</summary>
    Task<PolizaModel?> GetBasica();
}
