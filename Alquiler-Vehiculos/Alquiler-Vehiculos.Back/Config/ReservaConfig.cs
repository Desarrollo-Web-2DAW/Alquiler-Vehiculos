using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;

namespace Alquiler_Vehiculos.Config;

/// <summary>
/// Registro en DI de los módulos de Reservas y Pagos (RF-21 a RF-33, RNF-03).
/// </summary>
public static class ReservasConfig {
    public static IServiceCollection AddReservasServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment environment) {
        var encryptionKey = configuration["Pagos:EncryptionKey"];
        if (string.IsNullOrWhiteSpace(encryptionKey)) {
            if (environment.IsDevelopment() || environment.IsEnvironment("Testing")) {
                encryptionKey = "ClaveDesarrolloSoloPruebasTarjetasMinimo32Bytes!";
            } else {
                throw new InvalidOperationException(
                    "Falta 'Pagos:EncryptionKey'. En producción debe inyectarse por variable de entorno (Pagos__EncryptionKey).");
            }
        }

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ITarjetaService>(_ => new TarjetaCryptoService(encryptionKey));
        services.AddSingleton<IPasarelaPagoService, SimulatedPasarelaPagoService>();
        services.AddScoped<ICatalogoReservaProvider, CatalogoReservaProvider>();
        services.AddScoped<IReservaService, ReservaService>();
        services.AddScoped<IPagoService, PagoService>();
        services.AddScoped<IReservaCaducidadService, ReservaCaducidadService>();
        services.AddHostedService<ReservaCaducidadWorker>();
        services.AddScoped<IReservaNoPresentadoService, ReservaNoPresentadoService>();
        services.AddHostedService<ReservaNoPresentadoWorker>();
        return services;
    }
}
