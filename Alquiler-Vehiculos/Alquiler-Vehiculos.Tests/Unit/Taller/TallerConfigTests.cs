using Alquiler_Vehiculos.Dto.Taller;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Taller.Transactions;
using Alquiler_Vehiculos.Validators.Taller;
using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Alquiler_Vehiculos.Tests.Unit.Taller;

/// <summary>
/// Tests unitarios del registro del módulo de taller en el contenedor (TallerConfig).
/// Requisito cubierto: RF-08 (todo el módulo resoluble con una línea en Program.cs).
/// </summary>
[Category("Unit")]
public class TallerConfigTests {
    /// <summary>
    /// Dado que se registra el módulo, cuando se revisan sus registros, entonces el
    /// repositorio es el de EF Core con ámbito por petición (comparte el contexto del
    /// vehículo), el servicio también es por petición y el validador es único.
    /// No se resuelven: repositorio y servicio necesitan el contexto del catálogo, que
    /// registra su propio módulo; la persistencia se prueba en integración.
    /// </summary>
    [Test]
    public void AddTallerServices_RegistraRepositorioEfServicioYValidadorConSuCicloDeVida() {
        // Arrange
        var servicios = new ServiceCollection();

        // Act
        servicios.AddTallerServices();

        // Assert
        Registro<IParteTallerRepository>(servicios).Should().Be((typeof(ParteTallerRepository), ServiceLifetime.Scoped));
        Registro<ITallerTransactionsService>(servicios).Should().Be((typeof(TallerTransactionsService), ServiceLifetime.Scoped));
        Registro<IParteTallerService>(servicios).Should().Be((typeof(ParteTallerService), ServiceLifetime.Scoped));
        Registro<IValidator<AbrirParteDto>>(servicios).Should().Be((typeof(AbrirParteValidator), ServiceLifetime.Singleton));
    }

    private static (Type? Implementacion, ServiceLifetime Vida) Registro<T>(IServiceCollection servicios) {
        var descriptor = servicios.Single(d => d.ServiceType == typeof(T));
        return (descriptor.ImplementationType, descriptor.Lifetime);
    }
}
