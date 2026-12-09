using System.Globalization;
using System.Text;
using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Middleware;
using Alquiler_Vehiculos.Services.Analytics;
using FluentValidation;
using Microsoft.AspNetCore.Localization;
using Serilog;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
Log.Logger = SerilogConfig.Configure().CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog(Log.Logger);

try {
    Log.Information("Iniciando la aplicación...");

    builder.Services.Configure<ApiSettings>(builder.Configuration.GetSection("Api"));
    builder.Services.AddOpenApi();
    builder.Services.AddSwagger();
    builder.Services.AddDatabase(builder.Configuration, builder.Environment);
    builder.Services.AddIdentityConfiguration(builder.Configuration, builder.Environment);
    builder.Services.AddControllers();
    builder.Services.AddHealthChecks();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddValidatorsFromAssemblyContaining<Program>();

    builder.Services.AddCache(builder.Configuration);
    builder.Services.AddEmailNotifications(builder.Configuration);
    builder.Services.AddTallerServices();
    builder.Services.AddRealtimeSignalR(builder.Configuration);
    builder.Services.AddOficinaServices();
    builder.Services.AddPolizaServices();
    builder.Services.AddExtraServices();
    builder.Services.AddCatalogoServices(builder.Configuration);
    builder.Services.AddClientes();
    builder.Services.AddReservasServices(builder.Configuration, builder.Environment);
    await builder.Services.AddCassandraAsync(builder.Configuration, builder.Environment);
    builder.Services.AddScoped<IEstadisticasService, EstadisticasService>();
    if (!builder.Environment.IsEnvironment("Testing")
        && builder.Configuration.GetValue("Cassandra:Enabled", true)) {
        builder.Services.AddHostedService<EstadisticasBackgroundWorker>();
    }

    var app = builder.Build();

    app.UseGlobalExceptionHandler();
    var localizationOptions = new RequestLocalizationOptions {
        DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture),
        SupportedCultures = [CultureInfo.InvariantCulture],
        SupportedUICultures = [CultureInfo.InvariantCulture]
    };
    localizationOptions.RequestCultureProviders.Clear();
    app.UseRequestLocalization(localizationOptions);
    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment()) {
        app.MapOpenApi();
        app.UseSwaggerUiIfDevelopment();
    }
    else if (!app.Environment.IsEnvironment("Testing")) app.UseHttpsRedirection();

    app.UseCors(SignalRExtensions.CorsPolicy);
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapHealthChecks("/health");
    app.MapControllers();
    app.MapSignalRHubs();

    await app.InitializeDatabaseAsync();
    await app.InitializeCatalogoModuleAsync();
    if (app.Environment.IsDevelopment())
        await Alquiler_Vehiculos.Data.Seed.OperativaSeeder.SeedAsync(app.Services);

    await app.RunAsync();
}
catch (HostAbortedException) {
    // Normal al ejecutar `dotnet ef`.
}
catch (Exception ex) {
    Log.Fatal(ex, "La aplicación terminó de forma inesperada");
}
finally {
    await Log.CloseAndFlushAsync();
}

public partial class Program;