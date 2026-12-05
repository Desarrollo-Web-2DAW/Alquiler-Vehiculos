using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Valoraciones;

namespace Alquiler_Vehiculos.Services.Valoraciones;

using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Mappers.Valoraciones;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Validators.Valoraciones;
using CSharpFunctionalExtensions;
using Serilog;

public class ValoracionService(
    IValoracionesRepository repository,
    IReservaRepository reservaRepository,
    CreateValoracionValidator createValoracionValidator,
    UpdateValoracionValidator updateValoracionValidator
) : IValoracionService
{
    /// <inheritdoc cref="IValoracionService.Create" />
    public async Task<Result<ValoracionDto, DomainError>> Create(
        CreateValoracionDto item,
        Guid clienteId)
    {
        Log.Debug(
            "Creando valoración para la reserva {ReservaId} del cliente {ClienteId}",
            item.ReservaId, clienteId);
        
        var validationResult = await createValoracionValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Information("La valoración contiene datos no válidos");

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary());

            return ValidationError.WithFieldErrors(errorsDictionary);
        }
        
        var reserva = await reservaRepository.FindByIdAsync(item.ReservaId);

        if (reserva is null)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.ReservaNoEncontrada(item.ReservaId));
        
        if (reserva.ClienteId != clienteId)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.SinPermiso());
        
        if (reserva.Estado != EstadoReserva.Finalizada)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.ReservaNoFinalizada());
        
        if (await repository.ExistsByReservaId(item.ReservaId))
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.ReservaYaValorada());

        var creada = await repository.Create(item.ToModel(clienteId, reserva.VehiculoId));

        Log.Information(
            "Valoración {ValoracionId} creada para la reserva {ReservaId}",
            creada.Id, item.ReservaId);

        return Result.Success<ValoracionDto, DomainError>(creada.ToDto());
    }

    /// <inheritdoc cref="IValoracionService.Update" />
    public async Task<Result<ValoracionDto, DomainError>> Update(
        UpdateValoracionDto item,
        Guid key,
        Guid clienteId)
    {
        Log.Debug(
            "Actualizando valoración {Id} del cliente {ClienteId}",
            key, clienteId);
        
        var validationResult = await updateValoracionValidator.ValidateAsync(item);

        if (!validationResult.IsValid)
        {
            Log.Information("La valoración contiene datos no válidos");

            var errorsDictionary = new Dictionary<string, string[]>(
                validationResult.ToDictionary());

            return ValidationError.WithFieldErrors(errorsDictionary);
        }
        
        var existente = await repository.GetById(key);

        if (existente is null)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.NotFoundValoracion(key));
        
        if (existente.ClienteId != clienteId)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.SinPermiso());
        
        var valoracion = existente with
        {
            Puntuacion = item.Puntuacion,
            Texto = item.Texto,
            Fecha = DateTime.UtcNow
        };

        var actualizado = await repository.Update(key, valoracion);

        if (actualizado is null)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.NotFoundValoracion(key));

        Log.Information(
            "Valoración {Id} actualizada correctamente",
            key);

        return Result.Success<ValoracionDto, DomainError>(
            actualizado.ToDto());
    }

    /// <inheritdoc cref="IValoracionService.Delete" />
    public async Task<Result<bool, DomainError>> Delete(
        Guid key,
        Guid clienteId)
    {
        Log.Debug(
            "Eliminando valoración {Id} del cliente {ClienteId}",
            key, clienteId);
        
        var existente = await repository.GetById(key);

        if (existente is null)
            return Result.Failure<bool, DomainError>(
                ValoracionError.NotFoundValoracion(key));
        
        if (existente.ClienteId != clienteId)
            return Result.Failure<bool, DomainError>(
                ValoracionError.SinPermiso());

        if (!await repository.Delete(key))
            return Result.Failure<bool, DomainError>(
                ValoracionError.ErrorBorrado());

        Log.Information(
            "Valoración {Id} eliminada correctamente",
            key);

        return Result.Success<bool, DomainError>(true);
    }
    
    /// <inheritdoc cref="IValoracionService.GetByReservaId" />
    public async Task<Result<ValoracionDto, DomainError>> GetByReservaId(Guid reservaId)
    {
        Log.Debug(
            "Consultando valoración de la reserva {ReservaId}",
            reservaId);

        var valoracion = await repository.GetByReservaId(reservaId);

        if (valoracion is null)
            return Result.Failure<ValoracionDto, DomainError>(
                ValoracionError.NotFoundValoracionDeReserva(reservaId));

        return Result.Success<ValoracionDto, DomainError>(
            valoracion.ToDto());
    }
}
