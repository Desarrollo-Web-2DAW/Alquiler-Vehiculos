using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Storage;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Storage;

/// <summary>
/// Gestiona fotos como entidades inmutables: una foto se crea, se consulta,
/// se da de baja o se restaura, pero nunca se modifica. Cambiar la foto de un
/// recurso consiste en crear una nueva y retirar la anterior.
/// </summary>
public interface IFotoService
{
    /// <summary>Valida el archivo, lo guarda en disco y persiste su registro.</summary>
    Task<Result<Foto, DomainError>> Create(FotoCreateDto dto);

    /// <summary>
    /// Obtiene una foto activa por su nombre. Una foto dada de baja se trata como
    /// inexistente para el público; el personal la consulta con <see cref="GetHistoricoById"/>.
    /// </summary>
    Task<Result<Foto, DomainError>> GetById(string key);

    /// <summary>Obtiene una foto por su nombre, esté activa o dada de baja.</summary>
    Task<Result<Foto, DomainError>> GetHistoricoById(string key);

    /// <summary>Obtiene todas las fotos activas.</summary>
    Task<IEnumerable<Foto>> GetAll();

    /// <summary>
    /// Da de baja lógica una foto. El fichero se conserva. Se rechaza con FOTO_REFERENCIADA
    /// si algún vehículo, activo o retirado, la usa.
    /// </summary>
    Task<Result<bool, DomainError>> SoftDelete(string key);

    /// <summary>Reactiva una foto dada de baja.</summary>
    Task<Result<Foto, DomainError>> Restore(string key);

    /// <summary>
    /// Deshace una creación: borra el fichero y el registro de una foto recién creada.
    /// Es idempotente: si la foto ya no existe, devuelve éxito.
    /// </summary>
    Task<Result<bool, DomainError>> Compensacion(string key);
}
