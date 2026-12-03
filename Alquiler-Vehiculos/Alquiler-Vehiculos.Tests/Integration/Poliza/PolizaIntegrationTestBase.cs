using Alquiler_Vehiculos.Data.Context;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Alquiler_Vehiculos.Tests.Integration.Poliza;

public abstract class PolizaIntegrationTestBase {
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("polizas_tests").Build();
    private DbContextOptions<PostgreDbContext> _options = null!;

    [OneTimeSetUp]
    public async Task ArrancarPostgreSql() {
        try {
            await _postgres.StartAsync();
            _options = new DbContextOptionsBuilder<PostgreDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options;
            await using var db = CrearContexto();
            await db.Database.MigrateAsync();
        } catch {
            await _postgres.DisposeAsync();
            throw;
        }
    }

    [SetUp]
    public async Task LimpiarDatos() {
        await using var db = CrearContexto();
        await db.Polizas.ExecuteDeleteAsync();
    }

    [OneTimeTearDown]
    public async Task EliminarPostgreSql() => await _postgres.DisposeAsync();

    protected PostgreDbContext CrearContexto() => new(_options);
}
