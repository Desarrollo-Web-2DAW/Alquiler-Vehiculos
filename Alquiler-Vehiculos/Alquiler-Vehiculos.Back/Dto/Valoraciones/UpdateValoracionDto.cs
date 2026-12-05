namespace Alquiler_Vehiculos.Dto.Valoraciones;

/// <summary>
/// DTO para actualizar una valoración existente.
/// </summary>
/// <param name="ReservaId">Identificador de la reserva asociada a la valoración.</param>
/// <param name="Puntuacion">Nueva puntuación otorgada al vehículo, comprendida entre 1 y 5.</param>
/// <param name="Texto">Nuevo comentario o descripción de la experiencia del cliente.</param>
/// <param name="Fecha">Nueva fecha de la valoración.</param>
public record UpdateValoracionDto(
    Guid ReservaId,
    int Puntuacion,
    string Texto,
    DateTime Fecha
);
