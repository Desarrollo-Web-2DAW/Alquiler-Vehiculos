using Alquiler_Vehiculos.Data.Context;
using Microsoft.EntityFrameworkCore;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Repositories.Poliza;

/// <summary>
/// Repositorio de pólizas mediante Entity Framework Core.
/// </summary>
public class PolizaRepository(PostgreDbContext context, ILogger<PolizaRepository> logger) : IPolizaRepository {
    
    /// <inheritdoc cref="IPolizaRepository.Create" />
    public async Task<PolizaModel> Create(PolizaModel item) {
        logger.LogInformation("Creando póliza: {Nombre}", item.Nombre);
        var nueva = item with {
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = null,
            DeletedAt = null
        };
        await context.Polizas.AddAsync(nueva);
        await context.SaveChangesAsync();
        return nueva;
    }

    /// <inheritdoc cref="IPolizaRepository.GetById" />
    public async Task<PolizaModel?> GetById(Guid key) {
        logger.LogDebug("Obteniendo póliza por ID: {Key}", key);
        return await context.Polizas
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == key && !p.IsDeleted);
    }

    /// <inheritdoc cref="IPolizaRepository.GetBasica" />
    public async Task<PolizaModel?> GetBasica() {
        logger.LogDebug("Obteniendo la póliza básica disponible");
        return await context.Polizas
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.EsBasica && p.Activo && !p.IsDeleted && p.IncrementoDiario == 0m);
    }

    /// <inheritdoc cref="IPolizaRepository.GetAll" />
    public async Task<IEnumerable<PolizaModel>> GetAll() {
        logger.LogDebug("Obteniendo todas las pólizas no eliminadas");
        return await context.Polizas
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.Nombre)
            .AsNoTracking()
            .ToListAsync();
    }

    /// <inheritdoc cref="IPolizaRepository.Update" />
    public async Task<PolizaModel?> Update(Guid key, PolizaModel item) {
        logger.LogInformation("Actualizando póliza ID: {Id}", key);
        var existente = await context.Polizas.FirstOrDefaultAsync(p => p.Id == key);
        if (existente is null || existente.IsDeleted) return null;

        var actualizada = existente with {
            Nombre = item.Nombre,
            Descripcion = item.Descripcion,
            IncrementoDiario = item.IncrementoDiario,
            Activo = item.Activo,
            UpdatedAt = DateTime.UtcNow
        };

        context.Entry(existente).CurrentValues.SetValues(actualizada);
        await context.SaveChangesAsync();
        return actualizada;
    }

    /// <inheritdoc cref="IPolizaRepository.SoftDelete" />
    public async Task<bool> SoftDelete(Guid key) {
        logger.LogInformation("Realizando borrado lógico de póliza ID: {Id}", key);
        var fecha = DateTime.UtcNow;
        return await context.Polizas
            .Where(p => p.Id == key && !p.IsDeleted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Activo, false)
                .SetProperty(p => p.IsDeleted, true)
                .SetProperty(p => p.DeletedAt, fecha)
                .SetProperty(p => p.UpdatedAt, fecha)) > 0;
    }
}