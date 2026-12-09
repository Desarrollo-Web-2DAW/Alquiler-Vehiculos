using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Storage;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.StorageRefact;

/// <summary>
/// Gestiona fotos como entidades inmutables: una foto se crea, se consulta,
/// se da de baja o se restaura, pero nunca se modifica. Cambiar la foto de un
/// recurso consiste en crear una nueva y retirar la anterior.
/// </summary>
public interface IFotoServiceRefactor
{
    /// <summary>Valida el archivo, lo guarda en disco y persiste su registro.</summary>
    Task<Result<Foto, DomainError>> Create(FotoCreateDto dto);

    /// <summary>Obtiene una foto activa por su nombre.</summary>
    Task<Result<Foto, DomainError>> GetById(string key);

    /// <summary>Obtiene todas las fotos.</summary>
    Task<IEnumerable<Foto>> GetAll();

    /// <summary>Da de baja lógica una foto. El fichero se conserva.</summary>
    Task<Result<bool, DomainError>> SoftDelete(string key);

    /// <summary>Reactiva una foto dada de baja.</summary>
    Task<Result<Foto, DomainError>> Restore(string key);

    /// <summary>
    /// Deshace una creación: borra el fichero y el registro de una foto recién creada.
    /// Es idempotente: si la foto ya no existe, devuelve éxito.
    /// </summary>
    Task<Result<bool, DomainError>> Compensacion(string key);
}
