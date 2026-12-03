namespace Alquiler_Vehiculos.Dto.Reservas.Extra;

/// <summary>
/// DTO utilizado para crear un nuevo extra o servicio adicional.
/// </summary>
/// <param name="Nombre">
/// Nombre del extra o servicio adicional.
/// </param>
/// <param name="Descripción">
/// Descripción detallada del extra y sus características.
/// </param>
/// <param name="PrecioBaseDia">
/// Precio por el uso de un día del extra
/// </param>
public record UpdateExtraDto(
    string Nombre,
    string Descripción,
    decimal PrecioBaseDia
);
