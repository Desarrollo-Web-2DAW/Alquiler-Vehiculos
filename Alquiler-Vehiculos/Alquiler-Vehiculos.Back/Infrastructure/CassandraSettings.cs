namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
///     Configuración de conexión a Cassandra.
/// </summary>
public class CassandraSettings {
    public const string SectionName = "Cassandra";

    // Permite desactivar Cassandra en entornos de test o E2E sin nodo activo.
    public bool Enabled { get; set; } = true;

    // Nodos de contacto del clúster.
    public string[] Hosts { get; set; } = [];

    // Puerto del protocolo CQL.
    public int Port { get; set; } = 9042;

    // Keyspace de la aplicación.
    public string Keyspace { get; set; } = "alquiler_vehiculos";
}
