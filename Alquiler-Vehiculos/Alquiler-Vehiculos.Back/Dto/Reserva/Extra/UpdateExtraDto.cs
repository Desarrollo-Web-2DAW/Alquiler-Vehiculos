namespace Alquiler_Vehiculos.Dto.Reserva.Extra;

/// <summary>
/// DTO utilizado para crear un nuevo extra o servicio adicional.
/// </summary>
/// <param name="Nombre">
/// Nombre del extra o servicio adicional.
/// </param>
/// <param name="Descripción">
/// Descripción detallada del extra y sus características.
/// </param>
public record UpdateExtraDto(
    string Nombre,
    string Descripción
);
