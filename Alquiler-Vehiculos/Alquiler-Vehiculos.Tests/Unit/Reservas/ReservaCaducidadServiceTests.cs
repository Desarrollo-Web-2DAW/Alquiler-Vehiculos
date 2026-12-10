using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Tests.Unit.Cache;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Reservas;

[TestFixture]
[Category("Unit")]
public class ReservaCaducidadServiceTests {
    [SetUp]
    public void SetUp() {
        _reservaRepoMock = new Mock<IReservaRepository>();
        _pagoRepoMock = new Mock<IPagoRepository>();
        _catalogoMock = new Mock<ICatalogoReservaProvider>();
        _emailMock = new Mock<IEmailNotifier>();
        _cacheMock = new Mock<ICacheService>();
        _fakeTime = new FakeTimeProvider(Inicio);

        _sut = new ReservaCaducidadService(
            _reservaRepoMock.Object,
            _pagoRepoMock.Object,
            _catalogoMock.Object,
            _emailMock.Object,
            _fakeTime,
            _cacheMock.Object,
            NullLogger<ReservaCaducidadService>.Instance);
    }

    private static readonly DateTimeOffset Inicio = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private Mock<IReservaRepository> _reservaRepoMock = null!;
    private Mock<IPagoRepository> _pagoRepoMock = null!;
    private Mock<ICatalogoReservaProvider> _catalogoMock = null!;
    private Mock<IEmailNotifier> _emailMock = null!;
    private Mock<ICacheService> _cacheMock = null!;
    private FakeTimeProvider _fakeTime = null!;
    private ReservaCaducidadService _sut = null!;

    private static Reserva CrearReserva(
        DateTime createdAtUtc,
        EstadoReserva estado = EstadoReserva.Pendiente,
        string codigo = "RES-001",
        string vehiculoId = "VH123456789") {
        return new Reserva {
            Id = Guid.NewGuid(),
            Codigo = codigo,
            ClienteId = Guid.NewGuid(),
            Cliente = new Cliente {
                Id = Guid.NewGuid(),
                Nombre = "Ana",
                Apellidos = "García",
                Email = "ana@test.es"
            },
            VehiculoId = vehiculoId,
            FechaRecogida = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc),
            FechaDevolucion = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc),
            CreatedAt = createdAtUtc,
            ExpiraEn = createdAtUtc.AddMinutes(ReservasConstantes.MinutosCaducidadPendiente),
            Estado = estado
        };
    }

    private static VehiculoCatalogoDto CrearVehiculo(
        string id = "VH123456789",
        string estado = "Reservado") {
        return new VehiculoCatalogoDto(
            id,
            "1234BCD",
            "Renault Megane",
            "Compacto",
            "Blanco",
            50m,
            estado);
    }

    [Test]
    public async Task ProcesarCaducadasAsync_SinCandidatas_DevuelveCeroYNoNotifica() {
        // Arrange
        var ahora = Inicio.UtcDateTime;
        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(ahora))
            .ReturnsAsync([]);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(0);
        _reservaRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Reserva>()), Times.Never);
        _emailMock.Verify(
            e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _cacheMock.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    ///     CU-06 / RF-38 / RF-40: reserva Pendiente sin pago tras exactamente 30 minutos
    ///     pasa a Caducada, registra trazabilidad, libera vehículo, invalida caché y envía correo.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaPendienteCon30MinutosSinPago_CaducaLiberaVehiculoYNotifica() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reserva = CrearReserva(creacion);
        var vehiculo = CrearVehiculo(reserva.VehiculoId);

        _fakeTime.Advance(TimeSpan.FromMinutes(30));
        var ahora = _fakeTime.GetUtcNow().UtcDateTime;

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(ahora))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(vehiculo);
        _reservaRepoMock
            .Setup(r => r.VehiculoTieneReservasVivasAsync(vehiculo.Id, reserva.Id))
            .ReturnsAsync(false);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(1);
        reserva.Estado.Should().Be(EstadoReserva.Caducada);
        reserva.HistorialEstados.Should().ContainSingle(h =>
            h.EstadoAnterior == EstadoReserva.Pendiente &&
            h.EstadoNuevo == EstadoReserva.Caducada &&
            h.FechaCambio == ahora);
        _reservaRepoMock.Verify(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()), Times.Once);
        _catalogoMock.Verify(c => c.ActualizarEstadoVehiculoAsync(vehiculo.Id, "Disponible"), Times.Once);
        _cacheMock.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Once);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m =>
                m.CodigoReferencia == reserva.Codigo &&
                m.ClienteNombre == "Ana García" &&
                m.ClienteEmail == "ana@test.es" &&
                m.VehiculoDescripcion == "Renault Megane (1234BCD)" &&
                m.FechaRecogida == new DateOnly(2026, 12, 10) &&
                m.FechaDevolucion == new DateOnly(2026, 12, 13)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    ///     RF-40 / RF-38: a los 29 minutos aún no caduca; al avanzar 1 minuto más (30 min exactos) sí caduca.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ConRelojFalso_NoCaducaA29MinutosYSiA30Minutos() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime);
        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(CrearVehiculo(reserva.VehiculoId));

        // Act 1: 29 minutos -> todavía en plazo de pago
        _fakeTime.Advance(TimeSpan.FromMinutes(29));
        var aLos29Min = await _sut.ProcesarCaducadasAsync();

        // Act 2: +1 minuto (30 minutos exactos) -> caduca
        _fakeTime.Advance(TimeSpan.FromMinutes(1));
        var aLos30Min = await _sut.ProcesarCaducadasAsync();

        // Assert
        aLos29Min.Should().Be(0);
        aLos30Min.Should().Be(1);
        _reservaRepoMock.Verify(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()), Times.Once);
        _emailMock.Verify(
            e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    ///     CU-11 / RF-38: una reserva Pendiente sin un pago aprobado caduca igualmente al cumplirse los 30 minutos.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaPendienteSinPagoAprobadoTrasRechazo_CaducaAlCumplirPlazo() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime, EstadoReserva.Pendiente, "RES-CU11");
        _fakeTime.Advance(TimeSpan.FromMinutes(35));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(_fakeTime.GetUtcNow().UtcDateTime))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(CrearVehiculo(reserva.VehiculoId));

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(1);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m => m.CodigoReferencia == "RES-CU11"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    ///     RF-22: si la reserva tiene un pago Aprobado nunca debe caducarse.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_ReservaConPagoAprobado_NoCaducaNiNotifica() {
        // Arrange
        var reservaPagada = CrearReserva(Inicio.UtcDateTime);
        _fakeTime.Advance(TimeSpan.FromMinutes(40));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reservaPagada]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reservaPagada.Id))
            .ReturnsAsync(true);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(0);
        _reservaRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Reserva>()), Times.Never);
        _emailMock.Verify(
            e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _cacheMock.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(EstadoReserva.Confirmada)]
    [TestCase(EstadoReserva.EnCurso)]
    [TestCase(EstadoReserva.Cancelada)]
    [TestCase(EstadoReserva.Finalizada)]
    [TestCase(EstadoReserva.Caducada)]
    public async Task ProcesarCaducadasAsync_ReservaEnEstadoDistintoDePendiente_NoCaduca(EstadoReserva estado) {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime, estado);
        _fakeTime.Advance(TimeSpan.FromMinutes(40));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(0);
        _reservaRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Reserva>()), Times.Never);
    }

    [Test]
    public async Task ProcesarCaducadasAsync_ConflictoDeVersionEnActualizacion_NoNotificaNiCuenta() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime);
        _fakeTime.Advance(TimeSpan.FromMinutes(31));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.ConflictoVersion);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(0);
        _catalogoMock.Verify(c => c.ActualizarEstadoVehiculoAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _emailMock.Verify(
            e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Never);
        _cacheMock.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    ///     RF-33: si el vehículo tiene otras reservas vivas, no se devuelve a Disponible.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_VehiculoConOtraReservaViva_NoLoPasaADisponible() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime);
        var vehiculo = CrearVehiculo(reserva.VehiculoId);
        _fakeTime.Advance(TimeSpan.FromMinutes(35));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(vehiculo);
        _reservaRepoMock
            .Setup(r => r.VehiculoTieneReservasVivasAsync(vehiculo.Id, reserva.Id))
            .ReturnsAsync(true);

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(1);
        _catalogoMock.Verify(c => c.ActualizarEstadoVehiculoAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    ///     RF-35: si falla una reserva o el envío de su correo, el resto del lote sigue procesándose.
    /// </summary>
    [Test]
    public async Task ProcesarCaducadasAsync_FalloEnUnaReserva_ContinuaConLasSiguientes() {
        // Arrange
        var creacion = Inicio.UtcDateTime;
        var reservaFallida = CrearReserva(creacion, codigo: "RES-ERR");
        var reservaCorrecta = CrearReserva(creacion, codigo: "RES-OK");
        _fakeTime.Advance(TimeSpan.FromMinutes(35));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reservaFallida, reservaCorrecta]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(It.IsAny<Guid>()))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reservaFallida, It.IsAny<Evento>()))
            .ThrowsAsync(new InvalidOperationException("Error simulado en BD"));
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reservaCorrecta, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reservaCorrecta.VehiculoId))
            .ReturnsAsync(CrearVehiculo(reservaCorrecta.VehiculoId));

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(1);
        _emailMock.Verify(e => e.NotificarReservaCaducadaAsync(
            It.Is<ReservaCaducadaEmail>(m => m.CodigoReferencia == "RES-OK"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProcesarCaducadasAsync_FalloAlNotificarCorreo_CuentaCaducadaEInvalidaCache() {
        // Arrange
        var reserva = CrearReserva(Inicio.UtcDateTime);
        _fakeTime.Advance(TimeSpan.FromMinutes(31));

        _reservaRepoMock
            .Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>()))
            .ReturnsAsync([reserva]);
        _pagoRepoMock
            .Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id))
            .ReturnsAsync(false);
        _reservaRepoMock
            .Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock
            .Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(CrearVehiculo(reserva.VehiculoId));
        _reservaRepoMock
            .Setup(r => r.VehiculoTieneReservasVivasAsync(reserva.VehiculoId, reserva.Id))
            .ReturnsAsync(false);
        _emailMock
            .Setup(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Error simulado SMTP"));

        // Act
        var resultado = await _sut.ProcesarCaducadasAsync();

        // Assert
        resultado.Should().Be(1);
        _catalogoMock.Verify(c => c.ActualizarEstadoVehiculoAsync(reserva.VehiculoId, "Disponible"), Times.Once);
        _cacheMock.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProcesarCaducadasAsync_EmiteSignalRYRellenaDatosDeOficinaEnEmail() {
        var oficinaMock = new Mock<IOficinaService>();
        var hubMock = new Mock<IHubContext<NotificacionesHub>>();
        var clientsMock = new Mock<IHubClients>();
        var proxyMock = new Mock<IClientProxy>();
        hubMock.Setup(h => h.Clients).Returns(clientsMock.Object);
        clientsMock.Setup(c => c.Group(NotificacionesHub.GrupoTrabajadoresOficina)).Returns(proxyMock.Object);

        var oficinaDto = new OficinaResponseDto(
            "Oficina Central Leganés", "Av. Universidad 1", "Leganés", "28911",
            "+34 916 000 111", "oficina@alquiler.local", new LocalizacionDto(40.3319, -3.7635),
            DayOfWeek.Monday, DayOfWeek.Friday, new TimeOnly(9, 0), new TimeOnly(20, 0),
            "Lunes a Viernes de 09:00 a 20:00",
            new ResponsableResumenDto(Guid.NewGuid(), "Elena", "Sánchez", "resp@alquiler.local", "600000000"),
            Inicio.UtcDateTime);
        oficinaMock.Setup(o => o.ObtenerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<OficinaResponseDto, DomainError>(oficinaDto));

        var reserva = CrearReserva(Inicio.UtcDateTime, codigo: "RES-CAD-SR");
        _fakeTime.Advance(TimeSpan.FromMinutes(31));

        _reservaRepoMock.Setup(r => r.FindPendientesCaducadasAsync(It.IsAny<DateTime>())).ReturnsAsync([reserva]);
        _pagoRepoMock.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);
        _reservaRepoMock.Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>())).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _catalogoMock.Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId)).ReturnsAsync(CrearVehiculo(reserva.VehiculoId));
        _reservaRepoMock.Setup(r => r.VehiculoTieneReservasVivasAsync(reserva.VehiculoId, reserva.Id)).ReturnsAsync(false);

        ReservaCaducadaEmail? emailEnviado = null;
        _emailMock.Setup(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()))
            .Callback<ReservaCaducadaEmail, CancellationToken>((m, _) => emailEnviado = m)
            .Returns(Task.CompletedTask);

        var sutConSignalR = new ReservaCaducidadService(
            _reservaRepoMock.Object, _pagoRepoMock.Object, _catalogoMock.Object, _emailMock.Object,
            _fakeTime, _cacheMock.Object, NullLogger<ReservaCaducidadService>.Instance,
            oficinaMock.Object, hubMock.Object);

        var resultado = await sutConSignalR.ProcesarCaducadasAsync();

        resultado.Should().Be(1);
        emailEnviado.Should().NotBeNull();
        emailEnviado!.OficinaNombre.Should().Be("Oficina Central Leganés");
        emailEnviado.OficinaDireccion.Should().Be("Av. Universidad 1");
        proxyMock.Verify(p => p.SendCoreAsync(NotificacionEventos.ReservaCaducada, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
        proxyMock.Verify(p => p.SendCoreAsync(NotificacionEventos.VehiculoDisponible, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
