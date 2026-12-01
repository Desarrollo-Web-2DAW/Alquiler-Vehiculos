using Alquiler_Vehiculos.Services.Reserva;

namespace Alquiler_Vehiculos.Config;

using Alquiler_Vehiculos.Services.Reservas;


/// <summary>
/// Registro en DI del módulo de Reservas (RF-25 a RF-33).
/// </summary>
public static class ReservasConfig {
    public static IServiceCollection AddReservasServices(this IServiceCollection services) {
        services.AddScoped<ICatalogoReservaProvider, CatalogoReservaProvider>();
        services.AddScoped<IReservaService, ReservaService>();
        return services;
    }
}