using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Validators.Storage;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.StorageRefact;

public class FotoServiceRefactor(
    FileValidator validador,
    IFotoRepositoryRefactor repository,
    IStorageServiceRefactor storageService,
    ILogger<FotoServiceRefactor> logger) : IFotoServiceRefactor
{
    public async Task<Result<Foto, DomainError>> Create(FotoCreateDto dto)
    {
        var validationResult = await validador.ValidateAsync(dto.Archivo);
        if (!validationResult.IsValid)
        {
            logger.LogInformation("El archivo dado es incorrecto");
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var rutaRelativa = await storageService.SaveFileAsync(dto.Archivo, dto.FolderName);
        if (rutaRelativa.IsFailure) return rutaRelativa.Error;

        var fileName = storageService.GetFileName(rutaRelativa.Value);
        var fotoModel = new Foto
        {
            Nombre = fileName,
            Ruta = rutaRelativa.Value,
            Extension = Path.GetExtension(fileName).ToLowerInvariant(),
            Tamano = dto.Archivo.Length,
            Activo = true,
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            return await repository.Create(fotoModel);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error al guardar los datos de la fotografía {Nombre}", fileName);
            await storageService.DeleteFileAsync(rutaRelativa.Value);
            return StorageError.ErrorGuardando();
        }
    }

    public async Task<Result<Foto, DomainError>> GetById(string key)
    {
        var foto = await repository.GetById(key);
        return foto is null ? FotoError.FotoNotFound(key) : foto;
    }

    public Task<IEnumerable<Foto>> GetAll() => repository.GetAll();

    public async Task<Result<bool, DomainError>> SoftDelete(string key)
    {
        // El repositorio devuelve false solo cuando la foto no existe.
        if (!await repository.SoftDelete(key)) return FotoError.FotoNotFound(key);
        return true;
    }

    public async Task<Result<Foto, DomainError>> Restore(string key)
    {
        var result = await repository.Restore(key);
        return result is null ? FotoError.FotoNotFound(key) : result;
    }

    public async Task<Result<bool, DomainError>> Compensacion(string key)
    {
        var foto = await repository.GetById(key);
        if (foto is null) return true;

        // Primero el registro: si falla, el fichero sigue y la foto no queda apuntando a un archivo borrado.
        var borradoRegistro = await repository.HardDelete(key);
        if (!borradoRegistro) return FotoError.NoSePudoDarDeBaja(key);

        var borradoArchivo = await storageService.DeleteFileAsync(foto.Ruta);
        if (borradoArchivo.IsFailure)
        {
            logger.LogWarning("Registro de foto {Nombre} borrado, pero no el fichero {Ruta}", key, foto.Ruta);
            return borradoArchivo.Error;
        }

        return true;
    }
}
