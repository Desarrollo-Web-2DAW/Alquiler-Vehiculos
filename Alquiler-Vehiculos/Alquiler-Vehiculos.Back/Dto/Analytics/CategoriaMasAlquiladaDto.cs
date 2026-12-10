namespace Alquiler_Vehiculos.Dto.Analytics;

/// <summary>
///     Fila de la tabla categoria_mas_alquilada_por_mes.
/// </summary>
public record CategoriaMasAlquiladaDto(
    string Mes,
    string TipoCategoria,
    int TotalAlquiladas
);
