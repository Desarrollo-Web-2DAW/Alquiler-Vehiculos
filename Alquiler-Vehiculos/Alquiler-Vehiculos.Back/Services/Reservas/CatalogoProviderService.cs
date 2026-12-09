using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Microsoft.EntityFrameworkCore;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
///     Implementación real sobre PostgreDbContext (catálogo de vehículos), IPolizaRepository e IExtraRepository.
/// </summary>
public class CatalogoReservaProvider(
    PostgreDbContext catalogoDb,
    IPolizaRepository polizaRepository,
    IExtraRepository extraRepository,
    ILogger<CatalogoReservaProvider> logger,
    ICacheService? cacheService = null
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

        if (cacheService is not null) {
            try {
                await cacheService.RemoveAsync($"vehiculo:id:{vehiculo.Id}");
                await cacheService.RemoveAsync($"vehiculo:matricula:{vehiculo.Matrícula}");
            }
            catch (Exception ex) {
                logger.LogWarning(ex, "No se pudo invalidar caché del vehículo {VehiculoId}", vehiculo.Id);
            }
        }
    }

    public async Task<PolizaModel?> FindPolizaAsync(Guid? polizaId) {
        // Una sola cobertura contratada: la ampliada incluye la cobertura mínima.
        var poliza = polizaId.HasValue
            ? await polizaRepository.GetById(polizaId.Value)
            : await polizaRepository.GetBasica();

        if (poliza is null || !poliza.Activo) return null;

        return poliza;
    }

    public async Task<IReadOnlyList<ExtraSeleccionado>> FindExtrasAsync(
        IEnumerable<(Guid ExtraId, int Cantidad)> extras) {
        var resultado = new List<ExtraSeleccionado>();

        foreach (var (extraId, cantidad) in extras.Where(e => e.Cantidad > 0)) {
            var extra = await extraRepository.GetById(extraId);
            if (extra is null || !extra.IsActive) {
                logger.LogWarning("Extra {ExtraId} no encontrado o inactivo al crear reserva", extraId);
                continue;
            }

            resultado.Add(new ExtraSeleccionado(extra.Nombre, extra.PrecioBaseDia, cantidad));
        }

        return resultado;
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