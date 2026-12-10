namespace Alquiler_Vehiculos.Dto.Analytics;

/// <summary>
///     Fila de la tabla poliza_mas_contratada.
/// </summary>
public record PolizaMasContratadaDto(
    string Periodo,
    string NombrePoliza,
    int TotalContrataciones
);
