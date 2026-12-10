namespace Alquiler_Vehiculos.Dto.Analytics;

/// <summary>
///     Fila de la tabla modelos_mas_reservados.
/// </summary>
public record ModeloMasReservadoDto(
    string Periodo,
    string Marca,
    string Modelo,
    int TotalReservas
);
