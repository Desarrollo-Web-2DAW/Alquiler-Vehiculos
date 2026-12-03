using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Services.Common;

namespace Alquiler_Vehiculos.Services.Poliza;

/// <summary>Operaciones CRUD de pólizas con activación, desactivación y baja lógica.</summary>
/// <remarks>Las consultas incluyen las pólizas desactivadas, pero no las eliminadas.</remarks>
public interface IPolizaService : ICrudService<CreatePolizaDto, UpdatePolizaDto, PolizaDto, Guid> { }
