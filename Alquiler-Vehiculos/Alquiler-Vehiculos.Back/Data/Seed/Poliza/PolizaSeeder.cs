using Alquiler_Vehiculos.Data.Context;
using Microsoft.EntityFrameworkCore;
using Serilog;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Data.Seed.Poliza;

/// <summary>Póliza básica obligatoria y pólizas ficticias de ejemplo para desarrollo.</summary>
public static class PolizaSeeder {
    /// <summary>
    /// Comprueba la básica en cualquier entorno y la crea si la tabla está vacía.
    /// Conserva los datos existentes y no inserta pólizas de ejemplo.
    /// </summary>
    /// <param name="context">Contexto con las migraciones ya aplicadas.</param>
    /// <returns>Tarea de comprobación e inicialización de la póliza básica.</returns>
    /// <exception cref="InvalidOperationException">Hay datos previos sin básica, varias básicas o una básica incoherente.</exception>
    public static async Task EnsureBasicaAsync(PostgreDbContext context) {
        var basicas = await context.Polizas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EsBasica)
            .ToListAsync();

        if (basicas.Count > 1) {
            throw new InvalidOperationException(
                "Hay varias pólizas marcadas como básicas. Revisa los datos antes de continuar; no se ha corregido ninguna automáticamente.");
        }

        if (basicas.Count == 1) {
            var basica = basicas[0];
            if (!basica.Activo || basica.IsDeleted || basica.IncrementoDiario != 0m) {
                throw new InvalidOperationException(
                    "La póliza básica debe estar activa, no eliminada y con incremento diario cero. Revisa los datos antes de continuar.");
            }

            Log.Information("Póliza básica: ya existe y es válida, se conservan sus datos.");
            return;
        }

        if (await context.Polizas.IgnoreQueryFilters().AnyAsync()) {
            throw new InvalidOperationException(
                "Existen pólizas anteriores, pero ninguna está marcada como básica. Hay que decidir cuál corresponde antes de continuar; no se identificará por nombre ni por precio.");
        }

        var nueva = BuildPolizaBasica(DateTime.UtcNow);
        context.Polizas.Add(nueva);
        await context.SaveChangesAsync();
        Log.Information("Póliza básica obligatoria creada con ID {Id}.", nueva.Id);
    }

    /// <summary>
    /// Inserta la básica y las tres pólizas de ejemplo si la tabla está vacía.
    /// Se llama únicamente en Development, sin borrar datos desde el seeder.
    /// </summary>
    /// <param name="context">Contexto de persistencia del catálogo.</param>
    /// <returns>Tarea de inserción de los datos iniciales.</returns>
    public static async Task SeedAsync(PostgreDbContext context) {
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
    /// <returns>Pólizas activas con identificadores GUID generados al construir los modelos.</returns>
    internal static PolizaModel[] BuildPolizas(DateTime fecha) {
        return [
            BuildPolizaBasica(fecha),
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

    /// <summary>Construye la póliza básica de incremento cero con un GUID generado por el modelo.</summary>
    /// <param name="fecha">Fecha de creación en UTC.</param>
    /// <returns>Póliza básica activa y no eliminada.</returns>
    internal static PolizaModel BuildPolizaBasica(DateTime fecha) {
        return new PolizaModel {
            EsBasica = true,
            Nombre = "Póliza base",
            Descripcion = "Póliza mínima incluida en todas las reservas, sin suplemento diario.",
            IncrementoDiario = 0m,
            Activo = true,
            CreatedAt = fecha
        };
    }
}
