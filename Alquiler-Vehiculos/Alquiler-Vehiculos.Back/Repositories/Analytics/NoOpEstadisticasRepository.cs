using Alquiler_Vehiculos.Dto.Analytics;

namespace Alquiler_Vehiculos.Repositories.Analytics;

/// <summary>
/// Implementación nula de <see cref="IEstadisticasRepository"/> usada únicamente cuando
/// Cassandra está deshabilitada (entorno <c>Testing</c> o <c>Cassandra:Enabled=false</c>),
/// para permitir arrancar <c>WebApplicationFactory</c> y pruebas E2E sin nodo Cassandra.
/// </summary>
public sealed class NoOpEstadisticasRepository : IEstadisticasRepository {
    public Task GuardarEventosAsync(IEnumerable<EventoEstadisticaDto> eventos, CancellationToken ct = default) =>
        Task.CompletedTask;

    public Task ReemplazarModelosMasReservadosAsync(string periodo, IEnumerable<ModeloMasReservadoDto> modelos,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task ReemplazarPolizasMasContratadasAsync(string periodo, IEnumerable<PolizaMasContratadaDto> polizas,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task ReemplazarCategoriasPorMesAsync(string mes, IEnumerable<CategoriaMasAlquiladaDto> categorias,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task ReemplazarOcupacionFlotaAsync(string fecha, IEnumerable<OcupacionFlotaEstadoDto> estados,
        CancellationToken ct = default) => Task.CompletedTask;

    public Task<IReadOnlyList<ModeloMasReservadoDto>> ObtenerModelosMasReservadosAsync(string periodo, int limite = 10,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ModeloMasReservadoDto>>([]);

    public Task<IReadOnlyList<PolizaMasContratadaDto>> ObtenerPolizasMasContratadasAsync(string periodo, int limite = 10,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PolizaMasContratadaDto>>([]);

    public Task<IReadOnlyList<CategoriaMasAlquiladaDto>> ObtenerCategoriasMasAlquiladasPorMesAsync(string mes,
        int limite = 10, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CategoriaMasAlquiladaDto>>([]);

    public Task<IReadOnlyList<OcupacionFlotaEstadoDto>> ObtenerOcupacionFlotaAsync(string fecha,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OcupacionFlotaEstadoDto>>([]);

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorDiaAsync(DateOnly dia,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<EventoEstadisticaDto>>([]);

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorReservaAsync(Guid reservaId,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<EventoEstadisticaDto>>([]);

    public Task<IReadOnlyList<EventoEstadisticaDto>> ObtenerEventosPorVehiculoAsync(string vehiculoId,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<EventoEstadisticaDto>>([]);
}
