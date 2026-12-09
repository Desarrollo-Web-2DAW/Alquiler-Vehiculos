using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Data.Seed.Reservas;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
/// Inicialización del esquema de PostgreSQL y siembra de datos iniciales (RI-03).
/// </summary>
public static class DatabaseInitializationExtensions {
    /// <summary>
    /// Aplica migraciones pendientes y siembra los datos iniciales idempotentes (perfiles, oficina y extras).
    /// Solo recrea la base desde cero si en desarrollo se activa explícitamente <c>Database:ResetOnStartup=true</c>.
    /// Las pólizas se inicializan en el contexto del catálogo.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app) {
        Log.Information("Inicializando base de datos...");

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContextUsuarios>();

        if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:ResetOnStartup")) {
            Log.Warning("[DESARROLLO] Database:ResetOnStartup=true — recreando base de datos desde cero...");
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.MigrateAsync();

        await IdentitySeeder.SeedAsync(app.Services, app.Configuration);
        await ExtraSeeder.SeedAsync(db);

        Log.Information("Base de datos inicializada correctamente.");
    }
}
