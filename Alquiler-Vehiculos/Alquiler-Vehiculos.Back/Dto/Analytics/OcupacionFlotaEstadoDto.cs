namespace Alquiler_Vehiculos.Dto.Analytics;

/// <summary>
///     Fila de la tabla ocupacion_flota.
/// </summary>
public record OcupacionFlotaEstadoDto(
    string Fecha,
    string Estado,
    int Total
);
