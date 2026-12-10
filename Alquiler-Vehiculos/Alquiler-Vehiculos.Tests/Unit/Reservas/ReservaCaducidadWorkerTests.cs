using Alquiler_Vehiculos.Services.Reservas;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Reservas;

[TestFixture]
[Category("Unit")]
public class ReservaCaducidadWorkerTests {
    [Test]
    public async Task EjecutarPasadaAsync_InvocadaManualmente_CreaScopeYDelegaEnElServicio() {
        // Arrange
        var serviceMock = new Mock<IReservaCaducidadService>();
        serviceMock
            .Setup(s => s.ProcesarCaducadasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);
        var services = new ServiceCollection();
        services.AddScoped(_ => serviceMock.Object);
        await using var provider = services.BuildServiceProvider();
        var worker = new ReservaCaducidadWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ReservaCaducidadWorker>.Instance);
        // Act
        var caducadas = await worker.EjecutarPasadaAsync();
        // Assert
        caducadas.Should().Be(3);
        serviceMock.Verify(s => s.ProcesarCaducadasAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
    [Test]
    public async Task StartYStopAsync_DetencionInmediata_NoLanzaExcepcion() {
        // Arrange
        var services = new ServiceCollection();
        services.AddScoped(_ => new Mock<IReservaCaducidadService>().Object);
        await using var provider = services.BuildServiceProvider();
        var worker = new ReservaCaducidadWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ReservaCaducidadWorker>.Instance);
        // Act
        var accion = async () => {
            await worker.StartAsync(CancellationToken.None);
            await worker.StopAsync(CancellationToken.None);
        };
        // Assert
        await accion.Should().NotThrowAsync();
    }
}
