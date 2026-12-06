using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Models.Taller;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alquiler_Vehiculos.Repositories.Taller;

/// <summary>
/// Implementación de <see cref="IParteTallerRepository"/> con EF Core sobre el contexto del
/// catálogo (<see cref="PostgreDbContext"/>), el mismo que guarda los vehículos.
/// Compartir contexto permite que el servicio abra o cierre un parte y cambie el estado del
/// vehículo dentro de una única transacción (RF-05, RF-08).
/// </summary>
/// <param name="context">Contexto del catálogo, con ámbito por petición.</param>
/// <param name="logger">Registro de operaciones.</param>
public class ParteTallerRepository(PostgreDbContext context, ILogger<ParteTallerRepository> logger)
    : IParteTallerRepository {

    /// <inheritdoc />
    /// <remarks>
    /// La regla «un solo parte abierto por vehículo» la garantiza el índice único parcial
    /// <see cref="PostgreDbContext.IndiceParteAbiertoPorVehiculo"/>: es atómica aunque dos
    /// peticiones lleguen a la vez, sin consultar antes.
    /// </remarks>
    public async Task<bool> AgregarAsync(ParteTaller parte, CancellationToken ct = default) {
        logger.LogInformation("Abriendo parte {ParteId} para el vehículo {VehiculoId}", parte.Id, parte.VehiculoId);

        context.PartesTaller.Add(parte);
        try {
            await context.SaveChangesAsync(ct);
            return true;
        } catch (DbUpdateException ex) when (ex.InnerException is PostgresException {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: PostgreDbContext.IndiceParteAbiertoPorVehiculo
        }) {
            // Se suelta la entidad para que no se reintente en el siguiente SaveChanges del contexto.
            context.Entry(parte).State = EntityState.Detached;
            logger.LogWarning("El vehículo {VehiculoId} ya tiene un parte abierto (RF-08)", parte.VehiculoId);
            return false;
        }
    }

    /// <inheritdoc />
    public Task<ParteTaller?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) {
        logger.LogDebug("Obteniendo parte {ParteId}", id);
        return context.PartesTaller
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    /// <inheritdoc />
    public Task<ParteTaller?> ObtenerAbiertoPorVehiculoAsync(string vehiculoId, CancellationToken ct = default) {
        logger.LogDebug("Obteniendo parte abierto del vehículo {VehiculoId}", vehiculoId);
        return context.PartesTaller
            .AsNoTracking()
            .Where(p => p.VehiculoId == vehiculoId && p.Estado == EstadoParte.Abierto)
            .OrderBy(p => p.Fecha)
            .ThenBy(p => p.Id)
            .FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParteTaller>> ObtenerAbiertosAsync(CancellationToken ct = default) {
        logger.LogDebug("Obteniendo partes abiertos");
        return await context.PartesTaller
            .AsNoTracking()
            .Where(p => p.Estado == EstadoParte.Abierto)
            .OrderBy(p => p.Fecha)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ParteTaller>> ObtenerPorVehiculoAsync(string vehiculoId, CancellationToken ct = default) {
        logger.LogDebug("Obteniendo historial de partes del vehículo {VehiculoId}", vehiculoId);
        return await context.PartesTaller
            .AsNoTracking()
            .Where(p => p.VehiculoId == vehiculoId)
            .OrderBy(p => p.Fecha)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Las consultas devuelven partes sin rastrear, así que se carga la fila rastreada y se le
    /// copian los valores: no se adjunta la instancia recibida, que podría chocar con otra
    /// rastreada con la misma clave dentro de la misma petición.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Si el parte no existe.</exception>
    public async Task ActualizarAsync(ParteTaller parte, CancellationToken ct = default) {
        logger.LogInformation("Actualizando parte {ParteId} a estado {Estado}", parte.Id, parte.Estado);

        var existente = await context.PartesTaller.FirstOrDefaultAsync(p => p.Id == parte.Id, ct)
            ?? throw new InvalidOperationException($"No existe el parte de taller '{parte.Id}'.");

        context.Entry(existente).CurrentValues.SetValues(parte);
        await context.SaveChangesAsync(ct);
    }
}
