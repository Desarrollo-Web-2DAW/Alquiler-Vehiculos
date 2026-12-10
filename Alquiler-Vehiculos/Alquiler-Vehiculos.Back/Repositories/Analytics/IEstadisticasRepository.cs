using Alquiler_Vehiculos.Dto.Analytics;

namespace Alquiler_Vehiculos.Repositories.Analytics;

/// <summary>
///     Contrato de persistencia y lectura en Cassandra para eventos y estadísticas precalculadas
///     (RF-39, RF-43, RF-44, RF-45, RI-02, RI-05, CU-16).
///     Formatos de partición: <c>mes</c> = "yyyy-MM", <c>fecha</c> / <c>fecha_dia</c> = "yyyy-MM-dd",
///     <c>periodo</c> = "yyyy-MM" o "HISTORICO".
/// </summary>
public interface IEstadisticasRepository {
    // ── Escritura (tarea nocturna RF-39 / idempotente CU-16) ────────────────

    /// <summary>
    ///     Vuelca los eventos del día en Cassandra conservando las referencias a reserva y vehículo (RI-05).
    ///     Internamente escribe en <c>eventos_por_dia</c>, <c>eventos_por_vehiculo</c> y,
    ///     únicamente cuando <see cref="EventoEstadisticaDto.ReservaId" /> no es null, en <c>eventos_por_reserva</c>.
    /// </summary>
    Task GuardarEventosAsync(IEnumerable<EventoEstadisticaDto> eventos, CancellationToken ct = default);

    /// <summary>
    ///     Reemplaza la partición del periodo en <c>modelos_mas_reservados</c>.
    /// </summary>
    Task ReemplazarModelosMasReservadosAsync(string periodo, IEnumerable<ModeloMasReservadoDto> modelos,
        CancellationToken ct = default);

    /// <summary>
    ///     Reemplaza la partición del periodo en <c>poliza_mas_contratada</c>.
    /// </summary>
    Task ReemplazarPolizasMasContratadasAsync(string periodo, IEnumerable<PolizaMasContratadaDto> polizas,
        CancellationToken ct = default);

    /// <summary>
    ///     Reemplaza la partición del mes en <c>categoria_mas_alquilada_por_mes</c>.
    /// </summary>
    Task ReemplazarCategoriasPorMesAsync(string mes, IEnumerable<CategoriaMasAlquiladaDto> categorias,
        CancellationToken ct = default);

    /// <summary>
    ///     Reemplaza la partición de la fecha en <c>ocupacion_flota</c>.
    /// </summary>
    Task ReemplazarOcupacionFlotaAsync(string fecha, IEnumerable<OcupacionFlotaEstadoDto> estados,
        CancellationToken ct = default);

    // ── Lectura directa de estadísticas precalculadas (RF-45) ───────────────

    /// <summary>
    ///     Devuelve los modelos más reservados de un periodo, ya ordenados en Cassandra.
    /// </summary>
    Task<IReadOnlyList<ModeloMasReservadoDto>> ObtenerModelosMasReservadosAsync(string periodo, int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Devuelve las pólizas más contratadas de un periodo, ya ordenadas en Cassandra.
    /// </summary>
    Task<IReadOnlyList<PolizaMasContratadaDto>> ObtenerPolizasMasContratadasAsync(string periodo, int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Devuelve las categorías más alquiladas de un mes (<c>yyyy-MM</c>), ya ordenadas en Cassandra.
    /// </summary>
    Task<IReadOnlyList<CategoriaMasAlquiladaDto>> ObtenerCategoriasMasAlquiladasPorMesAsync(string mes, int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Devuelve el desglose de ocupación de la flota para una fecha (<c>yyyy-MM-dd</c>).
    /// </summary>
    Task<IReadOnlyList<OcupacionFlotaEstadoDto>> ObtenerOcupacionFlotaAsync(string fecha,
        CancellationToken ct = default);

    // ── Lectura de histórico de eventos (RI-02 / RI-05) ─────────────────────

    /// <summary>
    ///     Devuelve todos los eventos exportados en un día concreto (<c>eventos_por_dia</c>).
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>
    ///     Devuelve el historial cronológico de eventos de una reserva (<c>eventos_por_reserva</c>).
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorReservaAsync(Guid reservaId,
        CancellationToken ct = default);

    /// <summary>
    ///     Devuelve el historial cronológico de eventos de un vehículo (<c>eventos_por_vehiculo</c>).
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorVehiculoAsync(string vehiculoId,
        CancellationToken ct = default);
}
