using System.Globalization;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Analytics;
using Microsoft.EntityFrameworkCore;

namespace Alquiler_Vehiculos.Services.Analytics;

/// <summary>
///     Coordina la exportación de eventos históricos desde PostgreSQL a Cassandra.
/// </summary>
public class EstadisticasService(
    AppDbContextUsuarios context,
    PostgreDbContext catalogoContext,
    IEstadisticasRepository estadisticasRepository,
    ILogger<EstadisticasService> logger
) : IEstadisticasService {
    private static readonly SemaphoreSlim ProcesamientoLock = new(1, 1);

    public async Task ProcesarEstadisticasAsync(CancellationToken ct = default) {
        await ProcesamientoLock.WaitAsync(ct);

        try {
            // Recuperamos tanto los pendientes como los fallidos para permitir reintentos.
            var eventos = await context.Eventos
                .Where(e =>
                    e.EstadoExportacion == EstadoEventoExportacion.Pendiente ||
                    e.EstadoExportacion == EstadoEventoExportacion.Fallido)
                .OrderBy(e => e.Fecha)
                .ToListAsync(ct);

            if (eventos.Count == 0) {
                logger.LogInformation("No hay eventos pendientes de exportación.");
            }
            else {
                // Convertimos los eventos de PostgreSQL a los DTO que espera Cassandra.
                var eventosDto = eventos.Select(e => new EventoEstadisticaDto(
                    e.Id,
                    e.ReservaId,
                    e.VehiculoId,
                    e.Tipo,
                    e.Fecha,
                    e.Importe,
                    e.Marca,
                    e.Modelo,
                    e.PolizaId,
                    e.NombrePoliza,
                    e.TipoCategoria
                )).ToList();

                try {
                    // Cassandra guarda cada evento en sus tablas correspondientes.
                    await estadisticasRepository.GuardarEventosAsync(eventosDto, ct);

                    // Solo marcamos como exportados cuando la escritura termina correctamente.
                    var fechaExportacion = DateTime.UtcNow;

                    foreach (var evento in eventos) {
                        evento.EstadoExportacion = EstadoEventoExportacion.Exportado;
                        evento.FechaExportacion = fechaExportacion;
                        evento.UltimoError = null;
                    }

                    await context.SaveChangesAsync(ct);

                    logger.LogInformation("Se han exportado {Total} eventos a Cassandra.", eventos.Count);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) {
                    // No marcamos como fallidos los eventos si se cancela el proceso.
                    throw;
                }
                catch (Exception ex) {
                    // Si falla la exportación, conservamos los eventos para poder reintentarlos.
                    var error = ex.Message.Length > 2000
                        ? ex.Message[..2000]
                        : ex.Message;

                    foreach (var evento in eventos) {
                        evento.EstadoExportacion = EstadoEventoExportacion.Fallido;
                        evento.IntentosExportacion++;
                        evento.UltimoError = error;
                    }

                    try {
                        await context.SaveChangesAsync(CancellationToken.None);
                    }
                    catch (Exception errorGuardado) {
                        logger.LogError(errorGuardado, "No se pudo guardar el estado fallido de los eventos.");
                    }

                    logger.LogError(ex, "Falló la exportación de {Total} eventos a Cassandra.", eventos.Count);
                    throw;
                }
            }

            // Recalculamos las estadísticas aunque no haya eventos pendientes de exportación.
            await ActualizarModelosMasReservadosAsync(ct);
            await ActualizarPolizasMasContratadasAsync(ct);
            await ActualizarCategoriasMasAlquiladasAsync(ct);
            await ActualizarOcupacionFlotaAsync(ct);
        }
        finally {
            ProcesamientoLock.Release();
        }
    }

    public Task<IReadOnlyList<ModeloMasReservadoDto>> ObtenerModelosMasReservadosAsync(string periodo, int limite = 10,
        CancellationToken ct = default) {
        return estadisticasRepository.ObtenerModelosMasReservadosAsync(periodo, limite, ct);
    }

    public Task<IReadOnlyList<PolizaMasContratadaDto>> ObtenerPolizasMasContratadasAsync(string periodo,
        int limite = 10, CancellationToken ct = default) {
        return estadisticasRepository.ObtenerPolizasMasContratadasAsync(periodo, limite, ct);
    }

    public Task<IReadOnlyList<CategoriaMasAlquiladaDto>> ObtenerCategoriasMasAlquiladasPorMesAsync(string mes,
        int limite = 10, CancellationToken ct = default) {
        return estadisticasRepository.ObtenerCategoriasMasAlquiladasPorMesAsync(mes, limite, ct);
    }

    public Task<IReadOnlyList<OcupacionFlotaEstadoDto>> ObtenerOcupacionFlotaAsync(string fecha,
        CancellationToken ct = default) {
        return estadisticasRepository.ObtenerOcupacionFlotaAsync(fecha, ct);
    }

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorDiaAsync(DateOnly dia,
        CancellationToken ct = default) {
        return estadisticasRepository.ObtenerEventosPorDiaAsync(dia, ct);
    }

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorReservaAsync(Guid reservaId,
        CancellationToken ct = default) {
        return estadisticasRepository.ObtenerEventosPorReservaAsync(reservaId, ct);
    }

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorVehiculoAsync(string vehiculoId,
        CancellationToken ct = default) {
        return estadisticasRepository.ObtenerEventosPorVehiculoAsync(vehiculoId, ct);
    }

    private async Task ActualizarModelosMasReservadosAsync(CancellationToken ct) {
        var eventos = await context.Eventos
            .AsNoTracking()
            .Where(e => e.Tipo == TipoEvento.ReservaCreada)
            .Select(e => new {
                e.Fecha,
                e.Marca,
                e.Modelo
            })
            .ToListAsync(ct);

        var periodos = eventos.GroupBy(e =>
            e.Fecha.ToString("yyyy-MM", CultureInfo.InvariantCulture));

        foreach (var periodo in periodos) {
            var modelos = periodo
                .GroupBy(e => new { e.Marca, e.Modelo })
                .Select(g => new ModeloMasReservadoDto(
                    periodo.Key,
                    g.Key.Marca,
                    g.Key.Modelo,
                    g.Count()))
                .OrderByDescending(e => e.TotalReservas)
                .ToList();

            await estadisticasRepository.ReemplazarModelosMasReservadosAsync(periodo.Key, modelos, ct);
        }
    }

    private async Task ActualizarPolizasMasContratadasAsync(CancellationToken ct) {
        var eventos = await context.Eventos
            .AsNoTracking()
            .Where(e =>
                e.Tipo == TipoEvento.ReservaConfirmada &&
                e.NombrePoliza != null &&
                e.NombrePoliza != "")
            .Select(e => new {
                e.Fecha,
                e.NombrePoliza
            })
            .ToListAsync(ct);

        var periodos = eventos.GroupBy(e =>
            e.Fecha.ToString("yyyy-MM", CultureInfo.InvariantCulture));

        foreach (var periodo in periodos) {
            var polizas = periodo
                .GroupBy(e => e.NombrePoliza!)
                .Select(g => new PolizaMasContratadaDto(
                    periodo.Key,
                    g.Key,
                    g.Count()))
                .OrderByDescending(e => e.TotalContrataciones)
                .ToList();

            await estadisticasRepository.ReemplazarPolizasMasContratadasAsync(periodo.Key, polizas, ct);
        }
    }

    private async Task ActualizarCategoriasMasAlquiladasAsync(CancellationToken ct) {
        var eventos = await context.Eventos
            .AsNoTracking()
            .Where(e =>
                e.Tipo == TipoEvento.Recogida &&
                e.TipoCategoria != "")
            .Select(e => new {
                e.Fecha,
                e.TipoCategoria
            })
            .ToListAsync(ct);

        var periodos = eventos.GroupBy(e =>
            e.Fecha.ToString("yyyy-MM", CultureInfo.InvariantCulture));

        foreach (var periodo in periodos) {
            var categorias = periodo
                .GroupBy(e => e.TipoCategoria)
                .Select(g => new CategoriaMasAlquiladaDto(
                    periodo.Key,
                    g.Key,
                    g.Count()))
                .OrderByDescending(e => e.TotalAlquiladas)
                .ToList();

            await estadisticasRepository.ReemplazarCategoriasPorMesAsync(periodo.Key, categorias, ct);
        }
    }

    private async Task ActualizarOcupacionFlotaAsync(CancellationToken ct) {
        var fecha = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Contamos los vehículos agrupados por su estado actual.
        var recuentos = await catalogoContext.Vehiculos
            .AsNoTracking()
            .GroupBy(v => v.Estado)
            .Select(g => new {
                Estado = g.Key,
                Total = g.Count()
            })
            .ToListAsync(ct);

        // Incluimos todos los estados, incluso aquellos cuyo recuento sea cero.
        var recuentosPorEstado = recuentos.ToDictionary(
            r => r.Estado,
            r => r.Total
        );

        var estados = Enum.GetValues<EstadoVehiculo>()
            .Select(estado => new OcupacionFlotaEstadoDto(
                fecha,
                estado.ToString(),
                recuentosPorEstado.GetValueOrDefault(estado, 0)
            ))
            .ToList();

        await estadisticasRepository.ReemplazarOcupacionFlotaAsync(fecha, estados, ct);

        logger.LogInformation("Se ha actualizado la ocupación de la flota del {Fecha}. Total de vehículos: {Total}.",
            fecha, recuentos.Sum(r => r.Total)
        );
    }
}