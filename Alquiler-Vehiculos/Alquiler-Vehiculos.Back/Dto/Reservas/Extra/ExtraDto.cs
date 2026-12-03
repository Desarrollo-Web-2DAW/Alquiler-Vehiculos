namespace Alquiler_Vehiculos.Dto.Reservas.Extra;

/// <summary>
/// DTO que representa un extra o servicio adicional
/// y contiene sus datos y metadatos de gestión.
/// </summary>
/// <param name="Id">
/// Identificador único del extra.
/// </param>
/// <param name="Nombre">
/// Nombre del extra o servicio adicional.
/// </param>
/// <param name="Descripción">
/// Descripción detallada del extra y sus características.
/// </param>
/// <param name="PrecioBaseDia">
/// Precio por el uso de un día del extra
/// </param>
/// <param name="IsActive">
/// Indica si el extra está activo y disponible para su contratación.
/// </param>
/// <param name="CreatedAt">
/// Fecha y hora de creación del registro.
/// </param>
/// <param name="UpdatedAt">
/// Fecha y hora de la última modificación.
/// Es null si nunca se ha modificado.
/// </param>
/// <param name="DeletedAt">
/// Fecha y hora de eliminación lógica del registro.
/// Es null si el registro no ha sido eliminado.
/// </param>
public record ExtraDto(
    Guid Id,
    string Nombre,
    string Descripción,
    decimal PrecioBaseDia,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? DeletedAt
);
