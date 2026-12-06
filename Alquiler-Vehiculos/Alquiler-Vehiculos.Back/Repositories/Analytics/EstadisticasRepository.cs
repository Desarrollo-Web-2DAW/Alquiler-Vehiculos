using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Enums.Analytics;
using Cassandra;
using ISession = Cassandra.ISession;

namespace Alquiler_Vehiculos.Repositories.Analytics;

public class EstadisticasRepository(ISession session) : IEstadisticasRepository {
    public async Task GuardarEventosAsync(IEnumerable<EventoEstadisticaDto> eventos, CancellationToken ct = default) {
        foreach (var evento in eventos) {
            ct.ThrowIfCancellationRequested();

            var fechaUtc = evento.Fecha.Kind switch {
                DateTimeKind.Utc => evento.Fecha,
                DateTimeKind.Local => evento.Fecha.ToUniversalTime(),
                _ => DateTime.SpecifyKind(evento.Fecha, DateTimeKind.Utc)
            };

            await session.ExecuteAsync(new SimpleStatement(@"
                INSERT INTO eventos_por_dia (
                    fecha_dia, fecha, evento_id, reserva_id, vehiculo_id,
                    tipo, importe, marca, modelo, poliza_id, nombre_poliza, tipo_categoria
                ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                fechaUtc.ToString("yyyy-MM-dd"),
                fechaUtc,
                evento.Id,
                evento.ReservaId?.ToString(),
                evento.VehiculoId,
                evento.Tipo.ToString(),
                evento.Importe,
                evento.Marca,
                evento.Modelo,
                evento.PolizaId?.ToString(),
                evento.NombrePoliza,
                evento.TipoCategoria));

            if (evento.ReservaId.HasValue) {
                await session.ExecuteAsync(new SimpleStatement(@"
                    INSERT INTO eventos_por_reserva (
                        reserva_id, fecha, evento_id, vehiculo_id, tipo, importe,
                        marca, modelo, poliza_id, nombre_poliza, tipo_categoria
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    evento.ReservaId.Value.ToString(),
                    fechaUtc,
                    evento.Id,
                    evento.VehiculoId,
                    evento.Tipo.ToString(),
                    evento.Importe,
                    evento.Marca,
                    evento.Modelo,
                    evento.PolizaId?.ToString(),
                    evento.NombrePoliza,
                    evento.TipoCategoria));
            }

            if (!string.IsNullOrWhiteSpace(evento.VehiculoId)) {
                await session.ExecuteAsync(new SimpleStatement(@"
                    INSERT INTO eventos_por_vehiculo (
                        vehiculo_id, fecha, evento_id, reserva_id, tipo, importe,
                        marca, modelo, poliza_id, nombre_poliza, tipo_categoria
                    ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    evento.VehiculoId,
                    fechaUtc,
                    evento.Id,
                    evento.ReservaId?.ToString(),
                    evento.Tipo.ToString(),
                    evento.Importe,
                    evento.Marca,
                    evento.Modelo,
                    evento.PolizaId?.ToString(),
                    evento.NombrePoliza,
                    evento.TipoCategoria));
            }
        }
    }
    
    public async Task ReemplazarModelosMasReservadosAsync(string periodo, IEnumerable<ModeloMasReservadoDto> modelos, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        await session.ExecuteAsync(new SimpleStatement(
            "DELETE FROM modelos_mas_reservados WHERE periodo = ?",
            periodo));

        foreach (var i in modelos) {
            ct.ThrowIfCancellationRequested();

            await session.ExecuteAsync(new SimpleStatement(@"
                INSERT INTO modelos_mas_reservados (
                    periodo, total_reservas, marca, modelo
                ) VALUES (?, ?, ?, ?)",
                periodo,
                i.TotalReservas,
                i.Marca,
                i.Modelo));
        }
    }

    public async Task ReemplazarPolizasMasContratadasAsync(string periodo, IEnumerable<PolizaMasContratadaDto> polizas, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        await session.ExecuteAsync(new SimpleStatement(
            "DELETE FROM poliza_mas_contratada WHERE periodo = ?",
            periodo));

        foreach (var i in polizas) {
            ct.ThrowIfCancellationRequested();

            await session.ExecuteAsync(new SimpleStatement(@"
                INSERT INTO poliza_mas_contratada (
                    periodo, total_contrataciones, nombre_poliza
                ) VALUES (?, ?, ?)",
                periodo,
                i.TotalContrataciones,
                i.NombrePoliza));
        }
    }

    public async Task ReemplazarCategoriasPorMesAsync(string mes, IEnumerable<CategoriaMasAlquiladaDto> categorias, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        await session.ExecuteAsync(new SimpleStatement(
            "DELETE FROM categoria_mas_alquilada_por_mes WHERE mes = ?",
            mes));

        foreach (var i in categorias) {
            ct.ThrowIfCancellationRequested();

            await session.ExecuteAsync(new SimpleStatement(@"
                INSERT INTO categoria_mas_alquilada_por_mes (
                    mes, tipo_categoria, total_alquiladas
                ) VALUES (?, ?, ?)",
                mes,
                i.TipoCategoria,
                i.TotalAlquiladas));
        }
    }

    public async Task ReemplazarOcupacionFlotaAsync(string fecha, IEnumerable<OcupacionFlotaEstadoDto> estados, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        await session.ExecuteAsync(new SimpleStatement(
            "DELETE FROM ocupacion_flota WHERE fecha = ?",
            fecha));

        foreach (var i in estados) {
            ct.ThrowIfCancellationRequested();

            await session.ExecuteAsync(new SimpleStatement(@"
                INSERT INTO ocupacion_flota (
                    fecha, estado, total
                ) VALUES (?, ?, ?)",
                fecha,
                i.Estado,
                i.Total));
        }
    }

    public async Task<IReadOnlyList<ModeloMasReservadoDto>> ObtenerModelosMasReservadosAsync(string periodo, int limite = 10, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();
        if (limite <= 0) {
            return [];
        }
        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT periodo, marca, modelo, total_reservas
            FROM modelos_mas_reservados
            WHERE periodo = ?
            LIMIT ?",
            periodo,
            limite));

        var resultado = new List<ModeloMasReservadoDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(new ModeloMasReservadoDto(
                i.GetValue<string>("periodo"),
                i.GetValue<string>("marca"),
                i.GetValue<string>("modelo"),
                i.GetValue<int>("total_reservas")));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<PolizaMasContratadaDto>> ObtenerPolizasMasContratadasAsync(string periodo, int limite = 10, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();
        if (limite <= 0) {
            return [];
        }

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT periodo, nombre_poliza, total_contrataciones
            FROM poliza_mas_contratada
            WHERE periodo = ?
            LIMIT ?",
            periodo,
            limite));

        var resultado = new List<PolizaMasContratadaDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(new PolizaMasContratadaDto(
                i.GetValue<string>("periodo"),
                i.GetValue<string>("nombre_poliza"),
                i.GetValue<int>("total_contrataciones")));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<CategoriaMasAlquiladaDto>> ObtenerCategoriasMasAlquiladasPorMesAsync(string mes, int limite = 10, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();
        if (limite <= 0) {
            return [];
        }

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT mes, tipo_categoria, total_alquiladas
            FROM categoria_mas_alquilada_por_mes
            WHERE mes = ?
            LIMIT ?",
            mes,
            limite));

        var resultado = new List<CategoriaMasAlquiladaDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(new CategoriaMasAlquiladaDto(
                i.GetValue<string>("mes"),
                i.GetValue<string>("tipo_categoria"),
                i.GetValue<int>("total_alquiladas")));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<OcupacionFlotaEstadoDto>> ObtenerOcupacionFlotaAsync(string fecha, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT fecha, estado, total
            FROM ocupacion_flota
            WHERE fecha = ?",
            fecha));

        var resultado = new List<OcupacionFlotaEstadoDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(new OcupacionFlotaEstadoDto(
                i.GetValue<string>("fecha"),
                i.GetValue<string>("estado"),
                i.GetValue<int>("total")));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorDiaAsync(DateOnly dia, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT evento_id, reserva_id, vehiculo_id, tipo, fecha, importe,
                   marca, modelo, poliza_id, nombre_poliza, tipo_categoria
            FROM eventos_por_dia
            WHERE fecha_dia = ?",
            dia.ToString("yyyy-MM-dd")));

        var resultado = new List<EventoEstadisticaDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(MapearEvento(i));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorReservaAsync(Guid reservaId, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT evento_id, reserva_id, vehiculo_id, tipo, fecha, importe,
                   marca, modelo, poliza_id, nombre_poliza, tipo_categoria
            FROM eventos_por_reserva
            WHERE reserva_id = ?",
            reservaId.ToString()));

        var resultado = new List<EventoEstadisticaDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(MapearEvento(i));
        }

        return resultado;
    }

    public async Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorVehiculoAsync(string vehiculoId, CancellationToken ct = default) {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(vehiculoId)) {
            return [];
        }

        var rows = await session.ExecuteAsync(new SimpleStatement(@"
            SELECT evento_id, reserva_id, vehiculo_id, tipo, fecha, importe,
                   marca, modelo, poliza_id, nombre_poliza, tipo_categoria
            FROM eventos_por_vehiculo
            WHERE vehiculo_id = ?",
            vehiculoId));

        var resultado = new List<EventoEstadisticaDto>();
        foreach (var i in rows) {
            ct.ThrowIfCancellationRequested();
            resultado.Add(MapearEvento(i));
        }

        return resultado;
    }

    private static EventoEstadisticaDto MapearEvento(Row row) {
        return new EventoEstadisticaDto(
            Id: row.GetValue<Guid>("evento_id"),
            ReservaId: ParsearGuid(row.GetValue<string?>("reserva_id")),
            VehiculoId: row.GetValue<string?>("vehiculo_id") ?? string.Empty,
            Tipo: Enum.Parse<TipoEvento>(row.GetValue<string>("tipo"), ignoreCase: true),
            Fecha: row.GetValue<DateTimeOffset>("fecha").UtcDateTime,
            Importe: row.IsNull("importe") ? null : row.GetValue<decimal>("importe"),
            Marca: row.GetValue<string?>("marca"),
            Modelo: row.GetValue<string?>("modelo"),
            PolizaId: ParsearGuid(row.GetValue<string?>("poliza_id")),
            NombrePoliza: row.GetValue<string?>("nombre_poliza"),
            TipoCategoria: row.GetValue<string?>("tipo_categoria"));
    }

    private static Guid? ParsearGuid(string? valor) {
        return !string.IsNullOrWhiteSpace(valor) && Guid.TryParse(valor, out var parsed)
            ? parsed
            : null;
    }
}