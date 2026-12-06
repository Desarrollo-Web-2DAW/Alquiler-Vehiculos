using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Errors.Taller;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Taller.Transactions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Taller;

/// <summary>
/// Tests unitarios de <see cref="TallerTransactionsService"/>.
/// Requisitos cubiertos: RF-05 (Disponible → Mantenimiento al abrir el parte y vuelta a
/// Disponible al cerrarlo), RF-07 (no entra al taller con reservas vivas) y RF-08 (un solo
/// parte abierto). La reversión real de la transacción se prueba en integración.
/// </summary>
[Category("Unit")]
public class TallerTransactionsServiceTests {
    private const string VehiculoId = "VEHICULO001";

    private Mock<IParteTallerRepository> _partes = null!;
    private Mock<IVehiculoRepository> _vehiculos = null!;
    private Mock<IReservaRepository> _reservas = null!;
    private TransaccionDirecta _transacciones = null!;
    private TallerTransactionsService _servicio = null!;

    [SetUp]
    public void SetUp() {
        _partes = new Mock<IParteTallerRepository>();
        _vehiculos = new Mock<IVehiculoRepository>();
        _reservas = new Mock<IReservaRepository>();
        _transacciones = new TransaccionDirecta();

        // Por defecto: vehículo activo y Disponible, sin reservas, y cada escritura funciona.
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(Vehiculo(EstadoVehiculo.Disponible));
        _vehiculos.Setup(r => r.CambiarEstado(VehiculoId, It.IsAny<EstadoVehiculo>(), It.IsAny<EstadoVehiculo>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _reservas.Setup(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null)).ReturnsAsync(false);
        _partes.Setup(r => r.AgregarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        _servicio = new TallerTransactionsService(_partes.Object, _vehiculos.Object, _reservas.Object,
            _transacciones, NullLogger<TallerTransactionsService>.Instance);
    }

    private static VehiculoModel Vehiculo(EstadoVehiculo estado, bool activo = true) {
        var vehiculo = new VehiculoModel { Id = VehiculoId, Activo = activo };
        vehiculo.CambiarEstadoMapper(estado);
        return vehiculo;
    }

    private static ParteTaller Parte(EstadoParte estado = EstadoParte.Abierto) => new() {
        VehiculoId = VehiculoId, Descripcion = "Cambio de frenos", QuienLoTramita = Guid.NewGuid(), Estado = estado
    };

    private void VerificarSinEscrituras() {
        _vehiculos.Verify(r => r.CambiarEstado(It.IsAny<string>(), It.IsAny<EstadoVehiculo>(),
            It.IsAny<EstadoVehiculo>(), It.IsAny<CancellationToken>()), Times.Never);
        _partes.Verify(r => r.AgregarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #region Abrir parte

    [Test]
    public async Task AbrirParte_VehiculoDisponibleSinReservas_PasaAMantenimientoYGuardaElParteEnUnaTransaccion() {
        // Arrange
        var parte = Parte();

        // Act
        var resultado = await _servicio.AbrirParteAsync(parte);

        // Assert
        resultado.Value.Should().BeSameAs(parte);
        _transacciones.Ejecuciones.Should().Be(1);
        _vehiculos.Verify(r => r.CambiarEstado(VehiculoId, EstadoVehiculo.Disponible, EstadoVehiculo.Mantenimiento,
            It.IsAny<CancellationToken>()), Times.Once);
        _partes.Verify(r => r.AgregarAsync(parte, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task AbrirParte_VehiculoInexistente_Devuelve404SinEscribir() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        VerificarSinEscrituras();
    }

    [TestCase(EstadoVehiculo.Reservado, true)]
    [TestCase(EstadoVehiculo.EnAlquiler, true)]
    [TestCase(EstadoVehiculo.Retirado, false)]
    public async Task AbrirParte_VehiculoNoDisponible_Devuelve409ConSuEstadoSinEscribir(EstadoVehiculo estado, bool activo) {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(Vehiculo(estado, activo));

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.VehiculoNoDisponibleParaTaller(VehiculoId, estado.ToString()));
        VerificarSinEscrituras();
    }

    [Test]
    public async Task AbrirParte_VehiculoYaEnMantenimientoConParteAbierto_DevuelveParteAbiertaExistente() {
        // Arrange
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(Vehiculo(EstadoVehiculo.Mantenimiento));
        _partes.Setup(r => r.ObtenerAbiertoPorVehiculoAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Parte());

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.ParteAbiertaExistente(VehiculoId));
        VerificarSinEscrituras();
    }

    [Test]
    public async Task AbrirParte_ConReservasVivas_Devuelve409SinEscribir() {
        // Arrange
        _reservas.Setup(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null)).ReturnsAsync(true);

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.VehiculoConReservasVivas(VehiculoId));
        VerificarSinEscrituras();
    }

    [Test]
    public async Task AbrirParte_OtroProcesoCambiaElEstadoAntesDeEscribir_Devuelve409ConElEstadoReal() {
        // Arrange: la primera lectura lo ve Disponible, pero el compare-and-set ya no lo encuentra así.
        _vehiculos.SetupSequence(r => r.GetById(VehiculoId))
            .ReturnsAsync(Vehiculo(EstadoVehiculo.Disponible))
            .ReturnsAsync(Vehiculo(EstadoVehiculo.Reservado));
        _vehiculos.Setup(r => r.CambiarEstado(VehiculoId, EstadoVehiculo.Disponible, EstadoVehiculo.Mantenimiento,
            It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.VehiculoNoDisponibleParaTaller(VehiculoId, "Reservado"));
        _partes.Verify(r => r.AgregarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task AbrirParte_IndiceDetectaParteAbierto_DevuelveParteAbiertaExistenteParaRevertir() {
        // Arrange: el vehículo ya pasó a Mantenimiento en la transacción; el fallo la revierte.
        _partes.Setup(r => r.AgregarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.ParteAbiertaExistente(VehiculoId));
    }

    [Test]
    public async Task AbrirParte_ReservaCreadaDuranteLaApertura_DevuelveFalloParaRevertir() {
        // Arrange: sin reservas al validar; aparece una antes del commit.
        _reservas.SetupSequence(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null))
            .ReturnsAsync(false)
            .ReturnsAsync(true);

        // Act
        var resultado = await _servicio.AbrirParteAsync(Parte());

        // Assert
        resultado.Error.Should().Be(ParteTallerError.VehiculoConReservasVivas(VehiculoId));
        _reservas.Verify(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null), Times.Exactly(2));
    }

    #endregion

    #region Cerrar parte

    [Test]
    public async Task CerrarParte_Abierto_LoCierraYDevuelveElVehiculoADisponible() {
        // Arrange
        var parte = Parte();
        _partes.Setup(r => r.ObtenerPorIdAsync(parte.Id, It.IsAny<CancellationToken>())).ReturnsAsync(parte);

        // Act
        var resultado = await _servicio.CerrarParteAsync(parte.Id);

        // Assert
        resultado.Value.Estado.Should().Be(EstadoParte.Cerrado);
        _transacciones.Ejecuciones.Should().Be(1);
        _vehiculos.Verify(r => r.CambiarEstado(VehiculoId, EstadoVehiculo.Mantenimiento, EstadoVehiculo.Disponible,
            It.IsAny<CancellationToken>()), Times.Once);
        _partes.Verify(r => r.ActualizarAsync(It.Is<ParteTaller>(p => p.Id == parte.Id && p.Estado == EstadoParte.Cerrado),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task CerrarParte_VehiculoNoEstabaEnMantenimiento_CierraElParteSinBloquearlo() {
        // Arrange: dato incoherente (por ejemplo, de cuando los partes vivían en memoria).
        var parte = Parte();
        _partes.Setup(r => r.ObtenerPorIdAsync(parte.Id, It.IsAny<CancellationToken>())).ReturnsAsync(parte);
        _vehiculos.Setup(r => r.CambiarEstado(VehiculoId, EstadoVehiculo.Mantenimiento, EstadoVehiculo.Disponible,
            It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        var resultado = await _servicio.CerrarParteAsync(parte.Id);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _partes.Verify(r => r.ActualizarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task CerrarParte_Inexistente_Devuelve404SinEscribir() {
        // Arrange
        var id = Guid.NewGuid();

        // Act
        var resultado = await _servicio.CerrarParteAsync(id);

        // Assert
        resultado.Error.Should().Be(ParteTallerError.NotFound(id));
        _vehiculos.Verify(r => r.CambiarEstado(It.IsAny<string>(), It.IsAny<EstadoVehiculo>(),
            It.IsAny<EstadoVehiculo>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task CerrarParte_YaCerrado_Devuelve409SinTocarElVehiculo() {
        // Arrange
        var parte = Parte(EstadoParte.Cerrado);
        _partes.Setup(r => r.ObtenerPorIdAsync(parte.Id, It.IsAny<CancellationToken>())).ReturnsAsync(parte);

        // Act
        var resultado = await _servicio.CerrarParteAsync(parte.Id);

        // Assert
        resultado.Error.Should().Be(ParteTallerError.YaCerrada(parte.Id));
        _vehiculos.Verify(r => r.CambiarEstado(It.IsAny<string>(), It.IsAny<EstadoVehiculo>(),
            It.IsAny<EstadoVehiculo>(), It.IsAny<CancellationToken>()), Times.Never);
        _partes.Verify(r => r.ActualizarAsync(It.IsAny<ParteTaller>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
