using Alquiler_Vehiculos.Data.Users;
using Microsoft.EntityFrameworkCore;
using Serilog;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Data.Seed.Poliza;

/// <summary>Póliza base sin suplemento y pólizas ficticias de ejemplo para desarrollo.</summary>
public static class PolizaSeeder {
    /// <summary>
    /// Inserta las pólizas si la tabla está vacía, sin borrar datos existentes.
    /// </summary>
    /// <param name="context">Contexto de persistencia de usuarios y reservas.</param>
    /// <returns>Tarea de inserción de los datos iniciales.</returns>
    public static async Task SeedAsync(AppDbContextUsuarios context) {
        if (await context.Polizas.IgnoreQueryFilters().AnyAsync()) {
            Log.Information("Pólizas: ya existen datos, no se ejecuta la semilla.");
            return;
        }

        var polizas = BuildPolizas(DateTime.UtcNow);
        context.Polizas.AddRange(polizas);
        await context.SaveChangesAsync();
        Log.Information("Insertadas {Count} pólizas de semilla.", polizas.Length);
    }

    /// <summary>Construye la póliza base y tres pólizas de ejemplo con sus fechas de creación.</summary>
    /// <param name="fecha">Fecha de creación en UTC.</param>
    /// <returns>Pólizas activas con identificadores pendientes de generar por PostgreSQL.</returns>
    internal static PolizaModel[] BuildPolizas(DateTime fecha) {
        return [
            new PolizaModel {
                Nombre = "Póliza base",
                Descripcion = "Póliza mínima incluida en todas las reservas, sin suplemento diario.",
                IncrementoDiario = 0m,
                Activo = true,
                CreatedAt = fecha
            },
            new PolizaModel {
                Nombre = "Cobertura ampliada",
                Descripcion = "Póliza ficticia de ejemplo con cobertura ampliada.",
                IncrementoDiario = 5m,
                Activo = true,
                CreatedAt = fecha
            },
            new PolizaModel {
                Nombre = "Cobertura premium",
                Descripcion = "Póliza ficticia de ejemplo con cobertura premium.",
                IncrementoDiario = 10m,
                Activo = true,
                CreatedAt = fecha
            },
            new PolizaModel {
                Nombre = "Cobertura completa",
                Descripcion = "Póliza ficticia de ejemplo con cobertura completa.",
                IncrementoDiario = 15m,
                Activo = true,
                CreatedAt = fecha
            }
        ];
    }
}
