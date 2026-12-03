namespace Alquiler_Vehiculos.Dto.Reserva;

/// <summary>
/// DTO utilizado para crear un nuevo extra o servicio adicional.
/// </summary>
/// <param name="Nombre">
/// Nombre del extra o servicio adicional.
/// </param>
/// <param name="Descripción">
/// Descripción detallada del extra y sus características.
/// </param>
public record CreateExtraDto(
    string Nombre,
    string Descripción
);
