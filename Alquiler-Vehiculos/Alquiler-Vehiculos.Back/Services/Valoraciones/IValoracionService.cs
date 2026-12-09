using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Valoraciones;

/// <summary>
/// Define las operaciones del servicio de valoraciones.
/// Gestiona la creación, actualización, eliminación y consulta
/// de valoraciones asociadas a las reservas.
/// </summary>
public interface IValoracionService {
    /// <summary>
    /// Crea una valoración asociada a una reserva finalizada.
    /// Comprueba que la reserva exista, pertenezca al cliente
    /// y no tenga ya una valoración asociada.
    /// </summary>
    /// <param name="item">Datos necesarios para crear la valoración.</param>
    /// <param name="clienteId">Identificador del cliente que realiza la valoración.</param>
    /// <returns>
    /// La valoración creada o un error de dominio si no se cumplen
    /// las condiciones necesarias.
    /// </returns>
    Task<Result<ValoracionDto, DomainError>> Create(
        CreateValoracionDto item,
        Guid clienteId);

    /// <summary>
    /// Actualiza una valoración existente.
    /// Comprueba que la valoración exista y pertenezca al cliente
    /// que solicita la modificación.
    /// </summary>
    /// <param name="item">Nuevos datos de la valoración.</param>
    /// <param name="key">Identificador de la valoración que se desea actualizar.</param>
    /// <param name="clienteId">Identificador del cliente propietario de la valoración.</param>
    /// <returns>
    /// La valoración actualizada o un error de dominio si no existe
    /// o el cliente no tiene permisos para modificarla.
    /// </returns>
    Task<Result<ValoracionDto, DomainError>> Update(
        UpdateValoracionDto item,
        Guid key,
        Guid clienteId);

    /// <summary>
    /// Elimina una valoración existente.
    /// Comprueba que la valoración exista y pertenezca al cliente
    /// que solicita su eliminación.
    /// </summary>
    /// <param name="key">Identificador de la valoración que se desea eliminar.</param>
    /// <param name="clienteId">Identificador del cliente propietario de la valoración.</param>
    /// <returns>
    /// True si la valoración se ha eliminado correctamente
    /// o un error de dominio si no existe, no pertenece al cliente
    /// o se produce un error durante el borrado.
    /// </returns>
    Task<Result<bool, DomainError>> Delete(
        Guid key,
        Guid clienteId);

    /// <summary>
    /// Obtiene la valoración asociada a una reserva.
    /// Permite consultar si una reserva dispone de una valoración
    /// y recuperar los datos de la misma.
    /// </summary>
    /// <param name="reservaId">Identificador de la reserva.</param>
    /// <returns>
    /// La valoración asociada a la reserva o un error de dominio
    /// si no existe ninguna valoración.
    /// </returns>
    Task<Result<ValoracionDto, DomainError>> GetByReservaId(
        Guid reservaId);
}
