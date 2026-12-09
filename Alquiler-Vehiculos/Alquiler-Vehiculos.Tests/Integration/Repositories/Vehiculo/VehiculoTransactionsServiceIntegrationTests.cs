using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories;

/// <summary>
/// Integración de <see cref="VehiculoTransactionsService"/> con PostgreSQL real: repositorios y gestor
/// transaccional reales compartiendo contexto. Comprueba que vehículo y foto cambian juntos y que,
/// si falla la parte de la foto, la escritura del vehículo se revierte de verdad.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class VehiculoTransactionsServiceIntegrationTests : RepositoryTestBase {
    private static VehiculoTransactionsService CrearServicio(PostgreDbContext db, IFotoRepositoryRefactor? fotos = null) =>
        new(
            new VehiculoRepository(db, NullLogger<VehiculoRepository>.Instance),
            fotos ?? new FotoRepository(db, NullLogger<FotoRepository>.Instance),
            new EfTransactionManager(db, NullLogger<EfTransactionManager>.Instance),
            NullLogger<VehiculoTransactionsService>.Instance);

    private async Task CambiarEstado(string id, EstadoVehiculo estado, bool activo) {
        await using var db = CrearContexto();
        await db.Vehiculos.Where(v => v.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Estado, estado).SetProperty(v => v.Activo, activo));
    }

    private async Task DarDeBajaFoto(string nombre) {
        await using var db = CrearContexto();
        await db.Fotos.Where(f => f.Nombre == nombre)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Activo, false).SetProperty(f => f.DeletedAt, Fecha));
    }

    private async Task<(VehiculoModel Vehiculo, Foto Foto)> Leer(string id) {
        await using var lectura = CrearContexto();
        var vehiculo = await lectura.Vehiculos.AsNoTracking().SingleAsync(v => v.Id == id);
        var foto = await lectura.Fotos.AsNoTracking().SingleAsync(f => f.Nombre == vehiculo.FotoFk);
        return (vehiculo, foto);
    }

    // ───────────────────────────── SoftDeleteAsync ─────────────────────────────

    [Test]
    public async Task SoftDeleteAsync_VehiculoDisponible_ConfirmaLaBajaDeVehiculoYFoto() {
        // Arrange
        var original = await GuardarVehiculo();
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).SoftDeleteAsync(original.Id);

        // Assert
        resultado.Value.Should().BeTrue();
        var (vehiculo, foto) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((false, EstadoVehiculo.Retirado));
        vehiculo.DeletedAt.Should().NotBeNull();
        foto.Activo.Should().BeFalse();
        foto.DeletedAt.Should().NotBeNull();
    }

    [Test]
    public async Task SoftDeleteAsync_FallaLaBajaDeLaFoto_RevierteLaBajaDelVehiculo() {
        // Arrange: solo la foto se simula; el vehículo se escribe de verdad y debe deshacerse.
        var original = await GuardarVehiculo();
        var fotos = new Mock<IFotoRepositoryRefactor>();
        fotos.Setup(r => r.SoftDelete(original.FotoFk)).ReturnsAsync(false);
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db, fotos.Object).SoftDeleteAsync(original.Id);

        // Assert
        resultado.Error.Should().Be(FotoError.NoSePudoDarDeBaja(original.FotoFk));
        var (vehiculo, foto) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((true, EstadoVehiculo.Disponible));
        vehiculo.DeletedAt.Should().BeNull();
        foto.Activo.Should().BeTrue();
    }

    [TestCase(EstadoVehiculo.Reservado)]
    [TestCase(EstadoVehiculo.EnAlquiler)]
    [TestCase(EstadoVehiculo.Mantenimiento)]
    public async Task SoftDeleteAsync_VehiculoNoDisponible_DevuelveConflictoYNoCambiaNada(EstadoVehiculo estado) {
        // Arrange
        var original = await GuardarVehiculo();
        await CambiarEstado(original.Id, estado, activo: true);
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).SoftDeleteAsync(original.Id);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoDisponibleParaBaja(estado));
        var (vehiculo, foto) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((true, estado));
        foto.Activo.Should().BeTrue();
    }

    [Test]
    public async Task SoftDeleteAsync_VehiculoInexistente_Devuelve404() {
        // Arrange
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).SoftDeleteAsync("no-existe");

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo("no-existe"));
    }

    // ───────────────────────────── RestoreAsync ─────────────────────────────

    [Test]
    public async Task RestoreAsync_VehiculoRetirado_ConfirmaLaRestauracionDeVehiculoYFoto() {
        // Arrange
        var original = await GuardarVehiculo(activo: false);
        await DarDeBajaFoto(original.FotoFk);
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).RestoreAsync(original.Id);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Estado.Should().Be(EstadoVehiculo.Disponible);
        var (vehiculo, foto) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((true, EstadoVehiculo.Disponible));
        vehiculo.DeletedAt.Should().BeNull();
        foto.Activo.Should().BeTrue();
        foto.DeletedAt.Should().BeNull();
    }

    [Test]
    public async Task RestoreAsync_FallaLaRestauracionDeLaFoto_RevierteLaDelVehiculo() {
        // Arrange
        var original = await GuardarVehiculo(activo: false);
        await DarDeBajaFoto(original.FotoFk);
        var fotos = new Mock<IFotoRepositoryRefactor>();
        fotos.Setup(r => r.Restore(original.FotoFk)).ReturnsAsync((Foto?)null);
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db, fotos.Object).RestoreAsync(original.Id);

        // Assert
        resultado.Error.Should().Be(FotoError.NoSePudoRestaurar(original.FotoFk));
        var (vehiculo, foto) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((false, EstadoVehiculo.Retirado));
        foto.Activo.Should().BeFalse();
    }

    [Test]
    public async Task RestoreAsync_VehiculoActivo_DevuelveConflictoYNoCambiaNada() {
        // Arrange
        var original = await GuardarVehiculo();
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).RestoreAsync(original.Id);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoRetiradoParaRestaurar(EstadoVehiculo.Disponible));
        var (vehiculo, _) = await Leer(original.Id);
        (vehiculo.Activo, vehiculo.Estado).Should().Be((true, EstadoVehiculo.Disponible));
    }

    [Test]
    public async Task RestoreAsync_VehiculoInexistente_Devuelve404() {
        // Arrange
        await using var db = CrearContexto();

        // Act
        var resultado = await CrearServicio(db).RestoreAsync("no-existe");

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo("no-existe"));
    }
}
