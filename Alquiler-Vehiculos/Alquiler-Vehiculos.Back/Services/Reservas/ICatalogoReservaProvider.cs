using Alquiler_Vehiculos.Dto.Reservas;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
///     Contrato del adaptador hacia el catálogo (Vehículos en PostgreDbContext y Pólizas/Extras).
/// </summary>
public interface ICatalogoReservaProvider {
    /// <summary>Busca un vehículo activo por su identificador corto.</summary>
    Task<VehiculoCatalogoDto?> FindVehiculoByIdAsync(string vehiculoId);

    /// <summary>Busca un vehículo activo por su matrícula.</summary>
    Task<VehiculoCatalogoDto?> FindVehiculoByMatriculaAsync(string matricula);

    /// <summary>Devuelve los vehículos activos de la flota o filtrados por categoría.</summary>
    Task<IReadOnlyList<VehiculoCatalogoDto>> FindVehiculosActivosAsync(string? categoria = null);

    /// <summary>Actualiza el estado operativo de un vehículo tras una transición de reserva (RF-33).</summary>
    Task ActualizarEstadoVehiculoAsync(string vehiculoId, string nuevoEstado);

    /// <summary>Obtiene la póliza solicitada o la póliza básica por defecto (RF-23).</summary>
    Task<PolizaModel?> FindPolizaAsync(Guid? polizaId);

    /// <summary>Resuelve los extras seleccionados con sus tarifas diarias (RF-24).</summary>
    Task<IReadOnlyList<ExtraSeleccionado>> FindExtrasAsync(IEnumerable<(Guid ExtraId, int Cantidad)> extras);
}
