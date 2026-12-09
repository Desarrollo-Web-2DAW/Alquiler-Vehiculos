using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Models.Reservas;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Alquiler_Vehiculos.Data.Seed.Reservas;

/// <summary>
/// Datos iniciales de extras ficticios para el catálogo de reservas.
/// </summary>
public static class ExtraSeeder
{
    /// <summary>
    /// Inserta los extras iniciales únicamente si la tabla está vacía,
    /// sin modificar ni eliminar datos existentes.
    /// El esquema de PostgreSQL debe estar creado antes de llamar a este método.
    /// </summary>
    public static async Task SeedAsync(AppDbContextUsuarios context)
    {
        if (await context.Extras.IgnoreQueryFilters().AnyAsync())
        {
            Log.Information("Extras: ya existen datos, no se ejecuta la semilla.");
            return;
        }

        var extras = BuildExtras(DateTime.UtcNow);

        context.Extras.AddRange(extras);
        await context.SaveChangesAsync();

        Log.Information("Insertados {Count} extras de semilla.", extras.Length);
    }

    /// <summary>
    /// Construye los extras iniciales del catálogo.
    /// </summary>
    /// <param name="fecha">Fecha de creación de los registros.</param>
    /// <returns>Array de extras iniciales.</returns>
    internal static Extra[] BuildExtras(DateTime fecha)
    {
        return
        [
            new Extra(
                Guid.Empty,
                "GPS",
                "Sistema de navegación GPS integrado para facilitar los desplazamientos.",
                8.00m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "Silla infantil",
                "Silla infantil homologada para el transporte seguro de niños.",
                6.50m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "Elevador infantil",
                "Elevador homologado para niños que necesitan un sistema de retención adaptado.",
                4.00m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "WiFi portátil",
                "Dispositivo WiFi portátil con conexión a Internet durante el alquiler.",
                5.00m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "Portaequipajes",
                "Portaequipajes adicional para aumentar la capacidad de almacenamiento del vehículo.",
                7.50m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "Cadenas de nieve",
                "Juego de cadenas para mejorar la tracción en condiciones de nieve.",
                3.50m,
                true,
                fecha,
                null,
                null
            ),

            new Extra(
                Guid.Empty,
                "Kit de limpieza",
                "Kit básico de limpieza para mantener el interior del vehículo.",
                2.50m,
                false,
                fecha,
                null,
                null
            )
        ];
    }
}