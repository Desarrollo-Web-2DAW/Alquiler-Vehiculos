using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Repositories.Common;
using Alquiler_Vehiculos.Services.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Reserva.Extra;

/// <summary>
/// Define las operaciones de gestión del catálogo de extras,
/// incluyendo consultas, creación, actualización, bajas y restauración.
/// </summary>
public interface IExtraService : ICrudService<CreateExtraDto, UpdateExtraDto, ExtraDto, long>
{
    /// <summary>
    /// Obtiene un extra por su nombre.
    /// </summary>
    /// <param name="nombre">Nombre del extra.</param>
    Task<Result<ExtraDto, DomainError>> GetByNombre(string nombre);

    /// <summary>
    /// Obtiene todos los extras, incluidos los inactivos.
    /// </summary>
    Task<Result<IEnumerable<ExtraDto>, DomainError>> GetAllHistory();
    
    /// <summary>
    /// Elimina físicamente un extra de la base de datos.
    /// </summary>
    /// <param name="key">Identificador del extra.</param>
    Task<Result<bool, DomainError>> HardDelete(long key);

    /// <summary>
    /// Restaura un extra previamente dado de baja.
    /// </summary>
    /// <param name="key">Identificador del extra.</param>
    Task<Result<ExtraDto, DomainError>> Restore(long key);

}