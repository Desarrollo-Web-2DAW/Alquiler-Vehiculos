using Alquiler_Vehiculos.Repositories.Common;

namespace Alquiler_Vehiculos.Repositories.Reservas.Extra;

public interface IExtraRepository : ICrud<Models.Reservas.Extra, Guid>
{
    /// <summary>
    /// Comprueba si un extra existe en base a su Id
    /// </summary>
    /// <param name="key">El id</param>
    /// <returns>True si existe, false si no existe</returns>
    Task<bool> ExistById(Guid key);
    
    /// <summary>
    /// Obtiene un extra en base a su nombre.
    /// </summary>
    /// <param name="nombre">El nombre</param>
    /// <returns><see cref="Extra"/> si existe, null si no existe</returns>
    Task<Models.Reservas.Extra?> GetByNombre(string nombre);

    /// <summary>
    /// Comprueba si un extra existe en base a su nombre
    /// </summary>
    /// <param name="nombre">El nombre</param>
    ///<param name="key">El id del mismo Extra</param>
    /// <returns>True si existe, false si no existe</returns>
    Task<bool> ExistsByNombre(string nombre, Guid? key = null);
    
    /// <summary>
    /// Restaura un extra no activo
    /// </summary>
    /// <param name="key">El id</param>
    /// <returns>El extra restaurado</returns>
    Task<Models.Reservas.Extra?> Restore(Guid key);
    
    /// <summary>
    /// Elimina físicamente un Extra de la base de datos.
    /// </summary>
    Task<bool> HardDelete(Guid key);
    
    /// <summary>
    /// Obtiene todos los extra incluidos los no activos.
    /// </summary>
    Task<IEnumerable<Models.Reservas.Extra>> GetHistorico();
    
    /// <summary>
    /// Comprueba si un extra está siendo referenciado por alguna línea de reserva existente.
    /// </summary>
    /// <param name="key">Identificador único del extra.</param>
    /// <returns>True si tiene reservas asociadas, false en caso contrario.</returns>
    Task<bool> ExtraTieneReservasReferenciadas(Guid key);
}