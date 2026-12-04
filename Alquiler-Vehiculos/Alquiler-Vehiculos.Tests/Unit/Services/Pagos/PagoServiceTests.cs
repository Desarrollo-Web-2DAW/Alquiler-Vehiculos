using System.Data;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Validators.Pagos;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Pagos;

/// <summary>
/// Pruebas unitarias de <see cref="PagoService"/> (RF-21, RF-22, RF-37, CU-10, CU-11, CU-20).
/// </summary>
[TestFixture]
[Category("Unit")]
public class PagoServiceTests {
    private static readonly DateTime Ahora = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private const string TarjetaValida = "4242424242424242"; // Visa Luhn válido

    private Mock<IPagoRepository> _pagoRepo = null!;
    private Mock<IReservaRepository> _reservaRepo = null!;
    private Mock<IPasarelaPagoService> _pasarela = null!;
    private Mock<IOficinaService> _oficina = null!;
    private Mock<ICatalogoReservaProvider> _catalogo = null!;
    private Mock<IEmailNotifier> _email = null!;
    private Mock<IDbContextTransaction> _tx = null!;
    private Mock<IHubContext<NotificacionesHub>> _hubContext = null!;
    private Mock<IHubClients> _hubClients = null!;
    private Mock<IClientProxy> _clientProxy = null!;
    private ITarjetaService _tarjetaService = null!;
    private PagoService _service = null!;

    [SetUp]
    public void SetUp() {
        _pagoRepo = new Mock<IPagoRepository>();
        _reservaRepo = new Mock<IReservaRepository>();
        _pasarela = new Mock<IPasarelaPagoService>();
        _oficina = new Mock<IOficinaService>();
        _catalogo = new Mock<ICatalogoReservaProvider>();
        _email = new Mock<IEmailNotifier>();
        _tx = new Mock<IDbContextTransaction>();
        _hubContext = new Mock<IHubContext<NotificacionesHub>>();
        _hubClients = new Mock<IHubClients>();
        _clientProxy = new Mock<IClientProxy>();

        _hubContext.Setup(h => h.Clients).Returns(_hubClients.Object);
        _hubClients.Setup(c => c.Group(NotificacionesHub.GrupoTrabajadoresOficina)).Returns(_clientProxy.Object);

        var reloj = new RelojFijoPago(new DateTimeOffset(Ahora));
        _tarjetaService = new TarjetaCryptoService("clave-cifrado-tarjetas-solo-tests-minimo-32-bytes!");

        _reservaRepo
            .Setup(r => r.BeginTransactionAsync(It.IsAny<IsolationLevel>()))
            .ReturnsAsync(_tx.Object);
        _oficina
            .Setup(o => o.ObtenerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<OficinaResponseDto, DomainError>(new OficinaResponseDto(
                "Oficina Central", "Calle 1", "Leganés", "28911", "916000000", "oficina@test.local",
                new LocalizacionDto(40.3, -3.7), DayOfWeek.Monday, DayOfWeek.Friday,
                new TimeOnly(9, 0), new TimeOnly(20, 0), "L-V 09:00-20:00",
                new ResponsableResumenDto(Guid.NewGuid(), "Elena", "S", "e@t.local", "600000000"), Ahora)));

        _service = new PagoService(
            _pagoRepo.Object,
            _reservaRepo.Object,
            _tarjetaService,
            _pasarela.Object,
            _oficina.Object,
            _catalogo.Object,
            _email.Object,
            new LuhnValidator(reloj),
            NullLogger<PagoService>.Instance,
            reloj,
            _hubContext.Object);
    }

    [Test]
    public async Task PagarReservaAsync_TarjetaDebitoOLuhnInvalido_Devuelve400SinLlamarAPasarela() {
        var dto = new PagarReservaDto("Debito", "4242424242424241", 12, 2028, "123");

        var res = await _service.PagarReservaAsync(Guid.NewGuid(), dto);

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<ValidationError>();
        _pasarela.Verify(p => p.CobrarAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task PagarReservaAsync_Plazo30MinutosExpirado_Devuelve409ReservaCaducada() {
        var reserva = CrearReservaPendiente(expiraEn: Ahora.AddMinutes(-1));
        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);

        var res = await _service.PagarReservaAsync(reserva.Id, new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "123"));

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<ConflictError>();
        res.Error.Code.Should().Be("RESERVA_CADUCADA");
        _pasarela.Verify(p => p.CobrarAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task PagarReservaAsync_PasarelaRechaza_GuardaIntentoYReservaSiguePendiente() {
        var reserva = CrearReservaPendiente();
        Pago? pagoGuardado = null;

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);
        _pasarela.Setup(p => p.CobrarAsync(TarjetaValida, 150m, "EUR"))
            .ReturnsAsync(new ResultadoCobroPasarelaDto(false, "SIM-REJ", "Fondos insuficientes"));
        _pagoRepo.Setup(p => p.SaveAsync(It.IsAny<Pago>()))
            .Callback<Pago>(p => pagoGuardado = p)
            .ReturnsAsync((true, false));

        var res = await _service.PagarReservaAsync(reserva.Id, new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "123"));

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<BusinessRuleError>();
        reserva.Estado.Should().Be(EstadoReserva.Pendiente);
        pagoGuardado.Should().NotBeNull();
        pagoGuardado!.Estado.Should().Be(EstadoPago.Rechazado);
        pagoGuardado.NumeroTarjeta.Should().NotBe(TarjetaValida); // cifrado AES-GCM
    }

    [Test]
    public async Task PagarReservaAsync_Aprobado_CifraTarjetaConfirmaEnTransaccionYEnviaEmail() {
        var reserva = CrearReservaPendiente();
        Pago? pagoGuardado = null;

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);
        _pasarela.Setup(p => p.CobrarAsync(TarjetaValida, 150m, "EUR"))
            .ReturnsAsync(new ResultadoCobroPasarelaDto(true, "SIM-OK-1"));
        _pagoRepo.Setup(p => p.SaveAsync(It.IsAny<Pago>()))
            .Callback<Pago>(p => pagoGuardado = p)
            .ReturnsAsync((true, false));
        _reservaRepo.Setup(r => r.UpdateAsync(reserva)).ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.PagarReservaAsync(reserva.Id, new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "987"));

        res.IsSuccess.Should().BeTrue();
        res.Value.Estado.Should().Be(EstadoPago.Aprobado);
        res.Value.MarcaTarjeta.Should().Be("Visa");
        res.Value.UltimosCuatroDigitos.Should().Be("4242");
        reserva.Estado.Should().Be(EstadoReserva.Confirmada);
        pagoGuardado!.NumeroTarjeta.Should().NotContain(TarjetaValida);
        _tarjetaService.DescifrarNumero(pagoGuardado.NumeroTarjeta).Should().Be(TarjetaValida);

        _tx.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        _email.Verify(e => e.NotificarPagoAprobadoAsync(It.IsAny<PagoAprobadoEmail>(), It.IsAny<CancellationToken>()), Times.Once);
        _clientProxy.Verify(p => p.SendCoreAsync(
            NotificacionEventos.EstadoReservaCambiado,
            It.IsAny<object?[]>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task PagarReservaAsync_ConflictoDobleCobro23505_HaceRollbackYReembolsaEnPasarela() {
        var reserva = CrearReservaPendiente();
        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);
        _pasarela.Setup(p => p.CobrarAsync(TarjetaValida, 150m, "EUR"))
            .ReturnsAsync(new ResultadoCobroPasarelaDto(true, "SIM-DUP"));
        _pagoRepo.Setup(p => p.SaveAsync(It.IsAny<Pago>())).ReturnsAsync((false, true));
        _pasarela.Setup(p => p.ReembolsarAsync("SIM-DUP", 150m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-COMP"));

        var res = await _service.PagarReservaAsync(reserva.Id, new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "123"));

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<ConflictError>();
        res.Error.Code.Should().Be("RESERVA_YA_PAGADA");
        _tx.Verify(t => t.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        _tx.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _pasarela.Verify(p => p.ReembolsarAsync("SIM-DUP", 150m), Times.Once);
    }

    private static Reserva CrearReservaPendiente(DateTime? expiraEn = null) => new() {
        Id = Guid.NewGuid(),
        Codigo = "RES-20261202-XYZ999",
        ClienteId = Guid.NewGuid(),
        Cliente = new Cliente {
            Id = Guid.NewGuid(),
            Nombre = "Luis",
            Apellidos = "Pérez",
            Email = "luis@test.local",
            Telefono = "600222333",
            FechaNacimiento = new DateOnly(1992, 3, 15),
            Dni = "12345678Z",
            Activo = true
        },
        VehiculoId = "veh-1",
        FechaRecogida = Ahora.AddDays(3),
        FechaDevolucion = Ahora.AddDays(6),
        ExpiraEn = expiraEn ?? Ahora.AddMinutes(25),
        Estado = EstadoReserva.Pendiente,
        PrecioTotal = 150m,
        Divisa = "EUR"
    };

    private sealed class RelojFijoPago(DateTimeOffset ahora) : TimeProvider {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
