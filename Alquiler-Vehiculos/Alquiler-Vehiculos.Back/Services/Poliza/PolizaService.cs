using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Poliza;
using Alquiler_Vehiculos.Mappers.Poliza;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Validators.Poliza;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Poliza;

/// <summary>
/// Validación, mapeo y caché del catálogo de pólizas.
/// </summary>
public class PolizaService(
    IPolizaRepository repository,
    ICacheService cache,
    CreatePolizaValidator createPolizaValidator,
    UpdatePolizaValidator updatePolizaValidator,
    ILogger<PolizaService> logger
    ) : IPolizaService {
    
    private string PolizaKey => "poliza:";

    /// <inheritdoc cref="IPolizaService.GetAll" />
    public async Task<IEnumerable<PolizaDto>> GetAll() {
        logger.LogDebug("Consultando todas las pólizas");
        var lista = await repository.GetAll();
        return lista.Select(p => p.ToDto());
    }

    /// <inheritdoc cref="IPolizaService.GetById" />
    public async Task<Result<PolizaDto, DomainError>> GetById(Guid key) {
        logger.LogDebug("Consultando póliza con ID {Id}", key);
        var cached = await cache.GetAsync<PolizaDto>(PolizaKey + key);
        if (cached != null) return Result.Success<PolizaDto, DomainError>(cached);

        var poliza = await repository.GetById(key);
        if (poliza == null) return Result.Failure<PolizaDto, DomainError>(PolizaError.NotFoundPoliza(key));

        var dto = poliza.ToDto();
        await cache.SetAsync(PolizaKey + key, dto);
        return Result.Success<PolizaDto, DomainError>(dto);
    }

    /// <inheritdoc cref="IPolizaService.Create" />
    public async Task<Result<PolizaDto, DomainError>> Create(CreatePolizaDto item) {
        logger.LogDebug("Creando póliza con nombre {Nombre}", item.Nombre);
        var validationResult = await createPolizaValidator.ValidateAsync(item);
        if (!validationResult.IsValid) {
            logger.LogInformation("La póliza contiene datos no válidos");
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var poliza = item.ToPoliza();
        var creada = await repository.Create(poliza);
        return Result.Success<PolizaDto, DomainError>(creada.ToDto());
    }

    /// <inheritdoc cref="IPolizaService.Update" />
    public async Task<Result<PolizaDto, DomainError>> Update(UpdatePolizaDto item, Guid key) {
        logger.LogDebug("Actualizando póliza con ID {Id}", key);
        var validationResult = await updatePolizaValidator.ValidateAsync(item);
        
        if (!validationResult.IsValid) {
            logger.LogInformation("La póliza contiene datos no válidos");
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var existente = await repository.GetById(key);
        if (existente == null) return Result.Failure<PolizaDto, DomainError>(PolizaError.NotFoundPoliza(key));
        if (existente.EsBasica && (!item.Activo || item.IncrementoDiario != 0m)) return Result.Failure<PolizaDto, DomainError>(PolizaError.PolizaBasicaProtegida());

        var poliza = existente with {
            Nombre = item.Nombre,
            Descripcion = item.Descripcion,
            IncrementoDiario = item.IncrementoDiario,
            Activo = item.Activo
        };

        var actualizada = await repository.Update(key, poliza);
        if (actualizada == null) return Result.Failure<PolizaDto, DomainError>(PolizaError.NotFoundPoliza(key));

        await cache.RemoveAsync(PolizaKey + key);
        return Result.Success<PolizaDto, DomainError>(actualizada.ToDto());
    }

    /// <inheritdoc cref="IPolizaService.SoftDelete" />
    public async Task<Result<bool, DomainError>> SoftDelete(Guid key) {
        logger.LogDebug("Borrado lógico de póliza con ID {Id}", key);

        var existente = await repository.GetById(key);
        if (existente is null || existente.IsDeleted) return PolizaError.NotFoundPoliza(key);
        if (existente.EsBasica) return Result.Failure<bool, DomainError>(PolizaError.PolizaBasicaProtegida());
        if (!await repository.SoftDelete(key)) return Result.Failure<bool, DomainError>(PolizaError.BorradoError());

        await cache.RemoveAsync(PolizaKey + key);
        return Result.Success<bool, DomainError>(true);
    }
}