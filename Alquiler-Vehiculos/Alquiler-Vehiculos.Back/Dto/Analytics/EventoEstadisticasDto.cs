using Alquiler_Vehiculos.Enums.Analytics;

namespace Alquiler_Vehiculos.Dto.Analytics;

/// <summary>
///     Dto de estadísticas de eventos.
/// </summary>
public record EventoEstadisticaDto(
    Guid Id,
    Guid? ReservaId,
    string VehiculoId,
    TipoEvento Tipo,
    DateTime Fecha,
    decimal? Importe = null,
    string? Marca = null,
    string? Modelo = null,
    Guid? PolizaId = null,
    string? NombrePoliza = null,
    string? TipoCategoria = null
);
