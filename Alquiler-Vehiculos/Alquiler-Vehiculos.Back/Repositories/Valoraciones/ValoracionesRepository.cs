
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Models.Valoraciones;
using Microsoft.EntityFrameworkCore;

namespace Alquiler_Vehiculos.Repositories.Valoraciones;

/// <summary>
/// Repositorio de Valoraciones que implementa las operaciones CRUD
/// utilizando Entity Framework Core.
/// </summary>
public class ValoracionesRepository(
    AppDbContextUsuarios context,
    ILogger<ValoracionesRepository> logger
) : IValoracionesRepository
{
    /// <inheritdoc cref="IValoracionesRepository.ExistsByReservaId" />
    public async Task<bool> ExistsByReservaId(Guid reservaId)
    {
        logger.LogDebug(
            "Comprobando si existe una valoración para la reserva {ReservaId}",
            reservaId);

        return await context.Valoraciones
            .AsNoTracking()
            .AnyAsync(v => v.ReservaId == reservaId);
    }

    /// <inheritdoc cref="IValoracionesRepository.Create" />
    public async Task<Valoracion> Create(Valoracion valoracion)
    {
        logger.LogInformation(
            "Creando valoración para la reserva {ReservaId}",
            valoracion.ReservaId);

        await context.Valoraciones.AddAsync(valoracion);
        await context.SaveChangesAsync();

        return valoracion;
    }

    /// <inheritdoc cref="IValoracionesRepository.Update" />
    public async Task<Valoracion?> Update(Guid id, Valoracion item)
    {
        logger.LogInformation(
            "Actualizando valoración con ID: {Id}",
            id);

        var existente = await context.Valoraciones
            .FirstOrDefaultAsync(v => v.Id == id);

        if (existente is null)
            return null;

        // Solo cambian los datos editables (puntuación, texto y fecha de la valoración);
        // reserva, cliente, vehículo y auditoría de creación se conservan.
        var actualizado = existente with
        {
            Puntuacion = item.Puntuacion,
            Texto = item.Texto,
            Fecha = item.Fecha,
            UpdatedAt = DateTime.UtcNow
        };

        context.Entry(existente).CurrentValues.SetValues(actualizado);

        await context.SaveChangesAsync();

        return actualizado;
    }

    /// <inheritdoc cref="IValoracionesRepository.Delete" />
    public async Task<bool> Delete(Guid id)
    {
        logger.LogInformation(
            "Eliminando valoración con ID: {Id}",
            id);

        return await context.Valoraciones
            .Where(v => v.Id == id)
            .ExecuteDeleteAsync() > 0;
    }
    
    /// <inheritdoc cref="IValoracionesRepository.GetById" />
    public async Task<Valoracion?> GetById(Guid id)
    {
        logger.LogDebug(
            "Obteniendo valoración por ID: {Id}",
            id);

        return await context.Valoraciones
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == id);
    }
    
    /// <inheritdoc cref="IValoracionesRepository.GetByReservaId" />
    public async Task<Valoracion?> GetByReservaId(Guid reservaId)
    {
        logger.LogDebug(
            "Obteniendo valoración de la reserva {ReservaId}",
            reservaId);

        return await context.Valoraciones
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.ReservaId == reservaId);
    }
    
    /// <inheritdoc cref="IValoracionesRepository.GetByVehiculoId" />
    public async Task<IEnumerable<Valoracion>> GetByVehiculoId(string vehiculoId)
    {
        logger.LogDebug(
            "Obteniendo valoraciones del vehículo {VehiculoId}",
            vehiculoId);

        return await context.Valoraciones
            .AsNoTracking()
            .Where(v => v.VehiculoId == vehiculoId)
            .OrderByDescending(v => v.Fecha)
            .ToListAsync();
    }
}
