using Alquiler_Vehiculos.Data.Context;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
/// Inicialización del esquema de PostgreSQL y siembra de datos iniciales (RI-03).
/// </summary>
public static class DatabaseInitializationExtensions {
    /// <summary>
    /// En desarrollo borra y recrea la base de usuarios; en producción solo aplica migraciones.
    /// Después siembra los perfiles.
    /// Las pólizas se inicializan en el contexto del catálogo.
    /// </summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app) {
        Log.Information("Inicializando base de datos...");

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContextUsuarios>();

        if (app.Environment.IsDevelopment()) {
            Log.Warning("[DESARROLLO] Recreando base de datos desde cero...");
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.MigrateAsync();

        await IdentitySeeder.SeedAsync(app.Services, app.Configuration);

        Log.Information("Base de datos inicializada correctamente.");
    }
}
