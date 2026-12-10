namespace Alquiler_Vehiculos.Dto.Valoraciones;

/// <summary>
/// DTO para devolver los datos de una valoración.
/// </summary>
/// <param name="Id">Identificador de la valoración.</param>
/// <param name="Puntuacion">Puntuación otorgada al vehículo, comprendida entre 1 y 5.</param>
/// <param name="Texto">Comentario o descripción de la experiencia del cliente.</param>
/// <param name="Fecha">Fecha en la que se realizó la valoración.</param>
public record ValoracionDto(
    Guid Id,
    int Puntuacion,
    string Texto,
    DateTime Fecha
);
