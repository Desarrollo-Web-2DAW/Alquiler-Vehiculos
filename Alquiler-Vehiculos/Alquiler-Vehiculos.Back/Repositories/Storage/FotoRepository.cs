using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Microsoft.EntityFrameworkCore;

namespace Alquiler_Vehiculos.Repositories.Storage;

public class FotoRepository(PostgreDbContext context,  ILogger<FotoRepository> logger) : IFotoRepositoryRefactor   
{
    /// <inheritdoc cref="IFotoRepositoryRefactor.Create" />
    public async Task<Foto> Create(Foto item) {
        logger.LogInformation("Creando Foto {Nombre} en {Ruta}", item.Nombre, item.Ruta);
        await context.Set<Foto>().AddAsync(item);
        await context.SaveChangesAsync();
        return item;
    }
    
    /// <inheritdoc cref="IFotoRepositoryRefactor.SoftDelete" />
    public async Task<bool> SoftDelete(string key) {
        logger.LogInformation("Realizando borrado lógico de Foto ID: {Id}", key);
        var existente = await context.Fotos.FirstOrDefaultAsync(f => f.Nombre == key);
        if (existente is null) return false;

        var actualizado = existente with {
            Activo = false,
            DeletedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        context.Entry(existente).CurrentValues.SetValues(actualizado);
        await context.SaveChangesAsync();
        return true;
    }

   /// <inheritdoc cref="IFotoRepositoryRefactor.GetById" />
    public async Task<Foto?> GetById(string key) {
        logger.LogDebug("Obteniendo Foto por ID: {Key}", key);
        return await context.Set<Foto>()
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Nombre == key);
    }

    /// <inheritdoc cref="IFotoRepositoryRefactor.Update" />
    public async Task<Foto?> Update(string key, Foto item) 
    {
        logger.LogInformation("Actualizando Foto ID: {Id}", key);
    
        Foto? existente = await context.Set<Foto>().FirstOrDefaultAsync(f => f.Nombre == key);
        if (existente == null || existente.DeletedAt != null) return null;
        
        var actualizado = existente with {
            Ruta = item.Ruta,
            Extension = item.Extension,
            Tamano = item.Tamano,
            Activo = item.Activo,
            UpdatedAt = DateTime.UtcNow,
            DeletedAt = item.DeletedAt
        };
        
        context.Entry(existente).CurrentValues.SetValues(actualizado);
        await context.SaveChangesAsync();
    
        return actualizado;
    }

    /// <inheritdoc cref="IFotoRepositoryRefactor.GetAll" />
    public async Task<IEnumerable<Foto>> GetAll() {
        logger.LogDebug("Obteniendo todas las Fotos");
        return await context.Set<Foto>()
            .OrderBy(f => f.Nombre)
            .AsNoTracking()
            .ToListAsync();
    }

    /// <inheritdoc cref="IFotoRepositoryRefactor.ExistById" />
    public async Task<bool> ExistById(string name)
    {
        logger.LogDebug("Verificando existencia de Foto por Id: {Name}", name);
        return await context.Set<Foto>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(f => f.Nombre == name);
    }

    /// <inheritdoc cref="IFotoRepositoryRefactor.IsReferencedByVehicle" />
    public async Task<bool> IsReferencedByVehicle(string name)
    {
        logger.LogDebug("Comprobando si algún vehículo referencia la Foto: {Name}", name);
        // Se incluyen los vehículos dados de baja: su foto forma parte del histórico (RF-48).
        return await context.Vehiculos
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(v => v.FotoFk == name);
    }

    /// <inheritdoc cref="IFotoRepositoryRefactor.Restore" />
    public async Task<Foto?> Restore(string name)
    {
        logger.LogInformation("Restaurando Foto ID: {Id}", name);
        
        Foto? existente = await context.Set<Foto>().FirstOrDefaultAsync(f => f.Nombre == name);
        if (existente == null) return null;
        
        var actualizado = existente with {
            Activo = true,
            UpdatedAt = DateTime.UtcNow,
            DeletedAt = null
        };
        
        context.Entry(existente).CurrentValues.SetValues(actualizado);
        await context.SaveChangesAsync();
    
        return actualizado;
    }
    
    /// <inheritdoc cref="IFotoRepositoryRefactor.HardDelete" />
    public async Task<bool> HardDelete(string name)
    {
        logger.LogInformation("Realizando el borrado físico de la foto con el ID: {Name}", name);
        
        var rowsAffected = await context.Set<Foto>()
            .Where(f => f.Nombre == name)
            .ExecuteDeleteAsync();
        
        return rowsAffected > 0;
    }
}