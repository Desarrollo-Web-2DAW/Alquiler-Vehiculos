using Alquiler_Vehiculos.Realtime;

namespace Alquiler_Vehiculos.Infrastructure;

public static class SignalRExtensions {
    public const string CorsPolicy = "SignalR";

    private static readonly string[] DefaultOrigins = [
        "http://localhost:5232",
        "http://localhost:8080",
        "http://localhost:5216"
    ];

    public static IServiceCollection AddRealtimeSignalR(
        this IServiceCollection services,
        IConfiguration? configuration = null) {
        var configuredOrigins = configuration?.GetSection("Cors:AllowedOrigins").Get<string[]>();
        var origins = configuredOrigins is { Length: > 0 } ? configuredOrigins : DefaultOrigins;

        services.AddCors(options => {
            options.AddPolicy(CorsPolicy, policy => {
                policy
                    .WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        services.AddSignalR()
            .AddHubOptions<NotificacionesHub>(options => {
                options.EnableDetailedErrors = true;
                options.MaximumReceiveMessageSize = 1024 * 4;
                options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            });

        return services;
    }

    public static IApplicationBuilder MapSignalRHubs(this IApplicationBuilder app) {
        var webApp = (WebApplication)app;
        webApp.MapHub<NotificacionesHub>("/hubs/notificaciones");
        return app;
    }
}