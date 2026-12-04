using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Services.Poliza;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>Registro de las dependencias del módulo de pólizas.</summary>
public static class PolizaConfig {
    
    /// <summary>
    /// Registra el repositorio y el servicio de pólizas.
    /// Los validadores se registran mediante AddValidatorsFromAssemblyContaining en Program.
    /// </summary>
    /// <param name="services">Contenedor de dependencias de la aplicación.</param>
    /// <returns>Contenedor con las dependencias de pólizas registradas.</returns>
    public static IServiceCollection AddPolizaServices(this IServiceCollection services) {
        services.AddScoped<IPolizaRepository, PolizaRepository>();
        services.AddScoped<IPolizaService, PolizaService>();
        return services;
    }
}