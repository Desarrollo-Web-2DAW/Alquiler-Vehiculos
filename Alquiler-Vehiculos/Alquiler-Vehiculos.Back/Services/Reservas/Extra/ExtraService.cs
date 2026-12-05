using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Reservas;
using Alquiler_Vehiculos.Mappers.Reservas.Extra;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Validators.Reservas.Extra;
using CSharpFunctionalExtensions;
using Serilog;

namespace Alquiler_Vehiculos.Services.Reservas.Extra;

public class ExtraService(
    IExtraRepository repository,
    ICacheService cache,
    CreateExtraValidator createExtraValidator,
    UpdateExtraValidator updateExtraValidator) : IExtraService
{
    private const string ExtraKey = "extra:";

    /// <inheritdoc cref="IExtraService.GetAll"/>
    public async Task<IEnumerable<ExtraDto>> GetAll()
    {
        Log.Debug("Consultando todos los extras activos");

        var lista = await repository.GetAll();

        Log.Information("Se han obtenido {Count} extras activos", lista.Count());

        return lista.Select(e => e.ToDto());
    }

    /// <inheritdoc cref="IExtraService.GetByNombre"/>
    public async Task<Result<ExtraDto, DomainError>> GetByNombre(string nombre)
    {
        Log.Debug("Consultando extra por nombre: {Nombre}", nombre);

        var existente = await repository.GetByNombre(nombre);

        if (existente == null)
        {
            Log.Warning("No se ha encontrado ningún extra con nombre {Nombre}", nombre);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(nombre)
            );
        }
        
        if (!existente.IsActive)
        {
            Log.Warning("El extra con el nombre: {Nombre} está inactivo", nombre);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaInactivo(existente.Id)
            );
        }

        Log.Information("Extra encontrado con nombre {Nombre} e ID {Id}", nombre, existente.Id);

        return Result.Success<ExtraDto, DomainError>(existente.ToDto());
    }

    /// <inheritdoc cref="IExtraService.GetAllHistory"/>
    public async Task<Result<IEnumerable<ExtraDto>, DomainError>> GetAllHistory()
    {
        Log.Debug("Consultando histórico completo de extras");

        var lista = await repository.GetHistorico();

        Log.Information("Se han obtenido {Count} extras del histórico", lista.Count());

        return Result.Success<IEnumerable<ExtraDto>, DomainError>(
            lista.Select(e => e.ToDto())
        );
    }

    /// <inheritdoc cref="IExtraService.Create"/>
    public async Task<Result<ExtraDto, DomainError>> Create(CreateExtraDto item)
    {
        Log.Debug("Iniciando creación de extra con nombre {Nombre}", item.Nombre);

        var validationResult = await createExtraValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Warning("Validación fallida al crear extra {Nombre}", item.Nombre);

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary()
            );

            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        if (await repository.ExistsByNombre(item.Nombre))
        {
            Log.Warning("No se puede crear el extra porque el nombre {Nombre} ya existe", item.Nombre);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaExiste(item.Nombre)
            );
        }

        var creado = await repository.Create(item.ToModel());

        Log.Information("Extra creado correctamente. ID: {Id}, Nombre: {Nombre}", creado.Id, creado.Nombre);

        return Result.Success<ExtraDto, DomainError>(creado.ToDto());
    }

    /// <inheritdoc cref="IExtraService.GetById"/>
    public async Task<Result<ExtraDto, DomainError>> GetById(Guid key)
    {
        Log.Debug("Consultando extra por Id: {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            Log.Warning("No se ha encontrado ningún extra con Id: {Id}", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }
        
        if (!existente.IsActive)
        {
            Log.Warning("El extra con el Id: {Id} está inactivo", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaInactivo(existente.Id)
            );
        }

        Log.Information("Extra encontrado con nombre {Nombre} e ID {Id}", existente.Nombre, key);

        return Result.Success<ExtraDto, DomainError>(existente.ToDto());
    }

    /// <inheritdoc cref="IExtraService.Update"/>
    public async Task<Result<ExtraDto, DomainError>> Update(UpdateExtraDto item, Guid key)
    {
        Log.Debug("Iniciando actualización del extra con ID {Id}", key);

        var validationResult = await updateExtraValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Warning("Validación fallida al actualizar el extra con ID {Id}", key);

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary()
            );

            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            Log.Warning("No se puede actualizar el extra {Id}: no existe", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }
        
        if (!existente.IsActive)
        {
            Log.Warning("No se puede actualizar el extra {Id}: está inactivo", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaInactivo(key)
            );
        }

        if (!string.Equals(item.Nombre, existente.Nombre, StringComparison.OrdinalIgnoreCase)
            && await repository.ExistsByNombre(item.Nombre, key))
        {
            Log.Warning("No se puede actualizar el extra {Id}: el nombre {Nombre} ya está registrado", key, item.Nombre);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaExiste(item.Nombre)
            );
        }

        var extra = existente with
        {
            Nombre = item.Nombre,
            Descripción = item.Descripción,
            PrecioBaseDia = item.PrecioBaseDia
        };

        var actualizado = await repository.Update(key, extra);

        if (actualizado == null)
        {
            Log.Warning("No se ha podido actualizar el extra {Id}: no se encuentra disponible", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);
        await cache.RemoveAsync(ExtraKey + actualizado.Nombre);

        Log.Information("Extra actualizado correctamente. ID: {Id}, Nombre: {Nombre}", key, actualizado.Nombre);

        return Result.Success<ExtraDto, DomainError>(actualizado.ToDto());
    }

    /// <inheritdoc cref="IExtraService.SoftDelete"/>
    public async Task<Result<bool, DomainError>> SoftDelete(Guid key)
    {
        Log.Debug("Iniciando baja lógica del extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            Log.Warning("No se puede realizar la baja lógica del extra {Id}: no existe", key);

            return Result.Failure<bool, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }
        
        if (!existente.IsActive)
        {
            Log.Warning("No se puede realizar la baja lógica del extra {Id}: ya está inactivo", key);

            return Result.Failure<bool, DomainError>(
                ExtraError.ExtraYaInactivo(key)
            );
        }

        if (!await repository.SoftDelete(key))
        {
            Log.Error("Error al realizar la baja lógica del extra con ID {Id}", key);

            return Result.Failure<bool, DomainError>(
                ExtraError.BorradoError()
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);

        Log.Information("Extra dado de baja lógicamente. ID: {Id}, Nombre: {Nombre}", key, existente.Nombre);

        return Result.Success<bool, DomainError>(true);
    }

   /// <inheritdoc cref="IExtraService.HardDelete"/>
    public async Task<Result<bool, DomainError>> HardDelete(Guid key)
    {
        Log.Warning("Iniciando eliminación física del extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            Log.Warning("No se puede eliminar físicamente el extra {Id}: no existe", key);

            return Result.Failure<bool, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        if ( await repository.ExtraTieneReservasReferenciadas(key))
        {
            if (existente.IsActive)
            {
                Log.Information("El extra con ID {Id} está activo pero tiene reservas asociadas. Realizando baja lógica en su lugar.", key);
                return await SoftDelete(key);
            }

            Log.Warning("No se puede eliminar físicamente el extra con ID {Id}: está inactivo y contiene reservas referenciadas.", key);
            
            return Result.Failure<bool, DomainError>(
                ExtraError.ExtraTieneReservasReferenciadas(key));
        }

        Log.Information("El extra con ID {Id} no tiene reservas asociadas. Procediendo a eliminación física.", key);

        if (!await repository.HardDelete(key))
        {
            Log.Error("Error crítico en el repositorio al realizar la eliminación física del extra con ID {Id}", key);

            return Result.Failure<bool, DomainError>(
                ExtraError.BorradoError()
            );
        }

        // Limpieza de caché
        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);

        Log.Warning("Extra eliminado físicamente con éxito. ID: {Id}, Nombre: {Nombre}", key, existente.Nombre);

        return Result.Success<bool, DomainError>(true);
    }

    /// <inheritdoc cref="IExtraService.Restore"/>
    public async Task<Result<ExtraDto, DomainError>> Restore(Guid key)
    {
        Log.Debug("Iniciando restauración del extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            Log.Warning("No se puede restaurar el extra {Id}: no se encuentra en el histórico", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        if (existente.IsActive)
        {
            Log.Warning("No se puede restaurar el extra {Id}: ya se encuentra activo", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaActivo(key)
            );
        }

        var restaurado = await repository.Restore(key);

        if (restaurado == null)
        {
            Log.Error("No se ha podido completar la restauración del extra con ID {Id}", key);

            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + restaurado.Nombre);

        Log.Information("Extra restaurado correctamente. ID: {Id}, Nombre: {Nombre}", key, restaurado.Nombre);

        return Result.Success<ExtraDto, DomainError>(restaurado.ToDto());
    }
}
