using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Reserva.Extra;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Reserva;
using Alquiler_Vehiculos.Mappers.Extra;
using Alquiler_Vehiculos.Repositories.Reserva.Extra;
using Alquiler_Vehiculos.Validators.Reservas.Extra;
using CSharpFunctionalExtensions;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Alquiler_Vehiculos.Services.Reserva.Extra;

public class ExtraService(
    IExtraRepository repository,
    ICacheService cache,
    CreateExtraValidator createExtraValidator,
    UpdateExtraValidator updateExtraValidator) : IExtraService
{
    private const string ExtraKey = "extra:";

    /// <inheritdoc cref="IExtraService.GetAll"/>
    public async Task<Result<IEnumerable<ExtraDto>, DomainError>> GetAll()
    {
        Log.Debug("Consultando todos los extras activos");

        var lista = await repository.GetAll();

        return Result.Success<IEnumerable<ExtraDto>, DomainError>(
            lista.Select(e => e.ToDto())
        );
    }

    /// <inheritdoc cref="IExtraService.GetByNombre"/>
    public async Task<Result<ExtraDto, DomainError>> GetByNombre(string nombre)
    {
        Log.Debug("Consultando extra por nombre: {Nombre}", nombre);

        var existente = await repository.GetByNombre(nombre);

        if (existente == null)
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(nombre)
            );

        var dto = existente.ToDto();

        return Result.Success<ExtraDto, DomainError>(dto);
    }

    /// <inheritdoc cref="IExtraService.GetAllHistory"/>
    public async Task<Result<IEnumerable<ExtraDto>, DomainError>> GetAllHistory()
    {
        Log.Debug("Consultando histórico de extras");

        var lista = await repository.GetHistorico();

        return Result.Success<IEnumerable<ExtraDto>, DomainError>(
            lista.Select(e => e.ToDto())
        );
    }

    /// <inheritdoc cref="IExtraService.Create"/>
    public async Task<Result<ExtraDto, DomainError>> Create(CreateExtraDto item)
    {
        Log.Debug("Creando extra con nombre {Nombre}", item.Nombre);

        var validationResult = await createExtraValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Information("El extra contiene datos no válidos");

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary()
            );

            return ValidationError.WithFieldErrors(errorsDictionary);
        }
        
        if (await repository.ExistsByNombre(item.Nombre))
        {
            Log.Information("Ya existe un extra con el nombre: {Nombre}", item.Nombre);
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaExiste(item.Nombre)
            );
        }

        var creado = await repository.Create(item.ToModel());

        Log.Information("Extra creado correctamente con ID {Id}", creado.Id);

        return Result.Success<ExtraDto, DomainError>(creado.ToDto());
    }

    /// <inheritdoc cref="DbLoggerCategory.Update"/>
    public async Task<Result<ExtraDto, DomainError>> Update(UpdateExtraDto item, long key)
    {
        Log.Debug("Actualizando extra con ID {Id}", key);

        var validationResult = await updateExtraValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Information("El extra contiene datos no válidos");

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary()
            );

            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }
        
        if (!string.Equals(item.Nombre, existente.Nombre, StringComparison.OrdinalIgnoreCase)
            && await repository.ExistsByNombre(item.Nombre, key))
        {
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
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }
        
        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);
        await cache.RemoveAsync(ExtraKey + actualizado.Nombre);

        Log.Information("Extra {Id} actualizado correctamente", key);

        return Result.Success<ExtraDto, DomainError>(actualizado.ToDto());
    }

    /// <inheritdoc cref="IExtraService.SoftDelete"/>
    public async Task<Result<bool, DomainError>> SoftDelete(long key)
    {
        Log.Debug("Realizando baja lógica del extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            return Result.Failure<bool, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        if (!await repository.SoftDelete(key))
        {
            return Result.Failure<bool, DomainError>(
                ExtraError.BorradoError()
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);

        Log.Information("Extra {Id} eliminado lógicamente", key);

        return Result.Success<bool, DomainError>(true);
    }

    /// <inheritdoc cref="IExtraService.HardDelete"/>
    public async Task<Result<bool, DomainError>> HardDelete(long key)
    {
        Log.Warning("Realizando borrado físico del extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            return Result.Failure<bool, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        if (!await repository.HardDelete(key))
        {
            return Result.Failure<bool, DomainError>(
                ExtraError.BorradoError()
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + existente.Nombre);

        Log.Warning("Extra {Id} eliminado físicamente", key);

        return Result.Success<bool, DomainError>(true);
    }

    /// <inheritdoc cref="IExtraService.Restore"/>
    public async Task<Result<ExtraDto, DomainError>> Restore(long key)
    {
        Log.Debug("Restaurando extra con ID {Id}", key);

        var existente = await repository.GetById(key);

        if (existente == null)
        {
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        if (existente.IsActive)
        {
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.ExtraYaActivo(key)
            );
        }

        var restaurado = await repository.Restore(key);

        if (restaurado == null)
        {
            return Result.Failure<ExtraDto, DomainError>(
                ExtraError.NotFoundExtra(key)
            );
        }

        await cache.RemoveAsync(ExtraKey + key);
        await cache.RemoveAsync(ExtraKey + restaurado.Nombre);

        Log.Information("Extra {Id} restaurado correctamente", key);

        return Result.Success<ExtraDto, DomainError>(restaurado.ToDto());
    }
}
