using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Services.Reservas.Extra;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>Registro de las dependencias del módulo de extras (RF-24).</summary>
public static class ExtraConfig {

    /// <summary>
    /// Registra el repositorio y el servicio de extras.
    /// Los validadores se registran mediante AddValidatorsFromAssemblyContaining en Program.
    /// </summary>
    /// <param name="services">Contenedor de dependencias de la aplicación.</param>
    /// <returns>Contenedor con las dependencias de extras registradas.</returns>
    public static IServiceCollection AddExtraServices(this IServiceCollection services) {
        services.AddScoped<IExtraRepository, ExtraRepository>();
        services.AddScoped<IExtraService, ExtraService>();
        return services;
    }
}
