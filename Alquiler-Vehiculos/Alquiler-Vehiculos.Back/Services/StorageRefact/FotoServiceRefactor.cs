using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Validators.Storage;
using CSharpFunctionalExtensions;
using Serilog;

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
            var result = await repository.Create(fotoModel);
            return result;
        }
        catch (Exception e)
        {
            logger.LogError(e, "Error al guardar los datos de la fotografía");

            await storageService.DeleteFileAsync(rutaRelativa.Value);

            return StorageError.ErrorGuardando();
        }
    }

    public async Task<Result<Foto, DomainError>> GetById(string key)
    {
        var foto = await repository.GetById(key);
        if(foto == null) return FotoError.FotoNotFound(key);
        return foto;

    }

    public async Task<Result<bool, DomainError>> SoftDelete(string key)
    {
        var foto = await repository.GetById(key);
        if(foto == null) return FotoError.FotoNotFound(key);

        var result = await repository.SoftDelete(key);
        if (!result) return FotoError.NoSePudoDarDeBaja(key);
        return result;
    }
    
   public async Task<Result<Foto, DomainError>> Update(FotoUpdateDto item, string key)
   {
       if (item.Archivo == null) return item.FotoAntigua;

       // 1. Validar nuevo archivo.
       var validationResult = await validador.ValidateAsync(item.Archivo);

       if (!validationResult.IsValid)
       {
           logger.LogInformation("El archivo proporcionado no es válido");
           var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
           return ValidationError.WithFieldErrors(errorsDictionary);
       }

       // 2. Guardar nuevo archivo físicamente.
       var rutaRelativa = await storageService.SaveFileAsync(item.Archivo, item.FolderName);
       if (rutaRelativa.IsFailure) return rutaRelativa.Error;
       var fileName = storageService.GetFileName(rutaRelativa.Value);
       var rutaAntigua = item.FotoAntigua.Ruta;

       // 3. Preparar fotografía actualizada.
       var fotoActualizada = item.FotoAntigua with
       {
           Nombre = fileName,
           Ruta = rutaRelativa.Value,
           Extension = Path.GetExtension(fileName).ToLowerInvariant(),
           Tamano = item.Archivo.Length
       };

       try
       {
           // 4. Actualizar base de datos.
           var result = await repository.Update(key, fotoActualizada);

           // 5. Eliminar archivo físico anterior.
           var eliminacion = await storageService.DeleteFileAsync(rutaAntigua);

           if (eliminacion.IsFailure)
           {
               logger.LogWarning("No se pudo eliminar la fotografía anterior: {Ruta}", rutaAntigua);
           }

           return result;
       }
       catch (Exception ex)
       {
           logger.LogError(ex, "Error al actualizar la fotografía {FotoId}", key);
           await storageService.DeleteFileAsync(rutaRelativa.Value);
           return StorageError.ErrorGuardando();
       }
   }

    public Task<IEnumerable<Foto>> GetAll()
    {
        return repository.GetAll();
    }
    
    public async Task<Result<Foto, DomainError>> Restore(string key)
    {
        var result = await repository.Restore(key);
        return result == null ? FotoError.FotoNotFound(key) : result;
    }
}