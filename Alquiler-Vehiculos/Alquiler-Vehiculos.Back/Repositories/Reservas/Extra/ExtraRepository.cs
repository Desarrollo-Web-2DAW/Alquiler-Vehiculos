using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums;
using Microsoft.EntityFrameworkCore;

namespace Alquiler_Vehiculos.Repositories.Reservas.Extra;

/// <summary>
/// Repositorio de Extras que implementa las operaciones CRUD
/// utilizando Entity Framework Core.
/// Incluye operaciones de borrado lógico y restauración.
/// </summary>
public class ExtraRepository(AppDbContextUsuarios context, ILogger<ExtraRepository> logger ) : IExtraRepository
{
    /// <inheritdoc cref="IExtraRepository.Create"/>
    public async Task<Models.Reservas.Extra> Create(Models.Reservas.Extra item)
    {
        logger.LogInformation("Creando Extra: {Nombre}", item.Nombre);

        await context.Extras.AddAsync(item);
        await context.SaveChangesAsync();

        return item;
    }

    /// <inheritdoc cref="IExtraRepository.GetById"/>
    public async Task<Models.Reservas.Extra?> GetById(Guid key)
    {
        logger.LogDebug("Obteniendo Extra por ID: {Key}", key);

        return await context.Extras
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == key && e.IsActive);
    }

    /// <inheritdoc cref="IExtraRepository.SoftDelete"/>
    public async Task<bool> SoftDelete(Guid key)
    {
        logger.LogInformation("Realizando borrado lógico de Extra ID: {Id}", key);

        var now = DateTime.UtcNow;

        return await context.Extras
            .Where(e => e.Id == key && e.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(e => e.DeletedAt, now)
                .SetProperty(e => e.UpdatedAt, now)
                .SetProperty(e => e.IsActive, false)) > 0;
    }

    /// <inheritdoc cref="IExtraRepository.Update"/>
    public async Task<Models.Reservas.Extra?> Update(Guid key, Models.Reservas.Extra item)
    {
        logger.LogInformation("Actualizando Extra ID: {Id}", key);

        Models.Reservas.Extra? existente = await context.Extras
            .FirstOrDefaultAsync(e => e.Id == key && e.IsActive);

        if (existente == null)
            return null;

        var actualizado = existente with
        {
            Nombre = item.Nombre,
            Descripción = item.Descripción,
            PrecioBaseDia = item.PrecioBaseDia,
            UpdatedAt = DateTime.UtcNow
        };

        context.Entry(existente).CurrentValues.SetValues(actualizado);

        await context.SaveChangesAsync();

        return actualizado;
    }

    /// <inheritdoc cref="IExtraRepository.GetAll"/>
    public async Task<IEnumerable<Models.Reservas.Extra>> GetAll()
    {
        logger.LogDebug("Obteniendo todos los Extras");

        return await context.Extras
            .Where(e => e.IsActive)
            .OrderBy(e => e.Nombre)
            .AsNoTracking()
            .ToListAsync();
    }

    /// <inheritdoc cref="IExtraRepository.ExistById"/>
    public async Task<bool> ExistById(Guid key)
    {
        logger.LogDebug("Verificando existencia de Extra por ID: {Id}", key);

        return await context.Extras
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(e => e.Id == key);
    }

    public async Task<Models.Reservas.Extra?> GetByNombre(string nombre)
    {
        logger.LogDebug("Obteniendo Extra por nombre: {Nombre}", nombre);

        return await context.Extras
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Nombre == nombre && e.IsActive);
    }

    /// <inheritdoc cref="IExtraRepository.ExistsByNombre"/>
    public async Task<bool> ExistsByNombre(string nombre, Guid? key = null)
    {
        logger.LogDebug("Verificando existencia de Extra por Nombre: {Nombre}", nombre);

        return await context.Extras
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(e => e.Nombre == nombre && (key == null || e.Id != key));
    }

    /// <inheritdoc cref="IExtraRepository.Restore"/>
    public async Task<Models.Reservas.Extra?> Restore(Guid key)
    {
        logger.LogInformation("Restaurando Extra ID: {Id}", key);

        Models.Reservas.Extra? existente = await context.Extras
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == key && !e.IsActive);

        if (existente == null)
            return null;

        var restaurado = existente with
        {
            IsActive = true,
            DeletedAt = null,
            UpdatedAt = DateTime.UtcNow
        };

        context.Entry(existente).CurrentValues.SetValues(restaurado);

        await context.SaveChangesAsync();

        return restaurado;
    }
    
    /// <inheritdoc cref="IExtraRepository.HardDelete"/>
    public async Task<bool> HardDelete(Guid key)
    {
        logger.LogWarning("Realizando borrado físico de Extra ID: {Id}", key);

        return await context.Extras
            .IgnoreQueryFilters()
            .Where(e => e.Id == key)
            .ExecuteDeleteAsync() > 0;
    }

    /// <inheritdoc cref="IExtraRepository.GetHistorico"/>
    public async Task<IEnumerable<Models.Reservas.Extra>> GetHistorico()
    {
        logger.LogDebug("Obteniendo todos los Extras");
        
        return await context.Extras
            .OrderBy(e => e.Nombre)
            .AsNoTracking()
            .ToListAsync();
    }
    
    /// <inheritdoc cref="IExtraRepository.ExtraTieneReservasReferenciadas"/>
    public async Task<bool> ExtraTieneReservasReferenciadas(Guid key) {
        logger.LogDebug("Buscando si existe el extra con el Id: {Id} en la tabla LineaDeReserva", key);
        return await context.LineasReserva.AnyAsync(l => l.ExtraId == key);
    }
    
    
}
