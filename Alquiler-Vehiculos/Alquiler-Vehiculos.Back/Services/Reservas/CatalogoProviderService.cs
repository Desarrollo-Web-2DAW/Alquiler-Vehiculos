using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Poliza;
using Microsoft.EntityFrameworkCore;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
///     Implementación real sobre PostgreDbContext (catálogo de vehículos).
///     Resuelve las pólizas mediante su repositorio. La conexión de Extras sigue pendiente en su módulo.
/// </summary>
public class CatalogoReservaProvider(
    PostgreDbContext catalogoDb,
    IPolizaRepository polizaRepository,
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
            if (!Enum.TryParse<TipoCarroceria>(categoria.Trim(), true, out var carroceria)) return [];

            query = query.Where(v => v.Carroceria == carroceria);
        }

        var vehiculos = await query
            .OrderBy(v => v.PrecioBaseDia)
            .ThenBy(v => v.Id)
            .ToListAsync();

        return vehiculos.Select(MapearVehiculo).ToList();
    }

    public async Task ActualizarEstadoVehiculoAsync(string vehiculoId, string nuevoEstado) {
        if (!Enum.TryParse<EstadoVehiculo>(nuevoEstado, true, out var estadoParsed)) {
            logger.LogWarning("Estado de vehículo desconocido '{Estado}' para {VehiculoId}", nuevoEstado, vehiculoId);
            return;
        }

        var vehiculo = await catalogoDb.Vehiculos.FirstOrDefaultAsync(v => v.Id == vehiculoId);
        if (vehiculo is null) return;

        vehiculo.CambiarEstadoMapper(estadoParsed);
        vehiculo.UpdatedAt = DateTime.UtcNow;
        await catalogoDb.SaveChangesAsync();
    }

    public async Task<PolizaModel?> FindPolizaAsync(Guid? polizaId) {
        // Una sola cobertura contratada: la ampliada incluye la cobertura mínima.
        var poliza = polizaId.HasValue
            ? await polizaRepository.GetById(polizaId.Value)
            : await polizaRepository.GetBasica();

        if (poliza is null || !poliza.Activo) return null;

        return poliza;
    }

    public Task<IReadOnlyList<ExtraSeleccionado>> FindExtrasAsync(IEnumerable<(Guid ExtraId, int Cantidad)> extras) {
        // Se conectará con el servicio de Extras cuando entre su PR (RF-24)
        return Task.FromResult<IReadOnlyList<ExtraSeleccionado>>([]);
    }

    private static VehiculoCatalogoDto MapearVehiculo(VehiculoModel v) {
        return new VehiculoCatalogoDto(
            v.Id,
            v.Matrícula,
            $"{v.Marca} {v.Modelo}",
            v.Carroceria.ToString(),
            v.Color.ToString(),
            v.PrecioBaseDia,
            v.Estado.ToString(),
            v.Marca,
            v.Modelo);
    }
}