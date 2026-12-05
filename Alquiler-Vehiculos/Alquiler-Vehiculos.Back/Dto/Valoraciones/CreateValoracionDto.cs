namespace Alquiler_Vehiculos.Dto.Valoraciones;

/// <summary>
/// DTO para crear una valoración asociada a una reserva.
/// </summary>
/// <param name="ReservaId">Identificador de la reserva que se desea valorar.</param>
/// <param name="Puntuacion">Puntuación otorgada al vehículo, comprendida entre 1 y 5.</param>
/// <param name="Texto">Comentario o descripción de la experiencia del cliente.</param>
/// <param name="Fecha">Fecha en la que se realiza la valoración.</param>
public record CreateValoracionDto(
    Guid ReservaId,
    int Puntuacion,
    string Texto,
    DateTime Fecha
);

