using Alquiler_Vehiculos.Repositories.Analytics;
using Cassandra;
using Serilog;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
///     Configuración y registro de la conexión a Cassandra.
/// </summary>
public static class CassandraConfig {
    public static async Task AddCassandraAsync(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment) {
        var settings = configuration
            .GetSection(CassandraSettings.SectionName)
            .Get<CassandraSettings>() ?? new CassandraSettings();

        if (!settings.Enabled || environment.IsEnvironment("Testing")) {
            Log.Information(
                "Cassandra deshabilitada (Enabled={Enabled}, Environment={Environment}); se registra NoOpEstadisticasRepository.",
                settings.Enabled, environment.EnvironmentName);
            services.AddSingleton(settings);
            services.AddScoped<IEstadisticasRepository, NoOpEstadisticasRepository>();
            return;
        }

        // Soporte adicional por si alguien define Cassandra__Hosts=host1,host2 en vez de Cassandra__Hosts__0
        if (settings.Hosts.Length == 0) {
            var hostsRaw = configuration[$"{CassandraSettings.SectionName}:Hosts"];
            if (!string.IsNullOrWhiteSpace(hostsRaw)) {
                settings.Hosts = hostsRaw
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
        }

        if (settings.Hosts.Length == 0)
            throw new InvalidOperationException("No se han configurado los nodos de Cassandra.");

        if (string.IsNullOrWhiteSpace(settings.Keyspace) ||
            !settings.Keyspace.All(c => char.IsLetterOrDigit(c) || c == '_'))
            throw new InvalidOperationException("El nombre del keyspace de Cassandra no es válido.");

        Log.Information("Conectando a Cassandra: {Hosts}:{Port}", string.Join(",", settings.Hosts), settings.Port);

        var cluster = Cluster.Builder()
            .AddContactPoints(settings.Hosts)
            .WithPort(settings.Port)
            .Build();

        // Creamos el keyspace antes de abrir la sesión de la aplicación.
        using (var systemSession = cluster.Connect()) {
            systemSession.Execute($@"
                CREATE KEYSPACE IF NOT EXISTS {settings.Keyspace}
                WITH replication = {{
                    'class': 'SimpleStrategy',
                    'replication_factor': 1
                }};");
        }

        var session = cluster.Connect(settings.Keyspace);

        // Creamos las tablas de forma asíncrona.
        await CassandraSchemaExtensions.CreateSchema(session);

        services.AddSingleton(settings);
        services.AddSingleton(cluster);
        services.AddSingleton(session);
        services.AddScoped<IEstadisticasRepository, EstadisticasRepository>();
    }
}
