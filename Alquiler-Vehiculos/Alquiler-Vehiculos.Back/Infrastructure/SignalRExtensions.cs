using Alquiler_Vehiculos.Realtime;

namespace Alquiler_Vehiculos.Infrastructure;

public static class SignalRExtensions {
    public const string CorsPolicy = "SignalR";

    public static IServiceCollection AddRealtimeSignalR(
        this IServiceCollection services,
        IConfiguration? configuration = null) {
        var configuredOrigins = configuration?.GetSection("Cors:AllowedOrigins").Get<string[]>();
        services.AddCors(options => {
            options.AddPolicy(CorsPolicy, policy => {
                if (configuredOrigins is { Length: > 0 }) {
                    policy.WithOrigins(configuredOrigins);
                } else {
                    // En desarrollo permite abrir el cliente HTML/JS de SignalR directamente o con Live Server.
                    policy.SetIsOriginAllowed(_ => true);
                }

                policy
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
