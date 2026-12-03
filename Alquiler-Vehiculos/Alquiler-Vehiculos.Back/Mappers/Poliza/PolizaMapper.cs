using Alquiler_Vehiculos.Dto.Poliza;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Mappers.Poliza;

/// <summary>
/// Métodos de extensión para intercambiar datos entre el modelo de póliza y sus DTO.
/// </summary>
public static class PolizaMapper {
    /// <summary>
    /// Parte de un <see cref="CreatePolizaDto"/> para crear un modelo de póliza.
    /// </summary>
    /// <param name="dto">Datos proporcionados por el cliente.</param>
    /// <param name="id">Identificador opcional. Si es cero, PostgreSQL lo genera al insertar.</param>
    /// <returns>Modelo con los datos de creación y los metadatos iniciales.</returns>
    public static PolizaModel ToPoliza(this CreatePolizaDto dto, long id = 0) {
        return new PolizaModel {
            Id = id,
            Nombre = dto.Nombre,
            Descripcion = dto.Descripcion,
            IncrementoDiario = dto.IncrementoDiario,
            Activo = dto.Activo,
            IsDeleted = false,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = null,
            DeletedAt = null
        };
    }

    /// <summary>
    /// Parte de un <see cref="UpdatePolizaDto"/> para crear un modelo con los datos de actualización.
    /// El repositorio conserva el identificador y los metadatos de la póliza existente.
    /// </summary>
    /// <param name="dto">Datos proporcionados por el cliente.</param>
    /// <returns>Modelo con los campos que se desean actualizar.</returns>
    public static PolizaModel ToPoliza(this UpdatePolizaDto dto) {
        return new PolizaModel {
            Nombre = dto.Nombre,
            Descripcion = dto.Descripcion,
            IncrementoDiario = dto.IncrementoDiario,
            Activo = dto.Activo
        };
    }

    /// <summary>
    /// Parte del modelo de póliza para crear un <see cref="PolizaDto"/>.
    /// </summary>
    /// <param name="polizaModel">Modelo de póliza.</param>
    /// <returns>DTO con los datos de salida de la póliza.</returns>
    public static PolizaDto ToDto(this PolizaModel polizaModel) {
        return new PolizaDto {
            Id = polizaModel.Id,
            Nombre = polizaModel.Nombre,
            Descripcion = polizaModel.Descripcion,
            IncrementoDiario = polizaModel.IncrementoDiario,
            IsActivo = polizaModel.Activo
        };
    }
}
