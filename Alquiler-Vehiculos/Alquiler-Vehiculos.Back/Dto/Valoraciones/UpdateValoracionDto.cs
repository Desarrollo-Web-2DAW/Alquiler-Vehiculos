namespace Alquiler_Vehiculos.Dto.Valoraciones;

/// <summary>
/// DTO para actualizar una valoración existente.
/// </summary>
/// <param name="Puntuacion">Nueva puntuación otorgada al vehículo, comprendida entre 1 y 5.</param>
/// <param name="Texto">Nuevo comentario o descripción de la experiencia del cliente.</param>
public record UpdateValoracionDto(
    int Puntuacion,
    string Texto
);
