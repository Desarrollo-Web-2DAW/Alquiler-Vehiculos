using System.Reflection;
using Microsoft.OpenApi;
using Serilog;
using Path = System.IO.Path;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
///     Extensiones de configuración de Swagger/OpenAPI con esquema JWT Bearer y comentarios XML
///     (adaptado del patrón de TiendaDawApi-NetCore/Infrastructures/SwaggerConfig.cs).
/// </summary>
public static class SwaggerConfig {
    /// <summary>
    ///     Registra Swagger/OpenAPI con autenticación Bearer JWT y documentación XML.
    /// </summary>
    public static IServiceCollection AddSwagger(this IServiceCollection services) {
        Log.Information("Configurando Swagger/OpenAPI...");

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options => {
            options.SwaggerDoc("v1", new OpenApiInfo {
                Title = "Alquiler-Vehiculos API",
                Version = "v1",
                Description = "API REST de gestión de alquiler de vehículos (Práctica 4 · 2º DAW · IES Luis Vives)."
            });

            options.CustomSchemaIds(type => type.FullName?.Replace("+", "."));

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "Bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Introduce tu token JWT usando el esquema Bearer"
            });

            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement {
                { new OpenApiSecuritySchemeReference("Bearer", document), new List<string>() }
            });

            var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFilename);
            if (File.Exists(xmlPath))
                options.IncludeXmlComments(xmlPath);
        });

        return services;
    }

    /// <summary>
    ///     Habilita Swagger y Swagger UI en /swagger únicamente en entorno Development.
    /// </summary>
    public static WebApplication UseSwaggerUiIfDevelopment(this WebApplication app) {
        if (!app.Environment.IsDevelopment()) return app;

        app.UseSwagger();
        app.UseSwaggerUI(options => {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Alquiler-Vehiculos API v1");
            options.RoutePrefix = "swagger";
            options.DocumentTitle = "Alquiler-Vehiculos API — Swagger";
        });

        app.Lifetime.ApplicationStarted.Register(() => {
            foreach (var url in app.Urls) {
                var baseUrl = url
                    .Replace("://[::]:", "://localhost:")
                    .Replace("://0.0.0.0:", "://localhost:")
                    .Replace("://+:", "://localhost:")
                    .Replace("://*:", "://localhost:")
                    .TrimEnd('/');
                Log.Information("Swagger UI disponible en: {SwaggerUrl}", $"{baseUrl}/swagger");
            }
        });

        return app;
    }
}
