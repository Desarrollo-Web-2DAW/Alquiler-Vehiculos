using Alquiler_Vehiculos.Dto.Analytics;

namespace Alquiler_Vehiculos.Services.Analytics;

/// <summary>
///     Coordina la generación, exportación y consulta de estadísticas históricas
///     almacenadas en Cassandra (RF-39, RF-40 y RF-45).
/// </summary>
public interface IEstadisticasService {
    /// <summary>
    ///     Ejecuta manualmente el proceso de generación y exportación.
    /// </summary>
    Task ProcesarEstadisticasAsync(CancellationToken ct = default);

    /// <summary>
    ///     Obtiene los modelos más reservados de un periodo.
    /// </summary>
    Task<IReadOnlyList<ModeloMasReservadoDto>> ObtenerModelosMasReservadosAsync(
        string periodo,
        int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene las pólizas más contratadas de un periodo.
    /// </summary>
    Task<IReadOnlyList<PolizaMasContratadaDto>> ObtenerPolizasMasContratadasAsync(
        string periodo,
        int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene las categorías más alquiladas de un mes.
    /// </summary>
    Task<IReadOnlyList<CategoriaMasAlquiladaDto>> ObtenerCategoriasMasAlquiladasPorMesAsync(
        string mes,
        int limite = 10,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene la ocupación de la flota de una fecha.
    /// </summary>
    Task<IReadOnlyList<OcupacionFlotaEstadoDto>> ObtenerOcupacionFlotaAsync(
        string fecha,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene los eventos registrados durante un día.
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorDiaAsync(
        DateOnly dia,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene el historial de eventos de una reserva.
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorReservaAsync(
        Guid reservaId,
        CancellationToken ct = default);

    /// <summary>
    ///     Obtiene el historial de eventos de un vehículo.
    /// </summary>
    Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorVehiculoAsync(
        string vehiculoId,
        CancellationToken ct = default);
}
