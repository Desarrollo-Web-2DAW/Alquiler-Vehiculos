using System.Security.Claims;
using Alquiler_Vehiculos.Controllers.Pagos;
using Alquiler_Vehiculos.Controllers.Reservas;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

/// <summary>
/// Pruebas unitarias de <see cref="ReservasController"/> y <see cref="PagosController"/>
/// verificando mapeo HTTP y matriz de permisos por claims (RF-26 a RF-33, RF-46).
/// </summary>
[TestFixture]
[Category("Unit")]
public class ReservasYPagosControllerTests {
    private Mock<IReservaService> _reservaService = null!;
    private Mock<IPagoService> _pagoService = null!;
    private ReservasController _reservasController = null!;
    private PagosController _pagosController = null!;

    [SetUp]
    public void SetUp() {
        _reservaService = new Mock<IReservaService>();
        _pagoService = new Mock<IPagoService>();
        _reservasController = new ReservasController(_reservaService.Object, NullLogger<ReservasController>.Instance);
        _pagosController = new PagosController(_pagoService.Object, _reservaService.Object, NullLogger<PagosController>.Instance);
    }

    [Test]
    public async Task Reservas_GetAll_ComoMecanico_DevuelveForbid() {
        ConfigurarUsuario(_reservasController, RolUsuario.Trabajador, tipoTrabajador: TipoTrabajador.Mecanico);

        var res = await _reservasController.GetAll();

        res.Result.Should().BeOfType<ForbidResult>();
        _reservaService.Verify(s => s.FindAllAsync(), Times.Never);
    }

    [Test]
    public async Task Reservas_GetAll_ComoCliente_SoloConsultaSusPropiasReservas() {
        var clienteId = Guid.NewGuid();
        ConfigurarUsuario(_reservasController, RolUsuario.Cliente, clienteId: clienteId);
        _reservaService.Setup(s => s.FindByClienteIdAsync(clienteId))
            .ReturnsAsync(Result.Success<IReadOnlyList<ReservaResponseDto>, DomainError>([CrearReservaDto(clienteId)]));

        var res = await _reservasController.GetAll();

        res.Result.Should().BeOfType<OkObjectResult>();
        _reservaService.Verify(s => s.FindByClienteIdAsync(clienteId), Times.Once);
        _reservaService.Verify(s => s.FindAllAsync(), Times.Never);
    }

    [Test]
    public async Task Reservas_GetById_ClienteAjeno_DevuelveForbid() {
        var clienteId = Guid.NewGuid();
        var otroClienteId = Guid.NewGuid();
        var reserva = CrearReservaDto(otroClienteId);

        ConfigurarUsuario(_reservasController, RolUsuario.Cliente, clienteId: clienteId);
        _reservaService.Setup(s => s.FindByIdAsync(reserva.Id))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(reserva));

        var res = await _reservasController.GetById(reserva.Id);

        res.Result.Should().BeOfType<ForbidResult>();
    }

    [Test]
    public async Task Reservas_Create_ClienteParaOtroCliente_DevuelveForbid() {
        var clienteId = Guid.NewGuid();
        ConfigurarUsuario(_reservasController, RolUsuario.Cliente, clienteId: clienteId);

        var dto = new CreateReservaDto(Guid.NewGuid(), "veh-1", null, null, DateTime.UtcNow.AddDays(2), DateTime.UtcNow.AddDays(4));
        var res = await _reservasController.Create(dto);

        res.Result.Should().BeOfType<ForbidResult>();
        _reservaService.Verify(s => s.CreateAsync(It.IsAny<CreateReservaDto>(), It.IsAny<Guid?>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Test]
    public async Task Reservas_Recoger_ComoMecanico_DevuelveForbid_ComoOperaciones_Devuelve200() {
        var reserva = CrearReservaDto(Guid.NewGuid());
        _reservaService.Setup(s => s.RecogerAsync(reserva.Id, It.IsAny<Guid?>()))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(reserva));

        ConfigurarUsuario(_reservasController, RolUsuario.Trabajador, tipoTrabajador: TipoTrabajador.Mecanico);
        var resMecanico = await _reservasController.Recoger(reserva.Id);
        resMecanico.Result.Should().BeOfType<ForbidResult>();

        ConfigurarUsuario(_reservasController, RolUsuario.Trabajador, tipoTrabajador: TipoTrabajador.Operaciones);
        var resOperaciones = await _reservasController.Recoger(reserva.Id);
        resOperaciones.Result.Should().BeOfType<OkObjectResult>();
    }

    [Test]
    public async Task Pagos_Pagar_ClienteAjenoOMecanico_DevuelveForbid() {
        var duenoId = Guid.NewGuid();
        var reserva = CrearReservaDto(duenoId);
        var dto = new PagarReservaDto("Credito", "4242424242424242", 12, 2028, "123");

        _reservaService.Setup(s => s.FindByIdAsync(reserva.Id))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(reserva));

        ConfigurarUsuario(_pagosController, RolUsuario.Cliente, clienteId: Guid.NewGuid());
        (await _pagosController.Pagar(reserva.Id, dto)).Result.Should().BeOfType<ForbidResult>();

        ConfigurarUsuario(_pagosController, RolUsuario.Trabajador, tipoTrabajador: TipoTrabajador.Mecanico);
        (await _pagosController.Pagar(reserva.Id, dto)).Result.Should().BeOfType<ForbidResult>();

        _pagoService.Verify(p => p.PagarReservaAsync(It.IsAny<Guid>(), It.IsAny<PagarReservaDto>(), It.IsAny<Guid?>()), Times.Never);
    }

    [Test]
    public async Task Pagos_Pagar_ClientePropietario_Devuelve201Created() {
        var clienteId = Guid.NewGuid();
        var reserva = CrearReservaDto(clienteId);
        var dto = new PagarReservaDto("Credito", "4242424242424242", 12, 2028, "123");
        var pagoResp = new PagoResponseDto(
            Guid.NewGuid(), reserva.Id, 150m, null, "EUR", EstadoPago.Aprobado,
            DateTime.UtcNow, "Visa", "4242", "SIM-1", null);

        ConfigurarUsuario(_pagosController, RolUsuario.Cliente, clienteId: clienteId);
        _reservaService.Setup(s => s.FindByIdAsync(reserva.Id))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(reserva));
        _pagoService.Setup(p => p.PagarReservaAsync(reserva.Id, dto, It.IsAny<Guid?>()))
            .ReturnsAsync(Result.Success<PagoResponseDto, DomainError>(pagoResp));

        var res = await _pagosController.Pagar(reserva.Id, dto);

        var created = res.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.StatusCode.Should().Be(StatusCodes.Status201Created);
    }

    private static void ConfigurarUsuario(
        ControllerBase controller,
        RolUsuario rol,
        Guid? clienteId = null,
        TipoTrabajador? tipoTrabajador = null) {
        var claims = new List<Claim> {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Role, rol.ToString())
        };
        if (clienteId.HasValue) claims.Add(new Claim("cliente_id", clienteId.Value.ToString()));
        if (tipoTrabajador.HasValue) claims.Add(new Claim("tipo_trabajador", tipoTrabajador.Value.ToString()));

        controller.ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
            }
        };
    }

    private static ReservaResponseDto CrearReservaDto(Guid clienteId) => new(
        Guid.NewGuid(), "RES-20261202-TEST01", clienteId, "Ana García", "veh-1", null,
        DateTime.UtcNow.AddDays(2), DateTime.UtcNow.AddDays(5), null, DateTime.UtcNow.AddMinutes(30),
        EstadoReserva.Pendiente, 150m, "EUR", null, null, DateTime.UtcNow, [], []);
}
