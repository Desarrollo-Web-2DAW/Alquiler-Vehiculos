namespace Alquiler_Vehiculos.Mappers.Valoraciones;


using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Models.Valoraciones;

/// <summary>
/// Clase estática que sirve como base para crear métodos de extensión
/// para intercambiar datos entre las entidades de Valoracion y sus DTOs.
/// </summary>
public static class ValoracionMapper
{
    /// <summary>
    /// Parte de un <see cref="CreateValoracionDto"/> para crear una
    /// entidad <see cref="Valoracion"/>.
    /// </summary>
    /// <param name="dto">DTO con los datos proporcionados por el cliente.</param>
    /// <param name="clienteId">Identificador del cliente que realiza la valoración.</param>
    /// <param name="vehiculoId">Identificador del vehículo asociado a la reserva.</param>
    /// <param name="id">Identificador opcional de la valoración.</param>
    /// <returns>Entidad <see cref="Valoracion"/>.</returns>
    public static Valoracion ToValoracion(
        this CreateValoracionDto dto,
        Guid clienteId,
        Guid vehiculoId)
    {
        return new Valoracion
        {
            ReservaId = dto.ReservaId,
            VehiculoId = vehiculoId,
            ClienteId = clienteId,
            Puntuacion = dto.Puntuacion,
            Texto = dto.Texto,
            Fecha = dto.Fecha,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = null
        };
    }

    /// <summary>
    /// Parte de una entidad <see cref="Valoracion"/> para crear
    /// un <see cref="ValoracionDto"/>.
    /// </summary>
    /// <param name="valoracion">Entidad de valoración.</param>
    /// <returns>DTO <see cref="ValoracionDto"/>.</returns>
    public static ValoracionDto ToDto(this Valoracion valoracion)
    {
        return new ValoracionDto(
            Puntuacion: valoracion.Puntuacion,
            Texto: valoracion.Texto,
            Fecha: valoracion.Fecha
        );
    }
}
