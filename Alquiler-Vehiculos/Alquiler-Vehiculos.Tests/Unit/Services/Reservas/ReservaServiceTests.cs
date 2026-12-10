using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Email;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Models.Usuarios.Trabajadores;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Clientes;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Trabajadores;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Enums.Usuarios;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Reservas;

/// <summary>
///     Pruebas unitarias de <see cref="ReservaService" /> doblando repositorios, catálogo,
///     oficina, caché Redis, pasarela, SignalR y correos con Moq (RF-25 a RF-37, CU-03 a CU-26).
/// </summary>
[TestFixture]
[Category("Unit")]
public class ReservaServiceTests {
    [SetUp]
    public void SetUp() {
        _reservaRepo = new Mock<IReservaRepository>();
        _pagoRepo = new Mock<IPagoRepository>();
        _clienteRepo = new Mock<IClienteRepository>();
        _oficinaService = new Mock<IOficinaService>();
        _catalogoProvider = new Mock<ICatalogoReservaProvider>();
        _pasarelaService = new Mock<IPasarelaPagoService>();
        _emailNotifier = new Mock<IEmailNotifier>();
        _cacheService = new Mock<ICacheService>();
        _hubContext = new Mock<IHubContext<NotificacionesHub>>();
        _hubClients = new Mock<IHubClients>();
        _clientProxy = new Mock<IClientProxy>();
        _tarjetaService = new Mock<ITarjetaService>();
        _trabajadorRepo = new Mock<ITrabajadorRepository>();

        _hubContext.Setup(h => h.Clients).Returns(_hubClients.Object);
        _hubClients.Setup(c => c.Group(NotificacionesHub.GrupoTrabajadoresOficina)).Returns(_clientProxy.Object);

        _oficinaService
            .Setup(o => o.EstaAbiertaAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _oficinaService
            .Setup(o => o.ObtenerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<OficinaResponseDto, DomainError>(CrearOficina()));
        _catalogoProvider
            .Setup(c => c.FindPolizaAsync(It.IsAny<Guid?>()))
            .ReturnsAsync(new PolizaModel {
                Id = Guid.NewGuid(), Nombre = "Póliza Básica", IncrementoDiario = 0m, Activo = true, EsBasica = true
            });

        _service = new ReservaService(
            _reservaRepo.Object,
            _pagoRepo.Object,
            _clienteRepo.Object,
            _oficinaService.Object,
            _catalogoProvider.Object,
            _pasarelaService.Object,
            _emailNotifier.Object,
            NullLogger<ReservaService>.Instance,
            _cacheService.Object,
            new RelojFijoReserva(new DateTimeOffset(Ahora)),
            _hubContext.Object,
            _tarjetaService.Object,
            _trabajadorRepo.Object);
    }

    private static readonly DateTime Ahora = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Inicio = new(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Fin = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc); // 3 días

    private Mock<IReservaRepository> _reservaRepo = null!;
    private Mock<IPagoRepository> _pagoRepo = null!;
    private Mock<IClienteRepository> _clienteRepo = null!;
    private Mock<IOficinaService> _oficinaService = null!;
    private Mock<ICatalogoReservaProvider> _catalogoProvider = null!;
    private Mock<IPasarelaPagoService> _pasarelaService = null!;
    private Mock<IEmailNotifier> _emailNotifier = null!;
    private Mock<ICacheService> _cacheService = null!;
    private Mock<IHubContext<NotificacionesHub>> _hubContext = null!;
    private Mock<IHubClients> _hubClients = null!;
    private Mock<IClientProxy> _clientProxy = null!;
    private Mock<ITarjetaService> _tarjetaService = null!;
    private Mock<ITrabajadorRepository> _trabajadorRepo = null!;
    private ReservaService _service = null!;

    [Test]
    public async Task GetDisponibilidadAsync_AgrupaPorCategoriaYOcultaSinLibresACliente() {
        var flota = new List<VehiculoCatalogoDto> {
            new("veh-1", "1111BBB", "Toyota Corolla", "Sedan", "Blanco", 45m, "Disponible"),
            new("veh-2", "2222CCC", "Mazda 3", "Sedan", "Rojo", 40m, "Disponible"),
            new("veh-3", "3333DDD", "BMW X3", "Suv", "Negro", 80m, "Mantenimiento")
        };
        _catalogoProvider.Setup(c => c.FindVehiculosActivosAsync(null)).ReturnsAsync(flota);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(Inicio, Fin, null))
            .ReturnsAsync(new HashSet<string> { "veh-1" });

        var resCliente = await _service.GetDisponibilidadAsync(Inicio, Fin, esAdmin: false);
        var resAdmin = await _service.GetDisponibilidadAsync(Inicio, Fin, esAdmin: true);

        resCliente.IsSuccess.Should().BeTrue();
        resCliente.Value.Should().ContainSingle(d =>
            d.Categoria == "Sedan" && d.UnidadesLibres == 1 && d.TarifaMinimaDia == 40m && d.PrecioEstimado == 120m);

        resAdmin.IsSuccess.Should().BeTrue();
        resAdmin.Value.Should().HaveCount(2);
        resAdmin.Value.Should().Contain(d => d.Categoria == "Suv" && d.UnidadesLibres == 0);
        _cacheService.Verify(c => c.SetAsync(
            It.IsAny<string>(),
            It.IsAny<List<DisponibilidadCategoriaDto>>(),
            null,
            It.Is<IEnumerable<string>>(t => t.Contains("disponibilidad")),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Test]
    public async Task GetDisponibilidadPorMatriculaAsync_VehiculoLibreYEnMantenimiento_DevuelveEstadoExacto() {
        var libre = new VehiculoCatalogoDto("veh-1", "1234BCD", "Seat León", "Hatchback", "Azul", 50m, "Disponible");
        var taller = new VehiculoCatalogoDto("veh-2", "5678FGH", "Audi A4", "Sedan", "Gris", 70m, "Mantenimiento");

        _catalogoProvider.Setup(c => c.FindVehiculoByMatriculaAsync("1234BCD")).ReturnsAsync(libre);
        _catalogoProvider.Setup(c => c.FindVehiculoByMatriculaAsync("5678FGH")).ReturnsAsync(taller);
        _reservaRepo.Setup(r => r.EstaVehiculoLibreAsync("veh-1", Inicio, Fin, null)).ReturnsAsync(true);

        var r1 = await _service.GetDisponibilidadPorMatriculaAsync("1234bcd", Inicio, Fin);
        var r2 = await _service.GetDisponibilidadPorMatriculaAsync("5678FGH", Inicio, Fin);

        r1.IsSuccess.Should().BeTrue();
        r1.Value.Disponible.Should().BeTrue();
        r1.Value.PrecioEstimado.Should().Be(150m);

        r2.IsSuccess.Should().BeTrue();
        r2.Value.Disponible.Should().BeFalse();
        r2.Value.MotivoNoDisponible.Should().Contain("Mantenimiento");
    }

    [Test]
    public async Task CreateAsync_PolizaNoDisponible_DevuelveValidacionSinGuardar() {
        // Arrange
        var cliente = CrearCliente(new DateOnly(1995, 5, 10));
        var polizaId = Guid.NewGuid();
        _clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        _catalogoProvider.Setup(c => c.FindPolizaAsync(polizaId)).ReturnsAsync((PolizaModel?)null);
        var dto = new CreateReservaDto(cliente.Id, "veh-1", null, null, Inicio, Fin, polizaId);

        // Act
        var resultado = await _service.CreateAsync(dto);

        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().BeOfType<ValidationError>();
        _clienteRepo.Verify(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>()), Times.Once);
        _oficinaService.Verify(o => o.EstaAbiertaAsync(Inicio, It.IsAny<CancellationToken>()), Times.Once);
        _oficinaService.Verify(o => o.EstaAbiertaAsync(Fin, It.IsAny<CancellationToken>()), Times.Once);
        _catalogoProvider.Verify(c => c.FindPolizaAsync(polizaId), Times.Once);
        _catalogoProvider.Verify(c => c.FindVehiculoByIdAsync(It.IsAny<string>()), Times.Never);
        _reservaRepo.Verify(r => r.SaveAsync(It.IsAny<Reserva>()), Times.Never);
        _catalogoProvider.Verify(c => c.ActualizarEstadoVehiculoAsync(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
        _emailNotifier.Verify(
            e => e.NotificarReservaCreadaAsync(It.IsAny<ReservaCreadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task CreateAsync_DatosValidos_CreaReservaCongelaPreciosInvalidaCacheYEnviaEmail() {
        var cliente = CrearCliente(new DateOnly(1995, 5, 10));
        var vehiculo =
            new VehiculoCatalogoDto("veh-1", "1234BCD", "Toyota Corolla", "Sedan", "Blanco", 50m, "Disponible");

        _clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        _catalogoProvider.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(vehiculo);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(Inicio, Fin, null)).ReturnsAsync([]);
        _reservaRepo.Setup(r => r.SaveAsync(It.IsAny<Reserva>())).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _reservaRepo.Setup(r => r.VehiculoTieneReservasVivasAsync("veh-1", It.IsAny<Guid?>())).ReturnsAsync(false);

        var dto = new CreateReservaDto(cliente.Id, "veh-1", null, null, Inicio, Fin);
        var res = await _service.CreateAsync(dto, usuarioId: Guid.NewGuid());

        res.IsSuccess.Should().BeTrue();
        res.Value.Estado.Should().Be(EstadoReserva.Pendiente);
        res.Value.PrecioTotal.Should().Be(150m);
        res.Value.ExpiraEn.Should().Be(Ahora.AddMinutes(ReservasConstantes.MinutosCaducidadPendiente));
        res.Value.Lineas.Should().HaveCount(2);

        _catalogoProvider.Verify(c => c.ActualizarEstadoVehiculoAsync("veh-1", "Reservado"), Times.Once);
        _cacheService.Verify(c => c.RemoveByTagAsync("disponibilidad", It.IsAny<CancellationToken>()), Times.Once);
        _emailNotifier.Verify(
            e => e.NotificarReservaCreadaAsync(It.IsAny<ReservaCreadaEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task CreateAsync_FueraHorarioOficina_Devuelve400ValidationError() {
        _oficinaService.Setup(o => o.EstaAbiertaAsync(Inicio, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var dto = new CreateReservaDto(Guid.NewGuid(), "veh-1", null, null, Inicio, Fin);
        var res = await _service.CreateAsync(dto);

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<ValidationError>();
        _reservaRepo.Verify(r => r.SaveAsync(It.IsAny<Reserva>()), Times.Never);
    }

    [Test]
    public async Task CreateAsync_ClienteMenorDeEdad_Devuelve400ValidationError() {
        var menor = CrearCliente(new DateOnly(2010, 1, 1)); // 16 años en 2026
        var vehiculo = new VehiculoCatalogoDto("veh-1", "1234BCD", "Fiat 500", "Hatchback", "Rojo", 30m, "Disponible");

        _clienteRepo.Setup(c => c.GetByIdAsync(menor.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(menor);
        _catalogoProvider.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(vehiculo);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(Inicio, Fin, null)).ReturnsAsync([]);

        var res = await _service.CreateAsync(new CreateReservaDto(menor.Id, "veh-1", null, null, Inicio, Fin));

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<ValidationError>();
    }

    [Test]
    public async Task CreateAsync_PorCategoriaConConflictoSolapeEnPrimero_ReintentaConSegundoVehiculo() {
        var cliente = CrearCliente(new DateOnly(1990, 1, 1));
        var v1 = new VehiculoCatalogoDto("veh-1", "1111BBB", "Seat Ibiza", "Hatchback", "Blanco", 35m, "Disponible");
        var v2 = new VehiculoCatalogoDto("veh-2", "2222CCC", "Renault Clio", "Hatchback", "Azul", 38m, "Disponible");

        _clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        _catalogoProvider.Setup(c => c.FindVehiculosActivosAsync("Hatchback")).ReturnsAsync([v1, v2]);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(Inicio, Fin, null)).ReturnsAsync([]);
        _reservaRepo.SetupSequence(r => r.SaveWithEventAsync(It.IsAny<Reserva>(), It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.ConflictoSolape)
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.CreateAsync(new CreateReservaDto(cliente.Id, null, null, "Hatchback", Inicio, Fin));

        res.IsSuccess.Should().BeTrue();
        res.Value.VehiculoId.Should().Be("veh-2");
        _reservaRepo.Verify(r => r.SaveWithEventAsync(It.IsAny<Reserva>(), It.IsAny<Evento>()), Times.Exactly(2));
    }

    [Test]
    public async Task UpdateFechasAsync_EnConfirmadaReduciendoDias_ConservaExtrasYReembolsaDiferencia() {
        var polizaId = Guid.NewGuid();
        var extraId = Guid.NewGuid();
        var reserva =
            CrearReservaConExtra(EstadoReserva.Confirmada, polizaId, extraId); // 3 días * (50 + 10 + 5) = 195 €
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-ORIG",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _reservaRepo.Setup(r => r.EstaVehiculoLibreAsync(reserva.VehiculoId, Inicio, Inicio.AddDays(2), reserva.Id))
            .ReturnsAsync(true);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-ORIG", 65m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-PARCIAL"));
        _reservaRepo.Setup(r => r.UpdateAsync(reserva)).ReturnsAsync(ResultadoGuardadoReserva.Ok);

        // Reducimos de 3 días (195 €) a 2 días (130 €) → diferencia -65 €
        var res = await _service.UpdateFechasAsync(reserva.Id, new UpdateReservaDto(Inicio, Inicio.AddDays(2)));

        res.IsSuccess.Should().BeTrue();
        res.Value.PrecioTotal.Should().Be(130m);
        res.Value.Lineas.Should().Contain(l => l.Tipo == TipoLineaReserva.Extra && l.Subtotal == 10m);
        reserva.Lineas.First(l => l.Tipo == TipoLineaReserva.Poliza).PolizaId.Should().Be(polizaId);
        reserva.Lineas.First(l => l.Tipo == TipoLineaReserva.Extra).ExtraId.Should().Be(extraId);
        pago.ImporteReembolsado.Should().Be(65m);
        _pasarelaService.Verify(p => p.ReembolsarAsync("SIM-ORIG", 65m), Times.Once);
        _emailNotifier.Verify(e => e.NotificarReembolsoAsync(It.IsAny<ReembolsoEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task UpdateFechasAsync_EnConfirmadaAmpliandoDias_CobraDiferenciaYRegistraEvento() {
        var polizaId = Guid.NewGuid();
        var extraId = Guid.NewGuid();
        var reserva = CrearReservaConExtra(EstadoReserva.Confirmada, polizaId, extraId); // 3 días = 195 €
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-ORIG",
            NumeroTarjeta = "ENC-PAN",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _reservaRepo.Setup(r => r.EstaVehiculoLibreAsync(reserva.VehiculoId, Inicio, Inicio.AddDays(5), reserva.Id))
            .ReturnsAsync(true);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _tarjetaService.Setup(t => t.DescifrarNumero("ENC-PAN")).Returns("4242424242424242");
        _pasarelaService.Setup(p => p.CobrarAsync("4242424242424242", 130m, "EUR"))
            .ReturnsAsync(new ResultadoCobroPasarelaDto(true, "SIM-SUPLEMENTO"));
        _reservaRepo.Setup(r => r.UpdateWithEventsAsync(reserva, It.IsAny<IEnumerable<Evento>>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);

        // Ampliamos de 3 días (195 €) a 5 días (325 €) -> diferencia +130 €
        var res = await _service.UpdateFechasAsync(reserva.Id, new UpdateReservaDto(Inicio, Inicio.AddDays(5)));

        res.IsSuccess.Should().BeTrue();
        res.Value.PrecioTotal.Should().Be(325m);
        pago.Importe.Should().Be(325m);
        _pasarelaService.Verify(p => p.CobrarAsync("4242424242424242", 130m, "EUR"), Times.Once);
        _reservaRepo.Verify(r => r.UpdateWithEventsAsync(reserva, It.IsAny<IEnumerable<Evento>>()), Times.Once);
    }

    [Test]
    public async Task DevolverAsync_ConRetraso_AnadeDiasAlPrecioCongeladoYConservaExtras() {
        var reserva = CrearReservaConExtra(EstadoReserva.EnCurso, Guid.NewGuid(), Guid.NewGuid());
        var siguiente = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _reservaRepo.Setup(r => r.UpdateWithEventsAsync(reserva, It.IsAny<IEnumerable<Evento>>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _reservaRepo.Setup(r => r.FindReservasVivasPorVehiculoAsync(reserva.VehiculoId))
            .ReturnsAsync([siguiente]);
        _catalogoProvider.Setup(c => c.FindVehiculoByIdAsync(reserva.VehiculoId))
            .ReturnsAsync(new VehiculoCatalogoDto(reserva.VehiculoId, "1234BCD", "Toyota", "Sedan", "Blanco", 50m,
                "EnAlquiler"));

        // 2 días de retraso: vehículo pasa de 3*50=150 a 5*50=250; póliza 3*10=30; extra 3*5=15 => 295 €
        var res = await _service.DevolverAsync(reserva.Id, new DevolverReservaDto(Fin.AddDays(2), "Devuelto tarde"));

        res.IsSuccess.Should().BeTrue();
        res.Value.Estado.Should().Be(EstadoReserva.Finalizada);
        res.Value.PrecioTotal.Should().Be(295m);
        res.Value.Lineas.Should().Contain(l => l.Tipo == TipoLineaReserva.Extra && l.Subtotal == 15m);
        _catalogoProvider.Verify(c => c.ActualizarEstadoVehiculoAsync(reserva.VehiculoId, "Disponible"), Times.Once);
        _emailNotifier.Verify(
            e => e.NotificarDevolucionTardiaAsync(It.IsAny<DevolucionTardiaEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task CancelarAsync_ReservaPagada_ReembolsaEnPasarelaYNotifica() {
        var reserva = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-123",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-123", 195m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-123"));
        _reservaRepo.Setup(r => r.UpdateWithEventsAsync(reserva, It.IsAny<IEnumerable<Evento>>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.CancelarAsync(reserva.Id, new CancelarReservaDto("Cambio de planes"));

        res.IsSuccess.Should().BeTrue();
        res.Value.Estado.Should().Be(EstadoReserva.Cancelada);
        pago.Estado.Should().Be(EstadoPago.Reembolsado);
        pago.ImporteReembolsado.Should().Be(195m);
        _emailNotifier.Verify(
            e => e.NotificarReservaCanceladaAsync(It.IsAny<ReservaCanceladaEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _emailNotifier.Verify(e => e.NotificarReembolsoAsync(It.IsAny<ReembolsoEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task CancelarAsync_SiPasarelaAgotaReintentos_CancelaReservaYDejaReembolsoPendienteParaResponsable() {
        // CU-09: tras 3 intentos fallidos, la reserva pasa a Cancelada pero el pago queda Aprobado con constancia
        var reserva = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-FAIL",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-FAIL", 195m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(false, string.Empty, "Pasarela caída"));
        _reservaRepo.Setup(r => r.UpdateWithEventsAsync(reserva, It.IsAny<IEnumerable<Evento>>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.CancelarAsync(reserva.Id);

        res.IsSuccess.Should().BeTrue();
        reserva.Estado.Should().Be(EstadoReserva.Cancelada);
        pago.Estado.Should().Be(EstadoPago.Aprobado);
        pago.MotivoRechazo.Should().Contain("Reembolso pendiente");
        _pasarelaService.Verify(p => p.ReembolsarAsync("SIM-FAIL", 195m), Times.Exactly(3));
        _emailNotifier.Verify(
            e => e.NotificarReservaCanceladaAsync(It.IsAny<ReservaCanceladaEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _emailNotifier.Verify(e => e.NotificarReembolsoAsync(It.IsAny<ReembolsoEmail>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task ReintentarReembolsoPendienteAsync_CuandoPasarelaAprueba_CambiaPagoAReembolsadoYNotifica() {
        // CU-09, RF-46: el Responsable resuelve el reembolso pendiente
        var reserva = CrearReservaConExtra(EstadoReserva.Cancelada, Guid.NewGuid(), Guid.NewGuid());
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-PEND",
            MotivoRechazo = "Reembolso pendiente tras 3 intentos",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-PEND", 195m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-RESP-OK"));
        _reservaRepo.Setup(r => r.UpdateWithEventAsync(reserva, It.IsAny<Evento>()))
            .ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.ReintentarReembolsoPendienteAsync(reserva.Id, Guid.NewGuid());

        res.IsSuccess.Should().BeTrue();
        pago.Estado.Should().Be(EstadoPago.Reembolsado);
        pago.ImporteReembolsado.Should().Be(195m);
        pago.MotivoRechazo.Should().BeNull();
        _emailNotifier.Verify(e => e.NotificarReembolsoAsync(It.IsAny<ReembolsoEmail>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task ReasignarReservasTrabajadorAsync_TrabajadorDestinoValido_ReasignaTodasLasReservasVivas() {
        // CU-18: reasignar reservas vivas de un trabajador a otro activo de Operaciones antes de su baja
        var origenId = Guid.NewGuid();
        var destinoId = Guid.NewGuid();
        var r1 = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        r1.TrabajadorId = origenId;
        var destino = new Trabajador {
            Id = destinoId,
            Nombre = "Carlos",
            Apellidos = "Ruiz",
            Email = "carlos@alquiler.local",
            Telefono = "600222333",
            Dni = "87654321X",
            Tipo = TipoTrabajador.Operaciones,
            Activo = true
        };

        _trabajadorRepo.Setup(t => t.GetById(destinoId)).ReturnsAsync(destino);
        _reservaRepo.Setup(r => r.FindReservasVivasPorTrabajadorAsync(origenId)).ReturnsAsync([r1]);
        _reservaRepo.Setup(r => r.UpdateAsync(r1)).ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.ReasignarReservasTrabajadorAsync(origenId, destinoId, Guid.NewGuid());

        res.IsSuccess.Should().BeTrue();
        res.Value.ReservasReasignadas.Should().Be(1);
        r1.TrabajadorId.Should().Be(destinoId);
        _reservaRepo.Verify(r => r.UpdateAsync(r1), Times.Once);
    }

    [Test]
    public async Task ReasignarReservasTrabajadorAsync_TrabajadorDestinoMecanico_DevuelveBusinessRuleError() {
        var origenId = Guid.NewGuid();
        var mecanicoId = Guid.NewGuid();
        var mecanico = new Trabajador {
            Id = mecanicoId,
            Nombre = "Luis",
            Apellidos = "Taller",
            Email = "luis@alquiler.local",
            Telefono = "600333444",
            Dni = "11223344Z",
            Tipo = TipoTrabajador.Mecanico,
            Activo = true
        };

        _trabajadorRepo.Setup(t => t.GetById(mecanicoId)).ReturnsAsync(mecanico);

        var res = await _service.ReasignarReservasTrabajadorAsync(origenId, mecanicoId);

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<BusinessRuleError>();
    }

    [Test]
    public async Task SignalR_CreateYDevolver_EmitenEventosYNoFallanSiHubLanzaExcepcion() {
        var cliente = CrearCliente(new DateOnly(1995, 5, 10));
        var vehiculo =
            new VehiculoCatalogoDto("veh-1", "1234BCD", "Toyota Corolla", "Sedan", "Blanco", 50m, "Disponible");
        _clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        _catalogoProvider.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(vehiculo);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(Inicio, Fin, null)).ReturnsAsync([]);
        _reservaRepo.Setup(r => r.SaveAsync(It.IsAny<Reserva>())).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _reservaRepo.Setup(r => r.VehiculoTieneReservasVivasAsync("veh-1", It.IsAny<Guid?>())).ReturnsAsync(false);

        // 1. Alta emite ReservaCreada
        var resCrear = await _service.CreateAsync(new CreateReservaDto(cliente.Id, "veh-1", null, null, Inicio, Fin));
        resCrear.IsSuccess.Should().BeTrue();
        _clientProxy.Verify(p => p.SendCoreAsync(
            NotificacionEventos.ReservaCreada,
            It.IsAny<object?[]>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // 2. Devolución emite EstadoReservaCambiado y VehiculoDisponible
        var reserva = CrearReservaConExtra(EstadoReserva.EnCurso, Guid.NewGuid(), Guid.NewGuid());
        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _reservaRepo.Setup(r => r.UpdateAsync(reserva)).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        var resDevolver = await _service.DevolverAsync(reserva.Id, new DevolverReservaDto(Fin));
        resDevolver.IsSuccess.Should().BeTrue();

        _clientProxy.Verify(p => p.SendCoreAsync(
            NotificacionEventos.EstadoReservaCambiado,
            It.IsAny<object?[]>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _clientProxy.Verify(p => p.SendCoreAsync(
            NotificacionEventos.VehiculoDisponible,
            It.IsAny<object?[]>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // 3. Si SignalR falla, el alta sigue devolviendo Success (tolerancia a fallos)
        _clientProxy
            .Setup(p => p.SendCoreAsync(It.IsAny<string>(), It.IsAny<object?[]>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SignalR desconectado"));
        var resTolerante =
            await _service.CreateAsync(new CreateReservaDto(cliente.Id, "veh-1", null, null, Inicio, Fin));
        resTolerante.IsSuccess.Should().BeTrue();
    }

    [Test]
    public async Task MarcarNoPresentadoAsync_RetieneUnDiaYReembolsaElRestoEnPasarela() {
        var reserva =
            CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(),
                Guid.NewGuid()); // PrecioBaseDia = 50 €, total 195 €
        var pago = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            Importe = 195m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-NP",
            MarcaTarjeta = "Mastercard",
            UltimosCuatroDigitos = "5555"
        };

        _reservaRepo.Setup(r => r.FindByIdAsync(reserva.Id, true)).ReturnsAsync(reserva);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(reserva.Id, true)).ReturnsAsync(pago);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-NP", 145m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-NP"));
        _reservaRepo.Setup(r => r.UpdateAsync(reserva)).ReturnsAsync(ResultadoGuardadoReserva.Ok);

        var res = await _service.MarcarNoPresentadoAsync(reserva.Id);

        res.IsSuccess.Should().BeTrue();
        res.Value.Estado.Should().Be(EstadoReserva.NoPresentado);
        pago.Estado.Should().Be(EstadoPago.Reembolsado);
        pago.ImporteReembolsado.Should().Be(145m);
        _pasarelaService.Verify(p => p.ReembolsarAsync("SIM-NP", 145m), Times.Once);
    }

    [Test]
    public async Task CreateAsync_ConExtraInexistente_Devuelve404ExtraNoEncontrado() {
        var cliente = CrearCliente(new DateOnly(1990, 5, 10));
        _clienteRepo.Setup(c => c.GetByIdAsync(cliente.Id, false, It.IsAny<CancellationToken>())).ReturnsAsync(cliente);
        _catalogoProvider.Setup(c => c.FindExtrasAsync(It.IsAny<IEnumerable<(Guid, int)>>())).ReturnsAsync([]);

        var dto = new CreateReservaDto(
            cliente.Id, "veh-1", null, null, Inicio, Fin,
            Extras: [new ExtraReservaRequestDto(Guid.NewGuid(), 1)]);

        var res = await _service.CreateAsync(dto);

        res.IsFailure.Should().BeTrue();
        res.Error.Should().BeOfType<NotFoundError>();
        res.Error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
    }

    [Test]
    public async Task ResolverAfectacionTallerAsync_ReasignaSiHaySustitutoYCancelaConReembolsoSiNoHay() {
        var original = new VehiculoCatalogoDto("veh-1", "1111BBB", "Toyota Corolla", "Sedan", "Blanco", 50m, "Reservado");
        var sustituto = new VehiculoCatalogoDto("veh-2", "2222CCC", "Mazda 3", "Sedan", "Gris", 55m, "Disponible");

        var r1 = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        r1.Codigo = "RES-TALLER-1";
        var r2 = CrearReservaConExtra(EstadoReserva.Confirmada, Guid.NewGuid(), Guid.NewGuid());
        r2.Codigo = "RES-TALLER-2";
        r2.FechaRecogida = Inicio.AddDays(5);
        r2.FechaDevolucion = Fin.AddDays(5);
        r2.PrecioTotal = 150m;

        var pagoR2 = new Pago {
            Id = Guid.NewGuid(),
            ReservaId = r2.Id,
            Importe = 150m,
            Estado = EstadoPago.Aprobado,
            ReferenciaPasarela = "SIM-R2",
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242"
        };

        _catalogoProvider.Setup(c => c.FindVehiculoByIdAsync("veh-1")).ReturnsAsync(original);
        _catalogoProvider.Setup(c => c.FindVehiculosActivosAsync("Sedan")).ReturnsAsync([original, sustituto]);
        _reservaRepo.Setup(r => r.FindReservasVivasPorVehiculoAsync("veh-1")).ReturnsAsync([r1, r2]);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(r1.FechaRecogida, r1.FechaDevolucion, r1.Id)).ReturnsAsync([]);
        _reservaRepo.Setup(r => r.FindVehiculosOcupadosAsync(r2.FechaRecogida, r2.FechaDevolucion, r2.Id)).ReturnsAsync(["veh-2"]);
        _reservaRepo.Setup(r => r.UpdateAsync(It.IsAny<Reserva>())).ReturnsAsync(ResultadoGuardadoReserva.Ok);
        _pagoRepo.Setup(p => p.FindPagoAprobadoAsync(r2.Id, true)).ReturnsAsync(pagoR2);
        _pasarelaService.Setup(p => p.ReembolsarAsync("SIM-R2", 150m))
            .ReturnsAsync(new ResultadoReembolsoPasarelaDto(true, "REF-R2"));

        var res = await _service.ResolverAfectacionTallerAsync("veh-1", "Revisión frenos");

        res.IsSuccess.Should().BeTrue();
        res.Value.Reasignadas.Should().Be(1);
        res.Value.Canceladas.Should().Be(1);
        r1.VehiculoId.Should().Be("veh-2");
        r2.Estado.Should().Be(EstadoReserva.Cancelada);
        pagoR2.Estado.Should().Be(EstadoPago.Reembolsado);
        _emailNotifier.Verify(e => e.NotificarAfectacionTallerAsync(
            It.Is<AfectacionTallerEmail>(m => m.TipoAfectacion == TipoAfectacionTaller.CambioVehiculo),
            It.IsAny<CancellationToken>()), Times.Once);
        _emailNotifier.Verify(e => e.NotificarAfectacionTallerAsync(
            It.Is<AfectacionTallerEmail>(m => m.TipoAfectacion == TipoAfectacionTaller.CancelacionReserva),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Cliente CrearCliente(DateOnly fechaNacimiento) => new() {
        Id = Guid.NewGuid(),
        Nombre = "Ana",
        Apellidos = "García",
        Email = "ana@test.local",
        Telefono = "600111222",
        FechaNacimiento = fechaNacimiento,
        Dni = "12345678Z",
        Activo = true
    };

    private static Reserva CrearReservaConExtra(EstadoReserva estado, Guid polizaId, Guid extraId) {
        var cliente = CrearCliente(new DateOnly(1990, 5, 10));
        var reservaId = Guid.NewGuid();
        return new Reserva {
            Id = reservaId,
            Codigo = "RES-20261202-ABC123",
            ClienteId = cliente.Id,
            Cliente = cliente,
            VehiculoId = "veh-1",
            FechaRecogida = Inicio,
            FechaDevolucion = Fin,
            Estado = estado,
            PrecioBaseDiaCongelado = 50m,
            NombrePolizaCongelada = "Todo Riesgo",
            IncrementoPolizaDiaCongelado = 10m,
            PrecioTotal = 195m,
            Lineas = [
                new LineaReserva {
                    ReservaId = reservaId, Tipo = TipoLineaReserva.Vehiculo, Concepto = "Toyota (1234BCD)",
                    Cantidad = 3, PrecioUnitario = 50m, Subtotal = 150m
                },
                new LineaReserva {
                    ReservaId = reservaId, Tipo = TipoLineaReserva.Poliza, Concepto = "Todo Riesgo", Cantidad = 3,
                    PrecioUnitario = 10m, Subtotal = 30m, PolizaId = polizaId
                },
                new LineaReserva {
                    ReservaId = reservaId, Tipo = TipoLineaReserva.Extra, Concepto = "GPS (x1)", Cantidad = 3,
                    PrecioUnitario = 5m, Subtotal = 15m, ExtraId = extraId
                }
            ]
        };
    }

    private static OficinaResponseDto CrearOficina() {
        return new OficinaResponseDto(
            "Oficina Central Leganés",
            "Av. Universidad 1",
            "Leganés",
            "28911",
            "+34 916 000 111",
            "oficina@alquiler.local",
            new LocalizacionDto(40.3319, -3.7635),
            DayOfWeek.Monday,
            DayOfWeek.Friday,
            new TimeOnly(9, 0),
            new TimeOnly(20, 0),
            "Lunes a Viernes de 09:00 a 20:00",
            new ResponsableResumenDto(Guid.NewGuid(), "Elena", "Sánchez", "resp@alquiler.local", "600000000"),
            Ahora);
    }

    private sealed class RelojFijoReserva(DateTimeOffset ahora) : TimeProvider {
        public override DateTimeOffset GetUtcNow() {
            return ahora;
        }
    }
}
