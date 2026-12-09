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
    /// <inheritdoc/>
    public async Task<Result<Foto, DomainError>> Create(FotoCreateDto dto)
    {
        var validationResult = await validador.ValidateAsync(dto.Archivo);
        if (!validationResult.IsValid)
        {
            logger.LogInformation("Archivo {OriginalName} rechazado por validación: {Errores}",
                dto.Archivo?.FileName, validationResult.ToString(" | "));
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
            var creada = await repository.Create(fotoModel);
            logger.LogInformation("Foto {Nombre} creada en {Ruta} ({Tamano} bytes)", creada.Nombre, creada.Ruta, creada.Tamano);
            return creada;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error al registrar la foto {Nombre}; se borra el fichero {Ruta}", fileName, rutaRelativa.Value);

            var borrado = await storageService.DeleteFileAsync(rutaRelativa.Value);
            if (borrado.IsFailure)
                logger.LogError("Fichero huérfano: {Ruta} sigue en disco sin registro de foto {Nombre}; requiere limpieza manual",
                    rutaRelativa.Value, fileName);

            return FotoError.NosePudoCrear(fileName);
        }
    }

    /// <inheritdoc/>
    public async Task<Result<Foto, DomainError>> GetById(string key)
    {
        var foto = await repository.GetById(key);
        return foto is null ? FotoError.FotoNotFound(key) : foto;
    }

    /// <inheritdoc/>
    public Task<IEnumerable<Foto>> GetAll() => repository.GetAll();

    /// <inheritdoc/>
    public async Task<Result<bool, DomainError>> SoftDelete(string key)
    {
        // El repositorio devuelve false solo cuando la foto no existe.
        if (!await repository.SoftDelete(key))
        {
            logger.LogWarning("No se pudo dar de baja la foto {Nombre}: no existe", key);
            return FotoError.FotoNotFound(key);
        }

        logger.LogInformation("Foto {Nombre} dada de baja (el fichero se conserva)", key);
        return true;
    }

    /// <inheritdoc/>
    public async Task<Result<Foto, DomainError>> Restore(string key)
    {
        var result = await repository.Restore(key);
        if (result is null)
        {
            logger.LogWarning("No se pudo restaurar la foto {Nombre}: no existe", key);
            return FotoError.FotoNotFound(key);
        }

        logger.LogInformation("Foto {Nombre} restaurada", key);
        return result;
    }

    /// <inheritdoc/>
    public async Task<Result<bool, DomainError>> Compensacion(string key)
    {
        var foto = await repository.GetById(key);
        if (foto is null)
        {
            logger.LogDebug("Borrado físico de la foto {Nombre} omitido: no existe", key);
            return true;
        }

        logger.LogInformation("Borrando físicamente la foto {Nombre} (registro y fichero {Ruta})", key, foto.Ruta);
        
        var borradoRegistro = await repository.HardDelete(key);
        if (!borradoRegistro)
        {
            logger.LogWarning("No se pudo borrar el registro de la foto {Nombre}; el fichero {Ruta} se conserva", key, foto.Ruta);
            return FotoError.NoSePudoDarDeBaja(key);
        }

        var borradoArchivo = await storageService.DeleteFileAsync(foto.Ruta);
        if (borradoArchivo.IsFailure)
        {
            logger.LogError("Fichero huérfano: registro de la foto {Nombre} borrado, pero el fichero {Ruta} sigue en disco; requiere limpieza manual",
                key, foto.Ruta);
            return borradoArchivo.Error;
        }

        logger.LogInformation("Foto {Nombre} borrada físicamente (registro y fichero)", key);
        return true;
    }
}
