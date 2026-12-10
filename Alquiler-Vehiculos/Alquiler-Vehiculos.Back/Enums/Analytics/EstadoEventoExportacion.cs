namespace Alquiler_Vehiculos.Enums.Analytics;

/// <summary>
///     Estado de exportación de un evento desde PostgreSQL a Cassandra.
/// </summary>
public enum EstadoEventoExportacion {
    Pendiente,
    Exportado,
    Fallido
}
