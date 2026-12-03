using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Tests.Unit.Cache;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Reservas;

[TestFixture]
[Category("Unit")]
public class ReservaCaducidadServiceTests {
    private static readonly DateTimeOffset Inicio = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);
    private Mock<IReservaCaducadaRepository> _repoMock = null!;
    private Mock<IEmailNotifier> _emailMock = null!;
    private FakeTimeProvider _fakeTime = null!;
    private ReservaCaducidadService _sut = null!;
    [SetUp]
    public void SetUp() {
        _repoMock = new Mock<IReservaCaducadaRepository>();
        _emailMock = new Mock<IEmailNotifier>();
        _fakeTime = new FakeTimeProvider(Inicio);
        _sut = new ReservaCaducidadService(
            _repoMock.Object,
            _emailMock.Object,
            _fakeTime,
            NullLogger<ReservaCaducidadService>.Instance);
    }
    private static ReservaCaducableDto CrearReserva(
        DateTime createdAtUtc,
        EstadoReserva estado = EstadoReserva.Pendiente,
        bool tienePagoAprobado = false,
        string codigo = "RES-001") => new() {
        ReservaId = Guid.NewGuid(),
        CodigoReferencia = codigo,
        VehiculoId = "VH123456789",
        VehiculoDescripcion = "Renault Megane (1234BCD)",
        ClienteNombre = "Ana García",
        ClienteEmail = "ana@test.es",
        FechaRecogida = new DateOnly(2026, 12, 10),
        FechaDevolucion = new DateOnly(2026, 12, 13),
        Estado = estado,
        CreatedAt = createdAtUtc,
        TienePagoAprobado = tienePagoAprobado
    };
    [Test]
    public async Task ProcesarCaducadasAsync_SinCandidatas_DevuelveCeroYNoNotifica() {
        // Arrange
        var corteEsperado = Inicio.UtcDateTime.AddMinutes(-ReservasConstantes.MinutosCaducidadPendiente);
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(corteEsperado))
            .ReturnsAsync([]);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(0);
        _repoMock.Verify(r => r.ComprobarEstadoReservaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    /// <summary>
    /// CU-06 / RF-38 / RF-40: reserva Pendiente sin pago tras exactamente 30 minutos
    /// pasa a Caducada y envía el correo de aviso.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaPendienteCon30MinutosSinPago_CaducaYNotifica() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reserva = CrearReserva(creacion, EstadoReserva.Pendiente, tienePagoAprobado: false);
        _fakeTime.Advance(TimeSpan.FromMinutes(30));
        var ahora = _fakeTime.GetUtcNow().UtcDateTime;
        var corte = ahora.AddMinutes(-ReservasConstantes.MinutosCaducidadPendiente);
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(corte))
            .ReturnsAsync([reserva]);
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, ahora))
            .ReturnsAsync(true);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(1);
        _repoMock.Verify(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, ahora), Times.Once);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m =>
                m.CodigoReferencia == reserva.CodigoReferencia &&
                m.ClienteNombre == reserva.ClienteNombre &&
                m.ClienteEmail == reserva.ClienteEmail &&
                m.VehiculoDescripcion == reserva.VehiculoDescripcion &&
                m.FechaRecogida == reserva.FechaRecogida &&
                m.FechaDevolucion == reserva.FechaDevolucion),
            It.IsAny<CancellationToken>()), Times.Once);
    }
    /// <summary>
    /// RF-40 / RF-38: a los 29 minutos aún no caduca; al avanzar 1 minuto más (30 min exactos) sí caduca.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ConRelojFalso_NoCaducaA29MinutosYSíA30Minutos() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reserva = CrearReserva(creacion);
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, It.IsAny<DateTime>()))
            .ReturnsAsync(true);
        // Act 1: 29 minutos -> todavía en plazo de pago
        _fakeTime.Advance(TimeSpan.FromMinutes(29));
        var aLos29Min = await _sut.ProcesarCaducadasAsync();
        // Act 2: +1 minuto (30 minutos exactos) -> caduca
        _fakeTime.Advance(TimeSpan.FromMinutes(1));
        var aLos30Min = await _sut.ProcesarCaducadasAsync();
        // Assert
        aLos29Min.Should().Be(0);
        aLos30Min.Should().Be(1);
        _repoMock.Verify(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, It.IsAny<DateTime>()), Times.Once);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()), Times.Once);
    }
    /// <summary>
    /// CU-11 / RF-38: una reserva Pendiente cuyo intento de cobro fue rechazado (TienePagoAprobado = false)
    /// caduca igualmente al cumplirse los 30 minutos sin un pago aprobado.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaPendienteSinPagoAprobadoTrasRechazo_CaducaAlCumplirPlazo() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reserva = CrearReserva(creacion, EstadoReserva.Pendiente, tienePagoAprobado: false, codigo: "RES-CU11");
        _fakeTime.Advance(TimeSpan.FromMinutes(35));
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, _fakeTime.GetUtcNow().UtcDateTime))
            .ReturnsAsync(true);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(1);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m => m.CodigoReferencia == "RES-CU11"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
    /// <summary>
    /// RF-22: si la reserva tiene un pago Aprobado nunca debe caducarse.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaConPagoAprobado_NoCaducaNiNotifica() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reservaPagada = CrearReserva(creacion, EstadoReserva.Pendiente, tienePagoAprobado: true);
        _fakeTime.Advance(TimeSpan.FromMinutes(40));
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reservaPagada]);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(0);
        _repoMock.Verify(r => r.ComprobarEstadoReservaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [TestCase(EstadoReserva.Confirmada)]
    [TestCase(EstadoReserva.EnCurso)]
    [TestCase(EstadoReserva.Cancelada)]
    [TestCase(EstadoReserva.Finalizada)]
    [TestCase(EstadoReserva.Caducada)]
    public async Task ProcesarCaducadasAsync_ReservaEnEstadoDistintoDePendiente_NoCaduca(EstadoReserva estado) {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime, estado: estado);
        _fakeTime.Advance(TimeSpan.FromMinutes(40));
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(0);
        _repoMock.Verify(r => r.ComprobarEstadoReservaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>()), Times.Never);
    }
    [Test]
    public async Task ProcesarCaducadasAsync_SiRepositorioIndicaQueYaNoEstabaPendiente_NoNotificaNiCuenta() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime);
        _fakeTime.Advance(TimeSpan.FromMinutes(31));
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reserva.ReservaId, It.IsAny<DateTime>()))
            .ReturnsAsync(false);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(0);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    /// <summary>
    /// RF-35: si falla una reserva o el envío de su correo, el resto del lote sigue procesándose.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_FalloEnUnaReserva_ContinuaConLasSiguientes() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reservaFallida = CrearReserva(creacion, codigo: "RES-ERR");
        var reservaCorrecta = CrearReserva(creacion, codigo: "RES-OK");
        _fakeTime.Advance(TimeSpan.FromMinutes(35));
        _repoMock
            .Setup(r => r.ObtenerPendientesParaCaducarAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reservaFallida, reservaCorrecta]);
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reservaFallida.ReservaId, It.IsAny<DateTime>()))
            .ThrowsAsync(new InvalidOperationException("Error simulado en BD"));
        _repoMock
            .Setup(r => r.ComprobarEstadoReservaAsync(reservaCorrecta.ReservaId, It.IsAny<DateTime>()))
            .ReturnsAsync(true);
        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();
        // Assert
        resultado.Should().Be(1);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m => m.CodigoReferencia == "RES-OK"),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}