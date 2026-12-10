namespace Alquiler_Vehiculos.Models.Reservas;

/// <summary>
/// Representa un extra (servicio adicional) que puede contratarse
/// durante la reserva de un vehículo.
/// </summary>
/// <param name="Id">
/// Identificador único del extra.
/// </param>
/// <param name="Nombre">
/// Nombre del extra.
/// </param>
/// <param name="Descripción">
/// Descripción detallada del extra y de sus características.
/// </param>
/// <param name="PrecioBaseDia">
/// Precio por el uso de un día del extra
/// </param>
/// <param name="IsActive">
/// Indica si el extra está activo y disponible para su contratación.
/// </param>
/// <param name="CreatedAt">
/// Fecha y hora en la que se creó el registro.
/// </param>
/// <param name="UpdatedAt">
/// Fecha y hora de la última modificación del registro.
/// Es null si el registro nunca ha sido modificado.
/// </param>
/// <param name="DeletedAt">
/// Fecha y hora en la que se eliminó lógicamente el registro.
/// Es null si el registro no ha sido eliminado.
/// </param>
public record Extra(
    Guid Id,
    string Nombre,
    string Descripción,
    decimal PrecioBaseDia,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? DeletedAt
);
