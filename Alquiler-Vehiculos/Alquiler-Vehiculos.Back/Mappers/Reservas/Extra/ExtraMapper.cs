using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Models.Reservas;

namespace Alquiler_Vehiculos.Mappers.Reservas.Extra;

/// <summary>
/// Clase estática que proporciona métodos de extensión
/// para intercambiar datos entre los DTO y la entidad Extra.
/// </summary>
public static class ExtraMapper
{
    /// <summary>
    /// Parte de un <see cref="CreateExtraDto"/> para crear un modelo Extra.
    /// </summary>
    /// <param name="dto">
    /// DTO con los datos proporcionados por el cliente.
    /// </param>
    /// <param name="id">
    /// Identificador opcional del extra. Por defecto se genera al insertar.
    /// </param>
    /// <returns>Una instancia de <see cref="Extra"/>.</returns>
    public static Models.Reservas.Extra ToModel(this CreateExtraDto dto, Guid id = default)
    {
        return new Models.Reservas.Extra(
            Id: id,
            Nombre: dto.Nombre,
            Descripción: dto.Descripción,
            PrecioBaseDia: dto.PrecioBaseDia,
            IsActive: true,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: null,
            DeletedAt: null
        );
    }

    /// <summary>
    /// Parte de un <see cref="Extra"/> para crear un ExtraDto.
    /// </summary>
    /// <param name="extra">Modelo del extra.</param>
    /// <returns>Un <see cref="ExtraDto"/> con todos sus datos y metadatos.</returns>
    public static ExtraDto ToDto(this Models.Reservas.Extra extra)
    {
        return new ExtraDto(
            Id: extra.Id,
            Nombre: extra.Nombre,
            Descripción: extra.Descripción,
            PrecioBaseDia: extra.PrecioBaseDia,
            IsActive: extra.IsActive,
            CreatedAt: extra.CreatedAt,
            UpdatedAt: extra.UpdatedAt,
            DeletedAt: extra.DeletedAt
        );
    }
}