using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Storage;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Storage;

/// <summary>Subida, consulta y baja lógica de fotografías del catálogo (RF-48).</summary>
public interface IFotoService {
    /// <summary>
    /// Valida y escribe el fichero sin crear su registro. Un fichero ausente o no válido
    /// devuelve <c>ValidationError</c> (400) con los motivos bajo la clave <c>archivo</c>.
    /// </summary>
    Task<Result<Foto, DomainError>> PrepareAsync(
        IFormFile? archivo, string folderName = "vehiculos", CancellationToken ct = default);
    Task<Result<bool, DomainError>> DeletePreparedFileAsync(
        string nombre, string folderName = "vehiculos");
    /// <summary>Valida, escribe y registra el fichero; mismas reglas que <see cref="PrepareAsync"/>.</summary>
    Task<Result<Foto, DomainError>> Create(
        IFormFile? archivo, string folderName = "vehiculos", CancellationToken ct = default);
    Task<IEnumerable<Foto>> GetAll();
    Task<Result<Foto, DomainError>> GetById(string nombre);
    Task<Result<Foto, DomainError>> GetHistoricoById(string nombre);
    Task<Result<bool, DomainError>> SoftDelete(string nombre);
}