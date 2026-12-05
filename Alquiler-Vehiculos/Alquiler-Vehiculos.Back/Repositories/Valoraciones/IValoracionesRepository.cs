using Alquiler_Vehiculos.Models.Valoraciones;

namespace Alquiler_Vehiculos.Repositories.Valoraciones;

public interface IValoracionesRepository
{
    
    /// <summary>
    /// Comprueba si una reserva ya tiene una valoración asociada.
    /// </summary>
    /// <param name="reservaId">Identificador de la reserva.</param>
    /// <returns>True si ya existe una valoración para esa reserva.</returns>
    Task<bool> ExistsByReservaId(Guid reservaId);

    /// <summary>
    /// Crea una nueva valoración.
    /// </summary>
    /// <param name="valoracion">Valoración que se desea crear.</param>
    /// <returns>Valoración creada.</returns>
    Task<Valoracion> Create(Valoracion valoracion);

    /// <summary>
    /// Actualiza una valoración existente.
    /// </summary>
    /// <param name="id">Identificador de la valoración.</param>
    /// <param name="valoracion">Nuevos datos de la valoración.</param>
    /// <returns>Valoración actualizada o null si no existe.</returns>
    Task<Valoracion?> Update(Guid id, Valoracion valoracion);
    
    /// <summary>
    /// Obtiene una valoración mediante el identificador de su reserva.
    /// </summary>
    /// <param name="reservaId">Identificador de la reserva.</param>
    /// <returns>Valoración encontrada o null si no existe.</returns>
    Task<Valoracion?> GetByReservaId(Guid reservaId);

    /// <summary>
    /// Elimina una valoración por su identificador.
    /// </summary>
    /// <param name="id">Identificador de la valoración.</param>
    /// <returns>True si se ha eliminado correctamente.</returns>
    Task<bool> Delete(Guid id);
    
    /// <summary>
    /// Obtiene una valoración por su identificador.
    /// </summary>
    /// <param name="id">Identificador de la valoración.</param>
    /// <returns>Valoración encontrada o null si no existe.</returns>
    Task<Valoracion?> GetById(Guid id);
    
    /// <summary>
    /// Obtiene todas las valoraciones asociadas a un vehículo.
    /// </summary>
    /// <param name="vehiculoId">Identificador del vehículo.</param>
    /// <returns>Listado de valoraciones del vehículo.</returns>
    Task<IEnumerable<Valoracion>> GetByVehiculoId(string vehiculoId);
}