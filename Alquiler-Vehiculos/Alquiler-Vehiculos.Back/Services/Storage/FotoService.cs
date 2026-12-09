using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Validators.Storage;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Storage;

public class FotoService(
    FileValidator validador,
    IFotoRepositoryRefactor repository,
    IStorageService storageService,
    ILogger<FotoService> logger) : IFotoService
{
    /// <inheritdoc/>
    public async Task<Result<Foto, DomainError>> Create(FotoCreateDto dto)
    {
        // FluentValidation lanza excepción con un modelo nulo: se responde con el mismo 400 que daría el validador.
        if (dto.Archivo is null)
        {
            logger.LogInformation("Alta de foto rechazada: no se ha enviado ningún archivo");
            return ValidationError.WithFieldErrors(new Dictionary<string, string[]>
            {
                ["archivo"] = ["Debe proporcionar una imagen con contenido."]
            });
        }

        var validationResult = await validador.ValidateAsync(dto.Archivo);
        if (!validationResult.IsValid)
        {
            logger.LogInformation("Archivo {OriginalName} rechazado por validación: {Errores}",
                dto.Archivo?.FileName, validationResult.ToString(" | "));
            // FileValidator valida el IFormFile entero, así que sus errores no traen un nombre de campo
            // útil: se agrupan bajo «archivo» para que el cliente sepa qué corregir.
            return ValidationError.WithFieldErrors(new Dictionary<string, string[]>
            {
                ["archivo"] = validationResult.Errors.Select(e => e.ErrorMessage).Distinct().ToArray()
            });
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
        if (foto is null || !foto.Activo || foto.DeletedAt is not null) return FotoError.FotoNotFound(key);
        return foto;
    }

    /// <inheritdoc/>
    public async Task<Result<Foto, DomainError>> GetHistoricoById(string key)
    {
        var foto = await repository.GetById(key);
        return foto is null ? FotoError.FotoNotFound(key) : foto;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Foto>> GetAll()
    {
        // Listado público: las fotos dadas de baja no se muestran, igual que en GetById.
        var fotos = await repository.GetAll();
        return fotos.Where(f => f.Activo && f.DeletedAt is null).ToList();
    }

    /// <inheritdoc/>
    public async Task<Result<bool, DomainError>> SoftDelete(string key)
    {
        // RF-48: una foto que usa un vehículo, aunque esté retirado, no se da de baja por esta vía.
        if (await repository.IsReferencedByVehicle(key))
        {
            logger.LogWarning("Baja de la foto {Nombre} rechazada: la usa un vehículo", key);
            return FotoError.FotoReferenciada(key);
        }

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
            logger.LogWarning("No se pudo borrar el registro de la foto {Nombre}", key);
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
