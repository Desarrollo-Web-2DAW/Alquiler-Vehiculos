using Alquiler_Vehiculos.Repositories.Common;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Repositories.Poliza;

/// <summary>Operaciones de persistencia de pólizas con baja lógica.</summary>
public interface IPolizaRepository : ICrud<PolizaModel, long> {
}
