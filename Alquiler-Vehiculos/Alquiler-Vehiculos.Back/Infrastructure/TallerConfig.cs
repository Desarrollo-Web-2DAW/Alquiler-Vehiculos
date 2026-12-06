using Alquiler_Vehiculos.Dto.Taller;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Taller.Transactions;
using Alquiler_Vehiculos.Validators.Taller;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Alquiler_Vehiculos.Infrastructure;

/// <summary>
/// Registro del módulo de partes de taller en el contenedor (RF-08).
/// </summary>
public static class TallerConfig {
    /// <summary>
    /// Registra el repositorio, el servicio transaccional, el servicio y el validador del taller.
    /// El repositorio usa EF Core sobre el contexto del catálogo (<c>PostgreDbContext</c>),
    /// el mismo de los vehículos, y por eso tiene ámbito por petición. El servicio
    /// transaccional usa el <c>ITransactionManager</c> que registra el módulo del catálogo.
    /// </summary>
    /// <param name="services">Colección de servicios.</param>
    /// <returns>La misma colección, para encadenar.</returns>
    public static IServiceCollection AddTallerServices(this IServiceCollection services) {
        services.TryAddScoped<IParteTallerRepository, ParteTallerRepository>();
        services.TryAddScoped<ITallerTransactionsService, TallerTransactionsService>();
        services.TryAddScoped<IParteTallerService, ParteTallerService>();
        services.TryAddSingleton<IValidator<AbrirParteDto>, AbrirParteValidator>();
        return services;
    }
}
