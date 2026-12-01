using Alquiler_Vehiculos.Data.Vehiculo;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Services.Reserva;
using Microsoft.EntityFrameworkCore;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Implementación real sobre PostgreDbContext (catálogo de vehículos).
/// Cuando se mergee el módulo de Pólizas y Extras, solo hay que conectar FindPolizaAsync y FindExtrasAsync.
/// </summary>
public class CatalogoReservaProvider(
    PostgreDbContext catalogoDb,
    ILogger<CatalogoReservaProvider> logger
) : ICatalogoReservaProvider {
    public async Task<VehiculoCatalogoDto?> FindVehiculoByIdAsync(string vehiculoId) {
        var v = await catalogoDb.Vehiculos
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == vehiculoId && x.Activo);

        return v is null ? null : MapearVehiculo(v);
    }

    public async Task<VehiculoCatalogoDto?> FindVehiculoByMatriculaAsync(string matricula) {
        var normalizada = matricula.Trim().ToUpperInvariant();
        var v = await catalogoDb.Vehiculos
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Matrícula == normalizada && x.Activo);

        return v is null ? null : MapearVehiculo(v);
    }

    public async Task<IReadOnlyList<VehiculoCatalogoDto>> FindVehiculosActivosAsync(string? categoria = null) {
        var query = catalogoDb.Vehiculos
            .AsNoTracking()
            .Where(v => v.Activo);

        if (!string.IsNullOrWhiteSpace(categoria)) {
            if (!Enum.TryParse<TipoCarroceria>(categoria.Trim(), ignoreCase: true, out var carroceria)) {
                return [];
            }

            query = query.Where(v => v.Carroceria == carroceria);
        }

        var vehiculos = await query
            .OrderBy(v => v.PrecioBaseDia)
            .ThenBy(v => v.Id)
            .ToListAsync();

        return vehiculos.Select(MapearVehiculo).ToList();
    }

    public async Task ActualizarEstadoVehiculoAsync(string vehiculoId, string nuevoEstado) {
        if (!Enum.TryParse<EstadoVehiculo>(nuevoEstado, ignoreCase: true, out var estadoParsed)) {
            logger.LogWarning("Estado de vehículo desconocido '{Estado}' para {VehiculoId}", nuevoEstado, vehiculoId);
            return;
        }

        var vehiculo = await catalogoDb.Vehiculos.FirstOrDefaultAsync(v => v.Id == vehiculoId);
        if (vehiculo is null) return;

        vehiculo.CambiarEstadoMapper(estadoParsed);
        vehiculo.UpdatedAt = DateTime.UtcNow;
        await catalogoDb.SaveChangesAsync();
    }

    public Task<PolizaCatalogoDto?> FindPolizaAsync(Guid? polizaId) {
        // Póliza básica obligatoria por defecto (RF-23: IncrementoDiario = 0) hasta integrar el PR de Pólizas
        return Task.FromResult<PolizaCatalogoDto?>(new PolizaCatalogoDto(polizaId, "Póliza Básica", 0m));
    }

    public Task<IReadOnlyList<ExtraSeleccionado>> FindExtrasAsync(IEnumerable<(Guid ExtraId, int Cantidad)> extras) {
        // Se conectará con el servicio de Extras cuando entre su PR (RF-24)
        return Task.FromResult<IReadOnlyList<ExtraSeleccionado>>([]);
    }

    private static VehiculoCatalogoDto MapearVehiculo(VehiculoModel v) => new(
        v.Id,
        v.Matrícula,
        $"{v.Marca} {v.Modelo}",
        v.Carroceria.ToString(),
        v.Color.ToString(),
        v.PrecioBaseDia,
        v.Estado.ToString());
}