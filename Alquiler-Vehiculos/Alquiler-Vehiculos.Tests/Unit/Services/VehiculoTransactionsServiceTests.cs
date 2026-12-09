using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

/// <summary>
/// Tests unitarios de <see cref="VehiculoTransactionsService"/>: cubren cada rama de decisión con
/// repositorios simulados. El gestor transaccional ejecuta la operación directamente; que el rollback
/// sea real se comprueba en <c>VehiculoTransactionsServiceIntegrationTests</c> contra PostgreSQL.
/// </summary>
[TestFixture]
[Category("Unit")]
public class VehiculoTransactionsServiceTests {
    private const string VehiculoId = "veh-1";
    private const string FotoId = "foto-1.jpg";

    private Mock<IVehiculoRepository> _vehiculos = null!;
    private Mock<IFotoRepositoryRefactor> _fotos = null!;
    private Mock<ITransactionManager> _transactions = null!;
    private VehiculoTransactionsService _service = null!;

    [SetUp]
    public void SetUp() {
        _vehiculos = new Mock<IVehiculoRepository>();
        _fotos = new Mock<IFotoRepositoryRefactor>();
        _transactions = new Mock<ITransactionManager>();
        _transactions.Setup(t => t.ExecuteAsync(
                It.IsAny<Func<Task<Result<VehiculoModel, DomainError>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<Task<Result<VehiculoModel, DomainError>>> operation, CancellationToken _) => operation());
        _transactions.Setup(t => t.ExecuteAsync(
                It.IsAny<Func<Task<Result<bool, DomainError>>>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<Task<Result<bool, DomainError>>> operation, CancellationToken _) => operation());

        _service = new VehiculoTransactionsService(
            _vehiculos.Object,
            _fotos.Object,
            _transactions.Object,
            NullLogger<VehiculoTransactionsService>.Instance);
    }

    private static VehiculoModel CrearVehiculo(
        EstadoVehiculo estado = EstadoVehiculo.Disponible, bool activo = true, string fotoFk = FotoId) {
        var vehiculo = new VehiculoModel {
            Id = VehiculoId,
            Matrícula = "1234BCD",
            FotoFk = fotoFk,
            Foto = new Foto { Nombre = fotoFk, Ruta = $"/uploads/vehiculos/{fotoFk}" },
            Activo = activo
        };
        vehiculo.CambiarEstadoMapper(estado);
        return vehiculo;
    }

    private static VehiculoModel CrearRetirado() => CrearVehiculo(EstadoVehiculo.Retirado, activo: false);

    // ───────────────────────────── RestoreAsync ─────────────────────────────

    [Test]
    public async Task RestoreAsync_SeEjecutaDentroDeUnaTransaccion() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        await _service.RestoreAsync(VehiculoId);

        // Assert
        _transactions.Verify(t => t.ExecuteAsync(
            It.IsAny<Func<Task<Result<VehiculoModel, DomainError>>>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task RestoreAsync_VehiculoRetirado_RestauraVehiculoYFoto() {
        // Arrange
        var restaurado = CrearVehiculo();
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearRetirado());
        _vehiculos.Setup(r => r.Restore(VehiculoId)).ReturnsAsync(restaurado);
        _fotos.Setup(r => r.Restore(FotoId)).ReturnsAsync(new Foto { Nombre = FotoId, Activo = true });

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Value.Should().BeSameAs(restaurado);
        _fotos.Verify(r => r.Restore(FotoId), Times.Once);
    }

    [Test]
    public async Task RestoreAsync_VehiculoSinFoto_RestauraSinTocarFotos() {
        // Arrange
        var restaurado = CrearVehiculo(fotoFk: string.Empty);
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearRetirado());
        _vehiculos.Setup(r => r.Restore(VehiculoId)).ReturnsAsync(restaurado);

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Value.Should().BeSameAs(restaurado);
        _fotos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task RestoreAsync_VehiculoInexistente_Devuelve404SinEscribir() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        _vehiculos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
        _fotos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
    }

    [TestCase(EstadoVehiculo.Disponible, true)]
    [TestCase(EstadoVehiculo.Reservado, true)]
    [TestCase(EstadoVehiculo.Retirado, true)]
    [TestCase(EstadoVehiculo.Mantenimiento, false)]
    public async Task RestoreAsync_VehiculoNoRetirado_DevuelveConflictoSinEscribir(EstadoVehiculo estado, bool activo) {
        // Arrange: solo se restaura un vehículo inactivo y en estado Retirado.
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearVehiculo(estado, activo));

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoRetiradoParaRestaurar(estado));
        _vehiculos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task RestoreAsync_OtroProcesoCambioElEstado_DevuelveElEstadoRealSinTocarLaFoto() {
        // Arrange: la escritura con estado en el WHERE no afecta a ninguna fila.
        _vehiculos.SetupSequence(r => r.GetById(VehiculoId))
            .ReturnsAsync(CrearRetirado())
            .ReturnsAsync(CrearVehiculo(EstadoVehiculo.Disponible));
        _vehiculos.Setup(r => r.Restore(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoRetiradoParaRestaurar(EstadoVehiculo.Disponible));
        _vehiculos.Verify(r => r.GetById(VehiculoId), Times.Exactly(2));
        _fotos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task RestoreAsync_ElVehiculoDesaparecioDuranteLaRestauracion_Devuelve404() {
        // Arrange
        _vehiculos.SetupSequence(r => r.GetById(VehiculoId))
            .ReturnsAsync(CrearRetirado())
            .ReturnsAsync((VehiculoModel?)null);
        _vehiculos.Setup(r => r.Restore(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        _fotos.Verify(r => r.Restore(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task RestoreAsync_FallaAlRestaurarLaFoto_DevuelveErrorParaQueSeRevierta() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearRetirado());
        _vehiculos.Setup(r => r.Restore(VehiculoId)).ReturnsAsync(CrearVehiculo());
        _fotos.Setup(r => r.Restore(FotoId)).ReturnsAsync((Foto?)null);

        // Act
        var resultado = await _service.RestoreAsync(VehiculoId);

        // Assert: un Result fallido hace que el gestor transaccional deshaga también el vehículo.
        resultado.Error.Should().Be(FotoError.NoSePudoRestaurar(FotoId));
    }

    // ───────────────────────────── SoftDeleteAsync ─────────────────────────────

    [Test]
    public async Task SoftDeleteAsync_SeEjecutaDentroDeUnaTransaccion() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        _transactions.Verify(t => t.ExecuteAsync(
            It.IsAny<Func<Task<Result<bool, DomainError>>>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task SoftDeleteAsync_VehiculoDisponible_DaDeBajaVehiculoYFoto() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearVehiculo());
        _vehiculos.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(true);
        _fotos.Setup(r => r.SoftDelete(FotoId)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        resultado.Value.Should().BeTrue();
        _vehiculos.Verify(r => r.SoftDelete(VehiculoId), Times.Once);
        _fotos.Verify(r => r.SoftDelete(FotoId), Times.Once);
    }

    [Test]
    public async Task SoftDeleteAsync_VehiculoSinFoto_DaDeBajaSoloElVehiculo() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearVehiculo(fotoFk: string.Empty));
        _vehiculos.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        resultado.Value.Should().BeTrue();
        _fotos.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task SoftDeleteAsync_VehiculoInexistente_Devuelve404SinTocarNada() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        _vehiculos.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
        _fotos.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    [TestCase(EstadoVehiculo.Reservado)]
    [TestCase(EstadoVehiculo.EnAlquiler)]
    [TestCase(EstadoVehiculo.Retirado)]
    public async Task SoftDeleteAsync_OtroProcesoCambioElEstado_DevuelveElEstadoRealSinTocarLaFoto(EstadoVehiculo estado) {
        // Arrange: la baja con estado en el WHERE no afecta a ninguna fila.
        _vehiculos.SetupSequence(r => r.GetById(VehiculoId))
            .ReturnsAsync(CrearVehiculo())
            .ReturnsAsync(CrearVehiculo(estado));
        _vehiculos.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(false);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoDisponibleParaBaja(estado));
        _vehiculos.Verify(r => r.GetById(VehiculoId), Times.Exactly(2));
        _fotos.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task SoftDeleteAsync_ElVehiculoDesaparecioDuranteLaBaja_Devuelve404() {
        // Arrange
        _vehiculos.SetupSequence(r => r.GetById(VehiculoId))
            .ReturnsAsync(CrearVehiculo())
            .ReturnsAsync((VehiculoModel?)null);
        _vehiculos.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(false);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        _fotos.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task SoftDeleteAsync_FallaLaBajaDeLaFoto_DevuelveErrorParaQueSeRevierta() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearVehiculo());
        _vehiculos.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(true);
        _fotos.Setup(r => r.SoftDelete(FotoId)).ReturnsAsync(false);

        // Act
        var resultado = await _service.SoftDeleteAsync(VehiculoId);

        // Assert: un Result fallido hace que el gestor transaccional deshaga también el vehículo.
        resultado.Error.Should().Be(FotoError.NoSePudoDarDeBaja(FotoId));
    }
}
