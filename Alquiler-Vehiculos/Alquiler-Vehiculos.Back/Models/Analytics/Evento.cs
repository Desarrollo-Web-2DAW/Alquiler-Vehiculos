using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Models.Reservas;

namespace Alquiler_Vehiculos.Models.Analytics;

/// <summary>
///     Evento de negocio almacenado en PostgreSQL para su posterior
///     exportación a Cassandra (RF-39, RF-43 y RI-02).
/// </summary>
public class Evento {
    public Guid Id { get; set; } = Guid.NewGuid();

    // Reserva a la que pertenece. Es null para eventos de taller.
    public Guid? ReservaId { get; set; }
    public Reserva? Reserva { get; set; }

    // Identificador del vehículo del catálogo.
    public string VehiculoId { get; set; } = string.Empty;

    public TipoEvento Tipo { get; set; }

    public DateTime Fecha { get; set; } = DateTime.UtcNow;

    public decimal? Importe { get; set; }

    // Datos del vehículo congelados al producirse el evento.
    public string Marca { get; set; } = string.Empty;
    public string Modelo { get; set; } = string.Empty;
    public string TipoCategoria { get; set; } = string.Empty;

    // Datos de la póliza contratada, si corresponde.
    public Guid? PolizaId { get; set; }
    public string? NombrePoliza { get; set; }

    // Control de exportación a Cassandra.
    public EstadoEventoExportacion EstadoExportacion { get; set; } = EstadoEventoExportacion.Pendiente;

    public DateTime? FechaExportacion { get; set; }

    public int IntentosExportacion { get; set; }

    public string? UltimoError { get; set; }
}
