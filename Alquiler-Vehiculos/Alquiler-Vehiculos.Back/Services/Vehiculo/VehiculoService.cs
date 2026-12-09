using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Query;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Mappers.Valoraciones;
using Alquiler_Vehiculos.Mappers.Vehiculo;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using Alquiler_Vehiculos.Repositories.Vehiculo.Concesionario;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Repositories.Vehiculo.Marca;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Query;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Vehiculo;
using CSharpFunctionalExtensions;
using Serilog;

namespace Alquiler_Vehiculos.Services.Vehiculo;

public class VehiculoService(
    IVehiculoRepository repository,
    IFotoService fotoService,
    IVehiculoTransactionsService transactionsService,
    ICacheService cache,
    CreateVehiculoValidator createVehiculoValidator,
    UpdateVehiculoValidator updateVehiculoValidator,
    IConcesionarioRepository concesionarioRepository,
    QueryRequestVehiculoValidator queryRequestVehiculoValidator,
    IMarcaRepository marcaRepository,
    IValoracionesRepository valoracionesRepository,
    IParteTallerService tallerService,
    IReservaRepository reservaRepository
) : IVehiculoService
{

    private const string ClaveVehiculo = "vehiculo:id:";
    private const string ClaveMatricula = "vehiculo:matricula:";
    private const string VehiculoFolder = "vehiculos";

    /// <inheritdoc cref="IVehiculoService.GetAll" />
    public async Task<IEnumerable<VehiculoDto>> GetAll()
    {
        Log.Debug("Consultando todos los vehículos");

        var lista = await repository.GetAll();

        return await MapearConValoracionesAsync(lista);
    }

    /// <inheritdoc cref="IVehiculoService.GetPaged" />
    public async Task<(IEnumerable<VehiculoDto> Items, int TotalItems)> GetPaged(
        int page,
        int pageSize)
    {
        Log.Debug(
            "Consultando vehículos página {Page} con tamaño {PageSize}",
            page, pageSize);

        var (items, totalItems) = await repository.GetPaged(page, pageSize);

        return (await MapearConValoracionesAsync(items), totalItems);
    }

    /// <summary>
    /// Mapea los vehículos a DTO incluyendo sus valoraciones.
    /// </summary>
    /// <remarks>
    /// Las consultas se hacen una tras otra a propósito: el repositorio de valoraciones comparte
    /// un único DbContext por petición y EF Core no admite operaciones concurrentes sobre él.
    /// </remarks>
    private async Task<List<VehiculoDto>> MapearConValoracionesAsync(IEnumerable<VehiculoModel> vehiculos)
    {
        var resultado = new List<VehiculoDto>();
        foreach (var vehiculo in vehiculos)
            resultado.Add(await IncluirValoracionesAsync(vehiculo.ToDto()));
        return resultado;
    }

    /// <inheritdoc cref="IVehiculoService.GetById" />
    public async Task<Result<VehiculoDto, DomainError>> GetById(string key)
    {
        Log.Debug("Consultando vehículo con ID {Id}", key);

        var cached = await cache.GetAsync<VehiculoDto>(ClaveVehiculo + key);
        if (cached is not null)
            return Result.Success<VehiculoDto, DomainError>(
                await IncluirValoracionesAsync(cached));

        var vehiculo = await repository.GetById(key);
        if (vehiculo is null)
        {
            return Result.Failure<VehiculoDto, DomainError>(VehiculoError.NotFoundVehiculo(key));
        }

        var dto = await IncluirValoracionesAsync(vehiculo.ToDto());
        await cache.SetAsync(ClaveVehiculo + key, dto);
        await cache.SetAsync(ClaveMatricula + vehiculo.Matrícula, dto);

        return Result.Success<VehiculoDto, DomainError>(dto);
    }


    /// <inheritdoc cref="IVehiculoService.GetByMatricula" />
    public async Task<Result<VehiculoDto, DomainError>> GetByMatricula(string matricula)
    {
        Log.Debug("Consultando vehículo con matricula {Matricula}", matricula);

        var cached = await cache.GetAsync<VehiculoDto>(ClaveMatricula + matricula);
        if (cached is not null)
            return Result.Success<VehiculoDto, DomainError>(
                await IncluirValoracionesAsync(cached));

        var vehiculo = await repository.GetByMatricula(matricula);
        if (vehiculo is null)
            return Result.Failure<VehiculoDto, DomainError>(VehiculoError.NotFoundVehiculoMatricula(matricula));

        var dto = await IncluirValoracionesAsync(vehiculo.ToDto());
        await cache.SetAsync(ClaveVehiculo + dto.Id, dto);
        await cache.SetAsync(ClaveMatricula + vehiculo.Matrícula, dto);

        return Result.Success<VehiculoDto, DomainError>(dto);
    }

    private async Task<VehiculoDto> IncluirValoracionesAsync(VehiculoDto vehiculo)
    {
        var valoraciones = await valoracionesRepository.GetByVehiculoId(vehiculo.Id);
        return vehiculo with
        {
            Valoraciones = valoraciones.Select(v => v.ToDto()).ToList()
        };
    }

    /// <inheritdoc cref="IVehiculoService.GetByFilters" />
    public async Task<Result<IEnumerable<QueryResponseVehiculoDto>, DomainError>> GetByFilters(
        QueryRequestVehiculoDto request, bool esAdmin = false)
    {
        Log.Debug("Consultando el catálogo de vehículos por filtros");

        var validationResult = await queryRequestVehiculoValidator.ValidateAsync(request);
        if (!validationResult.IsValid)
        {
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        HashSet<string>? ocupados = null;
        if (request.FechaRecogida.HasValue && request.FechaDevolucion.HasValue)
        {
            ocupados = await reservaRepository.FindVehiculosOcupadosAsync(
                request.FechaRecogida.Value, request.FechaDevolucion.Value);
        }

        var vehiculos = (await repository.GetByFilters(request)).Where(v => v.Activo);

        var grupos = vehiculos
            .GroupBy(v => new { v.Marca, v.Modelo, v.Carroceria })
            .Select(grupo => new QueryResponseVehiculoDto
            {
                Marca = grupo.Key.Marca,
                Modelo = grupo.Key.Modelo,
                Categoria = grupo.Key.Carroceria.ToString(),
                UnidadesTotales = grupo.Count(),
                UnidadesLibres = grupo.Count(v => EstaLibre(v, ocupados))
            });

        // Solo el administrador conserva también los grupos sin unidades libres.
        if (!esAdmin) grupos = grupos.Where(grupo => grupo.UnidadesLibres > 0);
        return Result.Success<IEnumerable<QueryResponseVehiculoDto>, DomainError>(grupos.ToList());
    }

    /// <summary>
    /// Indica si una unidad cuenta como libre en la consulta agrupada (RF-06).
    /// </summary>
    /// <param name="vehiculo">Unidad de la flota.</param>
    /// <param name="ocupados">
    /// IDs con reservas vivas en la franja pedida, o <c>null</c> si la consulta no lleva fechas.
    /// </param>
    /// <remarks>
    /// Sin fechas se pregunta por el momento actual: solo cuenta una unidad <c>Disponible</c>.
    /// Con fechas, el estado actual Reservado o EnAlquiler no impide estar libre en otra franja;
    /// lo que decide es que no tenga reservas que se solapen. Mantenimiento y Retirado excluyen
    /// siempre, con la misma regla que aplica el módulo de reservas.
    /// </remarks>
    private static bool EstaLibre(VehiculoModel vehiculo, HashSet<string>? ocupados) =>
        ocupados is null
            ? vehiculo.Activo && vehiculo.Estado == EstadoVehiculo.Disponible
            : vehiculo.Activo
              && vehiculo.Estado is not (EstadoVehiculo.Mantenimiento or EstadoVehiculo.Retirado)
              && !ocupados.Contains(vehiculo.Id);

    /// <inheritdoc cref="IVehiculoService.Create" />
    public async Task<Result<VehiculoDto, DomainError>> Create(CreateVehiculoDto item)
    {
        Log.Debug("Creando vehículo con matrícula {Matricula}", item.Matricula);

        var validationResult = await createVehiculoValidator.ValidateAsync(item);
        if (!validationResult.IsValid)
        {
            Log.Information("El vehículo contiene datos no válidos");
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        if (await repository.ExistByMatricula(item.Matricula))
        {
            return Result.Failure<VehiculoDto, DomainError>(VehiculoError.VehiculoYaExiste(item.Matricula));
        }

        if (!await concesionarioRepository.ExistById(item.Concesionario))
            return ValidationError.Create($"El concesionario con ID '{item.Concesionario}' no existe.");

        var catalogo = await ValidarMarcaModeloAsync(item.Marca, item.Modelo);
        if (catalogo.IsFailure) return catalogo.Error;

        var fotoCreada = await fotoService.Create(new FotoCreateDto(item.Foto!, VehiculoFolder));
        if (fotoCreada.IsFailure) return Result.Failure<VehiculoDto, DomainError>(fotoCreada.Error);

        var vehiculo = item.ToVehiculo(fotoCreada.Value);
        if (vehiculo.IsFailure)
        {
            await fotoService.Compensacion(fotoCreada.Value.Nombre);
            return Result.Failure<VehiculoDto, DomainError>(vehiculo.Error);
        }

        Result<VehiculoModel, DomainError> creado;
        try
        {
            creado = await repository.Create(vehiculo.Value);
            if (creado.IsFailure)
            {
                await fotoService.Compensacion(fotoCreada.Value.Nombre);
                return Result.Failure<VehiculoDto, DomainError>(creado.Error);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Falló la creación del vehículo {Matricula}; se deshace la foto {Nombre}",
                item.Matricula, fotoCreada.Value.Nombre);
            await fotoService.Compensacion(fotoCreada.Value.Nombre);
            throw;
        }

        var dto = creado.Value.ToDto();
        await cache.RemoveAsync(ClaveVehiculo + creado.Value.Id);
        await cache.RemoveAsync(ClaveMatricula + creado.Value.Matrícula);
        await cache.SetAsync(ClaveVehiculo + creado.Value.Id, dto);
        await cache.SetAsync(ClaveMatricula + creado.Value.Matrícula, dto);
        return Result.Success<VehiculoDto, DomainError>(dto);
    }

    /// <inheritdoc cref="IVehiculoService.Update" />
    public async Task<Result<VehiculoDto, DomainError>> Update(UpdateVehiculoDto item, string key)
    {
        Log.Debug("Actualizando vehículo con ID {Id}", key);

        var validationResult = await updateVehiculoValidator.ValidateAsync(item);
        if (!validationResult.IsValid)
        {
            Log.Information("El vehículo contiene datos no válidos");
            var errorsDictionary = new Dictionary<string, string[]>(validationResult.ToDictionary());
            return ValidationError.WithFieldErrors(errorsDictionary);
        }

        var vehiculoAntiguo = await repository.GetById(key);
        if (vehiculoAntiguo == null) return VehiculoError.NotFoundVehiculo(key);
        
        if (await concesionarioRepository.GetById(item.Concesionario) is null)
            return ValidationError.Create(
                $"El concesionario con ID '{item.Concesionario}' no existe o está dado de baja.");

        var catalogo = await ValidarMarcaModeloAsync(item.Marca, item.Modelo);
        if (catalogo.IsFailure) return catalogo.Error;
        
        if (item.Matricula != vehiculoAntiguo.Matrícula &&
            await repository.ExistByMatricula(item.Matricula))
            return VehiculoError.VehiculoYaExiste(item.Matricula);

        // Sin foto en la petición se conserva la actual: no se sube nada ni se borra nada.
        Foto? fotoNueva = null;
        if (item.Foto is not null)
        {
            var subida = await fotoService.Create(new FotoCreateDto(item.Foto, VehiculoFolder));
            if (subida.IsFailure) return Result.Failure<VehiculoDto, DomainError>(subida.Error);
            fotoNueva = subida.Value;
        }
        else
        {
            Log.Debug("Vehículo {Id} actualizado sin foto nueva: se conserva {Nombre}", key, vehiculoAntiguo.FotoFk);
        }

        var fotoFinal = fotoNueva ?? vehiculoAntiguo.Foto ?? new Foto { Nombre = vehiculoAntiguo.FotoFk };
        var mapeadoResult = item.ToVehiculoModel(fotoFinal);
        if (mapeadoResult.IsFailure)
        {
            await DescartarFotoNuevaAsync(fotoNueva);
            return Result.Failure<VehiculoDto, DomainError>(mapeadoResult.Error);
        }

        var vehiculo = mapeadoResult.Value;

        VehiculoModel? actualizado;
        try
        {
            actualizado = await repository.Update(key, vehiculo);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Falló la actualización del vehículo {Id}; se deshace la foto nueva {Nombre}", key, fotoNueva?.Nombre);
            await DescartarFotoNuevaAsync(fotoNueva);
            throw;
        }

        if (actualizado is null)
        {
            Log.Warning("No se actualizó el vehículo {Id}; se deshace la foto nueva {Nombre}", key, fotoNueva?.Nombre);
            await DescartarFotoNuevaAsync(fotoNueva);
            return VehiculoError.NoActualizable(key);
        }

        // Solo si se sustituyó la foto: la anterior ya no la usa nadie y se borra físicamente.
        if (fotoNueva is not null)
        {
            var bajaAnterior = await fotoService.Compensacion(vehiculoAntiguo.FotoFk);
            if (bajaAnterior.IsFailure)
                Log.Warning("Vehículo {Id} actualizado, pero no se pudo borrar su foto anterior {Nombre}: {Error}", key, vehiculoAntiguo.FotoFk, bajaAnterior.Error);
        }

        var dto = actualizado.ToDto();
        
        try
        {
            await cache.RemoveAsync(ClaveVehiculo + key);
            await cache.RemoveAsync(ClaveMatricula + vehiculoAntiguo.Matrícula);
            if (actualizado.Matrícula != vehiculoAntiguo.Matrícula)
                await cache.RemoveAsync(ClaveMatricula + actualizado.Matrícula);

            await cache.SetAsync(ClaveVehiculo + key, dto);
            await cache.SetAsync(ClaveMatricula + actualizado.Matrícula, dto);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Vehículo {Id} actualizado, pero no se pudo refrescar la caché", key);
        }

        return Result.Success<VehiculoDto, DomainError>(dto);
    }

    /// <summary>Borra la foto subida en esta petición, si la hay. Sin foto nueva no hay nada que deshacer.</summary>
    private async Task DescartarFotoNuevaAsync(Foto? fotoNueva)
    {
        if (fotoNueva is not null) await fotoService.Compensacion(fotoNueva.Nombre);
    }

    /// <inheritdoc cref="IVehiculoService.SoftDelete" />
    public async Task<Result<bool, DomainError>> SoftDelete(string key)
    {
        Log.Debug("Borrado lógico de vehículo con ID {Id}", key);

        var vehiculo = await repository.GetById(key);
        if (vehiculo == null) return VehiculoError.NotFoundVehiculo(key);

        if (vehiculo.Estado != EstadoVehiculo.Disponible) return VehiculoError.NoDisponibleParaBaja(vehiculo.Estado);

        var partesAbiertos = await tallerService.TienePartesAbiertosAsync(key);
        if (partesAbiertos.IsFailure) return partesAbiertos.Error;
        if (partesAbiertos.Value) return VehiculoError.VehiculoConPartesAbiertos(key);

        var tieneReserva = await reservaRepository.VehiculoTieneReservasVivasAsync(key);
        if (tieneReserva) return VehiculoError.VehiculoConReservasVivas(key);
        
        var result = await transactionsService.SoftDeleteAsync(key);
        if (result.IsFailure) return result.Error;
        
        try
        {
            await cache.RemoveAsync(ClaveVehiculo + key);
            await cache.RemoveAsync(ClaveMatricula + vehiculo.Matrícula);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Vehículo {Id} dado de baja, pero no se pudo limpiar la caché", key);
        }

        return Result.Success<bool, DomainError>(true);
    }

    /// <inheritdoc cref="IVehiculoService.Restore" />
    public async Task<Result<VehiculoDto, DomainError>> Restore(string key)
    {

        Log.Debug("Restaurando vehículo con ID {Id}", key);

        var result = await transactionsService.RestoreAsync(key);
        if (result.IsFailure)
        {
            return Result.Failure<VehiculoDto, DomainError>(result.Error);
        }

        var dto = result.Value.ToDto();
        await cache.RemoveAsync(ClaveVehiculo + key);
        await cache.RemoveAsync(ClaveMatricula + result.Value.Matrícula);
        await cache.SetAsync(ClaveVehiculo + key, dto);
        await cache.SetAsync(ClaveMatricula + result.Value.Matrícula, dto);

        return Result.Success<VehiculoDto, DomainError>(dto);
    }

    /// <summary>
    /// Comprueba la combinación contra las marcas activas y sus modelos del catálogo.
    /// Los nombres deben coincidir con los almacenados; no se alteran datos históricos.
    /// </summary>
    private async Task<Result<bool, DomainError>> ValidarMarcaModeloAsync(string nombreMarca, string nombreModelo)
    {
        var marcas = await marcaRepository.GetAll();
        var marca = marcas.FirstOrDefault(m => !m.IsDeleted && m.Nombre == nombreMarca);
        if (marca is null)
        {
            return ValidationError.WithFieldErrors(new Dictionary<string, string[]>
            {
                [nameof(CreateVehiculoDto.Marca)] = ["La marca indicada no existe o está dada de baja."]
            });
        }

        if (!marca.ModelosDisponibles.Contains(nombreModelo))
        {
            return ValidationError.WithFieldErrors(new Dictionary<string, string[]>
            {
                [nameof(CreateVehiculoDto.Modelo)] = [$"El modelo indicado no pertenece a la marca '{marca.Nombre}'."]
            });
        }

        return Result.Success<bool, DomainError>(true);
    }
}
