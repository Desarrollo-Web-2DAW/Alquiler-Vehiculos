using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Controllers.Taller;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Dto.Taller;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Email;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Models.Usuarios.Trabajadores;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Clientes;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Repositories.Trabajadores;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Tests.Unit.Cache;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Security.Claims;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Unit.Reservas;

/// <summary>
/// Pruebas unitarias de los 7 puntos de integración en dev:
/// Extras reales (RF-24), SignalR/Oficina en caducidad (RF-34/37/38),
/// resolución Taller↔Reservas (RF-07), NoPresentado automático (RF-39) y ParteTallerController (RF-08).
/// </summary>
[TestFixture]
[Category("Unit")]
public class IntegracionFixesTests {
    private static readonly DateTime Ahora = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Inicio = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Fin = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task CatalogoProvider_FindExtrasAsync_SoloDevuelveActivosConPrecioReal() {
        var extraActivoId = Guid.NewGuid();
        var extraInactivoId = Guid.NewGuid();
        var extraRepo = new Mock<IExtraRepository>();
        extraRepo.Setup(r => r.GetById(extraActivoId)).ReturnsAsync(
            new Extra(extraActivoId, "GPS", "Navegador", 5m, true, Ahora, null, null));
        extraRepo.Setup(r => r.GetById(extraInactivoId)).ReturnsAsync(
            new Extra(extraInactivoId, "Cadenas", "Nieve", 4m, false, Ahora, null, Ahora));

        var dbOpts = new DbContextOptionsBuilder<PostgreDbContext>().Options;
        using var db = new PostgreDbContext(dbOpts);
        var provider = new CatalogoReservaProvider(
            db,
            new Mock<IPolizaRepository>().Object,
            extraRepo.Object,
            NullLogger<CatalogoReservaProvider>.Instance);

        var res = await provider.FindExtrasAsync([(extraActivoId, 2), (extraInactivoId, 1)]);

        res.Should().ContainSingle();
        res[0].Nombre.Should().Be("GPS");
        res[0].PrecioDiario.Should().Be(5m);
        res[0].Cantidad.Should().Be(2);
    }

    [Test]
    public async Task ReservaService_CreateAsync_ConExtraInexistente_Devuelve404ExtraNoEncontrado() {
        var (svc, _, _, clienteRepo, catalogo, _, _, _, _) = CrearReservaService();
        var cliente = CrearCliente();
        clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        catalogo.Setup(c => c.FindExtrasAsync(It.IsAny<IEnumerable<(Guid, int)>>())).ReturnsAsync([]);

        var dto = new CreateReservaDto(
            cliente.Id, "veh-1", null, null, Inicio, Fin,
            Extras: [new ExtraReservaRequestDto(Guid.NewGuid(), 1)]);

        var res = await svc.CreateAsync(dto);

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<NotFoundError>();
        res.Error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
    }

    [Test]
    public async Task ReservaCaducidadService_EmiteSignalRYRellenaDatosDeOficinaEnEmail() {
        var repo = new Mock<IReservaRepository>();
        var pagoRepo = new Mock<IPagoRepository>();
        var catalogo = new Mock<ICatalogoReservaProvider>();
        var email = new Mock<IEmailNotifier>();
        var cache = new Mock<ICacheService>();
        var oficina = new Mock<IOficinaService>();
        var (hub, proxy) = CrearHubMock();
        var reloj = new FakeTimeProvider(new DateTimeOffset(Ahora));

        var reserva = new Reserva {
            Id = Guid.NewGuid(),
            Codigo = "RES-CAD-001",
            ClienteId = Guid.NewGuid(),
            Cliente = CrearCliente(),
            VehiculoId = "veh-1",
            FechaRecogida = Inicio,
            FechaDevolucion = Fin,
            CreatedAt = Ahora.AddMinutes(-45),
            ExpiraEn = Ahora.AddMinutes(-15),
            Estado = EstadoReserva.Pendiente
        };
        var vehiculo = new VehiculoCatalogoDto("veh-1", "1234BCD", "Toyota Corolla", "Sedan", "Blanco", 50m, "Reservado");

        repo.Setup(r => r.FindPendientesCaducadasAsync(Ahora)).ReturnsAsync([reserva]);
        pagoRepo.Setup(p => p.ExistsPagoAprobadoAsync(reserva.Id)).ReturnsAsync(false);
        repo.Setup(r => r.UpdateAsync(reserva)).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        catalogo.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(vehiculo);
        repo.Setup(r => r.VehiculoTieneReservasVivasAsync("veh-1", reserva.Id)).ReturnsAsync(false);
        oficina.Setup(o => o.ObtenerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<OficinaResponseDto, DomainError>(CrearOficina()));

        ReservaCaducadaEmail? emailEnviado = null;
        email.Setup(e => e.NotificarReservaCaducadaAsync(It.IsAny<ReservaCaducadaEmail>(), It.IsAny<CancellationToken>()))
            .Callback<ReservaCaducadaEmail, CancellationToken>((m, _) => emailEnviado = m)
            .Returns(Task.CompletedTask);

        var sut = new ReservaCaducidadService(
            repo.Object, pagoRepo.Object, catalogo.Object, email.Object,
            reloj, cache.Object, NullLogger<ReservaCaducidadService>.Instance,
            oficina.Object, hub.Object);

        var total = await sut.ProcesarCaducadasAsync();

        total.Should().Be(1);
        emailEnviado.Should().NotBeNull();
        emailEnviado!.OficinaNombre.Should().Be("Oficina Central Leganés");
        emailEnviado.OficinaDireccion.Should().Be("Av. Universidad 1");
        proxy.Verify(p => p.SendCoreAsync(NotificacionEventos.ReservaCaducada, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
        proxy.Verify(p => p.SendCoreAsync(NotificacionEventos.VehiculoDisponible, It.IsAny<object?[]>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ResolverAfectacionTaller_ReasignaSiHaySustitutoYCancelaConReembolsoSiNoHay() {
        var (svc, reservaRepo, pagoRepo, _, catalogo, pasarela, email, _, _) = CrearReservaService();
        var original = new VehiculoCatalogoDto("veh-1", "1111BBB", "Toyota Corolla", "Sedan", "Blanco", 50m, "Reservado");
        var sustituto = new VehiculoCatalogoDto("veh-2", "2222CCC", "Mazda 3", "Sedan", "Gris", 55m, "Disponible");

        var r1 = CrearReservaViva("RES-1", "veh-1", EstadoReserva.Confirmada, Inicio, Fin);
        var r2 = CrearReservaViva("RES-2", "veh-1", EstadoReserva.Confirmada, Inicio.AddDays(5), Fin.AddDays(5));
        var pagoR2 = new Pago {
            Id = Guid.NewGuid(), ReservaId = r2.Id, Importe = 150m, Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-R2", MarcaTarjeta = "Visa", UltimosCuatroDigitos = "4242"
        };

        catalogo.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(original);
        catalogo.Setup(c => c.FindVehiculosActivosAsync("Sedan")).ReturnsAsync([original, sustituto]);
        reservaRepo.Setup(r => r.FindReservasVivasPorVehiculoAsync("veh-1")).ReturnsAsync([r1, r2]);
        // Para r1 sustituto está libre; para r2 sustituto está ocupado -> debe cancelar r2 con reembolso
        reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(r1.FechaRecogida, r1.FechaDevolucion, r1.Id)).ReturnsAsync([]);
        reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(r2.FechaRecogida, r2.FechaDevolucion, r2.Id)).ReturnsAsync(["veh-2"]);
        reservaRepo.Setup(r => r.UpdateAsync(It.IsAny<Reserva>())).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        pagoRepo.Setup(p => p.FindPagoAprobadoAsync(r2.Id, true)).ReturnsAsync(pagoR2);
        pasarela.Setup(p => p.ReembolsarAsync("SIM-R2", 150m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-R2"));

        var res = await svc.ResolverAfectacionTallerAsync("veh-1", "Revisión frenos");

        res.IsSuccess.Should().BeTrue();
        res.Value.Reasignadas.Should().Be(1);
        res.Value.Canceladas.Should().Be(1);
        r1.VehiculoId.Should().Be("veh-2");
        r2.Estado.Should().Be(EstadoReserva.Cancelada);
        pagoR2.Estado.Should().Be(EstadoPago.Reembolsado);
        email.Verify(e => e.NotificarAfectacionTallerAsync(
            It.Is<AfectacionTallerEmail>(m => m.TipoAfectacion == TipoAfectacionTaller.CambioVehiculo),
            It.IsAny<CancellationToken>()), Times.Once);
        email.Verify(e => e.NotificarAfectacionTallerAsync(
            It.Is<AfectacionTallerEmail>(m => m.TipoAfectacion == TipoAfectacionTaller.CancelacionReserva),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ReservaNoPresentadoService_ProcesaConfirmadasSuperadas24h() {
        var repo = new Mock<IReservaRepository>();
        var reservaSvc = new Mock<IReservaService>();
        var reloj = new FakeTimeProvider(new DateTimeOffset(Ahora));
        var r1 = CrearReservaViva("RES-NP-1", "veh-1", EstadoReserva.Confirmada, Ahora.AddHours(-30), Ahora.AddDays(2));

        repo.Setup(r => r.FindConfirmadasNoPresentadasAsync(Ahora.AddHours(-24))).ReturnsAsync([r1]);
        reservaSvc.Setup(s => s.MarcarNoPresentadoAsync(r1.Id, null))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(new ReservaResponseDto(
                r1.Id, r1.Codigo, r1.ClienteId, "Ana García", "veh-1", null,
                r1.FechaRecogida, r1.FechaDevolucion, null, null, EstadoReserva.NoPresentado,
                150m, "EUR", null, null, Ahora, [], [])));

        var sut = new ReservaNoPresentadoService(
            repo.Object, reservaSvc.Object, reloj, NullLogger<ReservaNoPresentadoService>.Instance);

        var procesadas = await sut.ProcesarNoPresentadosAsync();

        procesadas.Should().Be(1);
        reservaSvc.Verify(s => s.MarcarNoPresentadoAsync(r1.Id, null), Times.Once);
    }

    [Test]
    public async Task ParteTallerController_ListarAbiertosYTienePartesAbiertos_Devuelven200() {
        var tallerSvc = new Mock<IParteTallerService>();
        var trabRepo = new Mock<ITrabajadorRepository>();
        var parteDto = new ParteTallerDto(Guid.NewGuid(), Ahora, Guid.NewGuid(), "veh-1", "Cambio aceite", EstadoParte.Abierto);

        tallerSvc.Setup(s => s.ListarAbiertosAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<IReadOnlyList<ParteTallerDto>, DomainError>([parteDto]));
        tallerSvc.Setup(s => s.TienePartesAbiertosAsync("veh-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));

        var controller = new ParteTallerController(
            tallerSvc.Object, trabRepo.Object, NullLogger<ParteTallerController>.Instance);

        (await controller.ListarAbiertos(CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        var tieneRes = (await controller.TienePartesAbiertos("veh-1", CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>().Subject;
        tieneRes.Value.Should().BeEquivalentTo(new TienePartesAbiertosDto(true));

        // Abrir sin claim trabajador_id -> 403 Forbidden
        controller.ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };
        var sinClaim = (await controller.Abrir(new AbrirParteDto { VehiculoId = "veh-1", Descripcion = "Frenos" }, CancellationToken.None)).Result;
        sinClaim.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    private static (
        ReservaService Service,
        Mock<IReservaRepository> ReservaRepo,
        Mock<IPagoRepository> PagoRepo,
        Mock<IClienteRepository> ClienteRepo,
        Mock<ICatalogoReservaProvider> Catalogo,
        Mock<IPasarelaPagoService> Pasarela,
        Mock<IEmailNotifier> Email,
        Mock<ICacheService> Cache,
        Mock<IClientProxy> Proxy) CrearReservaService() {
        var reservaRepo = new Mock<IReservaRepository>();
        var pagoRepo = new Mock<IPagoRepository>();
        var clienteRepo = new Mock<IClienteRepository>();
        var oficina = new Mock<IOficinaService>();
        var catalogo = new Mock<ICatalogoReservaProvider>();
        var pasarela = new Mock<IPasarelaPagoService>();
        var email = new Mock<IEmailNotifier>();
        var cache = new Mock<ICacheService>();
        var (hub, proxy) = CrearHubMock();

        oficina.Setup(o => o.EstaAbiertaAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        oficina.Setup(o => o.ObtenerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<OficinaResponseDto, DomainError>(CrearOficina()));
        catalogo.Setup(c => c.FindPolizaAsync(It.IsAny<Guid?>()))
            .ReturnsAsync(new PolizaModel { Id = Guid.NewGuid(), Nombre = "Póliza Básica", IncrementoDiario = 0m, Activo = true, EsBasica = true });

        var service = new ReservaService(
            reservaRepo.Object, pagoRepo.Object, clienteRepo.Object, oficina.Object,
            catalogo.Object, pasarela.Object, email.Object,
            NullLogger<ReservaService>.Instance, cache.Object,
            new FakeTimeProvider(new DateTimeOffset(Ahora)), hub.Object);

        return (service, reservaRepo, pagoRepo, clienteRepo, catalogo, pasarela, email, cache, proxy);
    }

    private static (Mock<IHubContext<NotificacionesHub>> Hub, Mock<IClientProxy> Proxy) CrearHubMock() {
        var hub = new Mock<IHubContext<NotificacionesHub>>();
        var clients = new Mock<IHubClients>();
        var proxy = new Mock<IClientProxy>();
        hub.Setup(h => h.Clients).Returns(clients.Object);
        clients.Setup(c => c.Group(NotificacionesHub.GrupoTrabajadoresOficina)).Returns(proxy.Object);
        return (hub, proxy);
    }

    private static Cliente CrearCliente() => new() {
        Id = Guid.NewGuid(), Nombre = "Ana", Apellidos = "García", Email = "ana@test.local",
        Telefono = "600111222", FechaNacimiento = new DateOnly(1990, 5, 10), Dni = "12345678Z", Activo = true
    };

    private static Reserva CrearReservaViva(string codigo, string vehiculoId, EstadoReserva estado, DateTime inicio, DateTime fin) {
        var cliente = CrearCliente();
        var id = Guid.NewGuid();
        return new Reserva {
            Id = id, Codigo = codigo, ClienteId = cliente.Id, Cliente = cliente,
            VehiculoId = vehiculoId, FechaRecogida = inicio, FechaDevolucion = fin,
            Estado = estado, PrecioBaseDiaCongelado = 50m, NombrePolizaCongelada = "Póliza Básica",
            IncrementoPolizaDiaCongelado = 0m, PrecioTotal = 150m,
            Lineas = [
                new LineaReserva { ReservaId = id, Tipo = TipoLineaReserva.Vehiculo, Concepto = "Toyota (1111BBB)", Cantidad = 3, PrecioUnitario = 50m, Subtotal = 150m }
            ]
        };
    }

    private static OficinaResponseDto CrearOficina() => new(
        "Oficina Central Leganés", "Av. Universidad 1", "Leganés", "28911",
        "+34 916 000 111", "oficina@alquiler.local", new LocalizacionDto(40.3319, -3.7635),
        DayOfWeek.Monday, DayOfWeek.Friday, new TimeOnly(9, 0), new TimeOnly(20, 0),
        "Lunes a Viernes de 09:00 a 20:00",
        new ResponsableResumenDto(Guid.NewGuid(), "Elena", "Sánchez", "resp@alquiler.local", "600000000"), Ahora);
}
