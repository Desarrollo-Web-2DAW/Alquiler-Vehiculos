using System.Security.Claims;
using Alquiler_Vehiculos.Controllers.Valoraciones;
using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Services.Valoraciones;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

[TestFixture]
[Category("Unit")]
public class ValoracionesControllerTests {
    private Mock<IValoracionService> _service = null!;
    private ValoracionesController _controller = null!;
    private static readonly Guid ClienteId = Guid.Parse("c5ad71bb-745a-45b2-bfd1-99580d435d26");
    private static readonly Guid Id = Guid.Parse("a5ad71bb-745a-45b2-bfd1-99580d435d26");
    private static readonly Guid ReservaId = Guid.Parse("b5ad71bb-745a-45b2-bfd1-99580d435d26");
    private static readonly CreateValoracionDto Alta = new(ReservaId, 5, "Muy buen servicio");
    private static readonly UpdateValoracionDto Cambio = new(4, "Servicio correcto");

    [SetUp]
    public void SetUp() {
        _service = new Mock<IValoracionService>();
        _controller = new ValoracionesController(_service.Object, NullLogger<ValoracionesController>.Instance) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        Autenticar(ClienteId.ToString());
    }

    private void Autenticar(string? clienteId) {
        // El id de Identity NO debe confundirse con el id del perfil de cliente.
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, Id.ToString()) };
        if (clienteId is not null) claims.Add(new Claim("cliente_id", clienteId));
        _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [TestCase(null)]
    [TestCase("no-es-guid")]
    public async Task Escrituras_SinPerfilClienteValido_DevuelvenForbidSinLlamarAlServicio(string? clienteId) {
        // Arrange
        Autenticar(clienteId);
        // Act
        var alta = await _controller.Create(Alta);
        var cambio = await _controller.Update(Id, Cambio);
        var baja = await _controller.Delete(Id);
        // Assert
        alta.Should().BeOfType<ForbidResult>();
        cambio.Should().BeOfType<ForbidResult>();
        baja.Should().BeOfType<ForbidResult>();
        _service.Verify(s => s.Create(It.IsAny<CreateValoracionDto>(), It.IsAny<Guid>()), Times.Never);
        _service.Verify(s => s.Update(It.IsAny<UpdateValoracionDto>(), It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _service.Verify(s => s.Delete(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task Create_ClienteValido_Devuelve201ConRutaDeReservaYPerfilCorrecto() {
        // Arrange
        var dto = new ValoracionDto(Id, 5, Alta.Texto, new DateTime(2026, 12, 10));
        _service.Setup(s => s.Create(Alta, ClienteId)).ReturnsAsync(Result.Success<ValoracionDto, DomainError>(dto));
        // Act
        var resultado = await _controller.Create(Alta);
        // Assert
        var respuesta = resultado.Should().BeOfType<CreatedAtActionResult>().Subject;
        respuesta.Value.Should().BeSameAs(dto);
        respuesta.ActionName.Should().Be(nameof(ValoracionesController.GetByReservaId));
        respuesta.RouteValues!["reservaId"].Should().Be(ReservaId);
        _service.Verify(s => s.Create(Alta, ClienteId), Times.Once);
        _service.Verify(s => s.Create(It.IsAny<CreateValoracionDto>(), Id), Times.Never);
    }

    [Test]
    public async Task Update_ValoracionPropia_Devuelve200ConDatosActualizados() {
        // Arrange
        var dto = new ValoracionDto(Id, 4, Cambio.Texto, new DateTime(2026, 12, 10));
        _service.Setup(s => s.Update(Cambio, Id, ClienteId)).ReturnsAsync(Result.Success<ValoracionDto, DomainError>(dto));
        // Act
        var resultado = await _controller.Update(Id, Cambio);
        // Assert
        resultado.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(dto);
        _service.Verify(s => s.Update(Cambio, Id, ClienteId), Times.Once);
    }

    [Test]
    public async Task Delete_ValoracionPropia_Devuelve204() {
        // Arrange
        _service.Setup(s => s.Delete(Id, ClienteId)).ReturnsAsync(Result.Success<bool, DomainError>(true));
        // Act
        var resultado = await _controller.Delete(Id);
        // Assert
        resultado.Should().BeOfType<NoContentResult>();
        _service.Verify(s => s.Delete(Id, ClienteId), Times.Once);
    }

    [Test]
    public async Task GetByReservaId_Existe_Devuelve200ConValoracion() {
        // Arrange
        var dto = new ValoracionDto(Id, 5, Alta.Texto, new DateTime(2026, 12, 10));
        _service.Setup(s => s.GetByReservaId(ReservaId)).ReturnsAsync(Result.Success<ValoracionDto, DomainError>(dto));
        // Act
        var resultado = await _controller.GetByReservaId(ReservaId);
        // Assert
        resultado.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(dto);
        _service.Verify(s => s.GetByReservaId(ReservaId), Times.Once);
    }

    [TestCase("alta", 400)]
    [TestCase("alta", 403)]
    [TestCase("alta", 404)]
    [TestCase("alta", 409)]
    [TestCase("cambio", 400)]
    [TestCase("cambio", 403)]
    [TestCase("cambio", 404)]
    [TestCase("baja", 403)]
    [TestCase("baja", 404)]
    [TestCase("consulta", 404)]
    public async Task Accion_ErrorDeDominio_ConservaCodigoMensajeYEstadoHttp(string accion, int estado) {
        // Arrange
        DomainError error = estado switch {
            400 => ValidationError.WithFieldErrors(new() { ["Puntuacion"] = ["Debe estar entre 1 y 5"] }),
            403 => new ForbiddenError("VALORACION_AJENA", "No pertenece al cliente"),
            409 => new ConflictError("VALORACION_DUPLICADA", "La reserva ya está valorada"),
            _ => new NotFoundError("VALORACION_NO_ENCONTRADA", "No existe la valoración")
        };
        _service.Setup(s => s.Create(Alta, ClienteId)).ReturnsAsync(Result.Failure<ValoracionDto, DomainError>(error));
        _service.Setup(s => s.Update(Cambio, Id, ClienteId)).ReturnsAsync(Result.Failure<ValoracionDto, DomainError>(error));
        _service.Setup(s => s.Delete(Id, ClienteId)).ReturnsAsync(Result.Failure<bool, DomainError>(error));
        _service.Setup(s => s.GetByReservaId(ReservaId)).ReturnsAsync(Result.Failure<ValoracionDto, DomainError>(error));
        // Act
        var resultado = accion switch {
            "alta" => await _controller.Create(Alta),
            "cambio" => await _controller.Update(Id, Cambio),
            "baja" => await _controller.Delete(Id),
            _ => await _controller.GetByReservaId(ReservaId)
        };
        // Assert
        var respuesta = resultado.Should().BeAssignableTo<ObjectResult>().Subject;
        respuesta.StatusCode.Should().Be(estado);
        if (error is ValidationError validacion)
            respuesta.Value.Should().BeEquivalentTo(new { code = error.Code, message = error.Message, details = validacion.ValidationErrors });
        else respuesta.Value.Should().BeEquivalentTo(new { code = error.Code, message = error.Message });
        _service.Verify(s => s.Create(Alta, ClienteId), accion == "alta" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Update(Cambio, Id, ClienteId), accion == "cambio" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Delete(Id, ClienteId), accion == "baja" ? Times.Once() : Times.Never());
        _service.Verify(s => s.GetByReservaId(ReservaId), accion == "consulta" ? Times.Once() : Times.Never());
    }
}
