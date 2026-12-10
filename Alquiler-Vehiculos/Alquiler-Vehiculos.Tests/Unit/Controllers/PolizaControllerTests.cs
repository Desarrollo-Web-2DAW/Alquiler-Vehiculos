using Alquiler_Vehiculos.Controllers.Poliza;
using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Poliza;
using Alquiler_Vehiculos.Services.Poliza;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

[TestFixture]
[Category("Unit")]
public class PolizaControllerTests {
    private Mock<IPolizaService> _service = null!;
    private PolizaController _controller = null!;
    private static readonly Guid Id = Guid.Parse("c5ad71bb-745a-45b2-bfd1-99580d435d26");

    [SetUp]
    public void SetUp() {
        _service = new Mock<IPolizaService>();
        _controller = new PolizaController(_service.Object);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetAll_ConYSinDatos_Devuelve200(bool vacia) {
        // Arrange
        PolizaDto[] datos = vacia ? [] : [new() { Id = Id, Nombre = "Ampliada" }];
        _service.Setup(s => s.GetAll()).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.GetAll();
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.GetAll(), Times.Once);
    }

    [Test]
    public async Task GetActivas_FiltraYDevuelveSoloPolizasActivas() {
        var activa = new PolizaDto { Id = Id, Nombre = "Básica", IsActivo = true };
        var inactiva = new PolizaDto { Id = Guid.NewGuid(), Nombre = "Antigua", IsActivo = false };
        _service.Setup(s => s.GetAll()).ReturnsAsync([activa, inactiva]);

        var resultado = await _controller.GetActivas();

        var ok = resultado.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeAssignableTo<IEnumerable<PolizaDto>>()
            .Which.Should().ContainSingle().Which.Should().BeSameAs(activa);
    }

    [TestCase("consulta")]
    [TestCase("alta")]
    [TestCase("cambio")]
    public async Task Accion_Correcta_DevuelveDtoYUbicacionEnAlta(string accion) {
        // Arrange
        var alta = new CreatePolizaDto { Nombre = "Ampliada" };
        var cambio = new UpdatePolizaDto { Nombre = "Premium" };
        var dto = new PolizaDto { Id = Id, Nombre = "Cobertura" };
        _service.Setup(s => s.GetById(Id)).ReturnsAsync(Result.Success<PolizaDto, DomainError>(dto));
        _service.Setup(s => s.Create(alta)).ReturnsAsync(Result.Success<PolizaDto, DomainError>(dto));
        _service.Setup(s => s.Update(cambio, Id)).ReturnsAsync(Result.Success<PolizaDto, DomainError>(dto));
        // Act
        var resultado = accion switch {
            "consulta" => await _controller.GetById(Id),
            "alta" => await _controller.Create(alta),
            _ => await _controller.Update(Id, cambio)
        };
        // Assert
        if (accion == "alta") {
            var respuesta = resultado.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
            respuesta.StatusCode.Should().Be(201);
            respuesta.Value.Should().BeSameAs(dto);
            respuesta.ActionName.Should().Be(nameof(PolizaController.GetById));
            respuesta.RouteValues!["id"].Should().Be(Id);
        } else resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(dto);
        _service.Verify(s => s.GetById(Id), accion == "consulta" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Create(alta), accion == "alta" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Update(cambio, Id), accion == "cambio" ? Times.Once() : Times.Never());
    }

    [Test]
    public async Task Delete_Correcto_Devuelve200ConTrue() {
        // Arrange
        _service.Setup(s => s.SoftDelete(Id)).ReturnsAsync(Result.Success<bool, DomainError>(true));
        // Act
        var resultado = await _controller.Delete(Id);
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(true);
        _service.Verify(s => s.SoftDelete(Id), Times.Once);
    }

    [TestCase("consulta", 404)]
    [TestCase("alta", 400)]
    [TestCase("cambio", 400)]
    [TestCase("cambio", 404)]
    [TestCase("cambio", 422)]
    [TestCase("baja", 404)]
    [TestCase("baja", 422)]
    public async Task Accion_ErrorDeDominio_DevuelveEstadoCodigoYDetalles(string accion, int estado) {
        // Arrange
        DomainError error = estado switch {
            404 => PolizaError.NotFoundPoliza(Id),
            422 => PolizaError.PolizaBasicaProtegida(),
            _ => ValidationError.WithFieldErrors(new() { ["Nombre"] = ["Nombre incorrecto"] })
        };
        var alta = new CreatePolizaDto();
        var cambio = new UpdatePolizaDto();
        _service.Setup(s => s.GetById(Id)).ReturnsAsync(Result.Failure<PolizaDto, DomainError>(error));
        _service.Setup(s => s.Create(alta)).ReturnsAsync(Result.Failure<PolizaDto, DomainError>(error));
        _service.Setup(s => s.Update(cambio, Id)).ReturnsAsync(Result.Failure<PolizaDto, DomainError>(error));
        _service.Setup(s => s.SoftDelete(Id)).ReturnsAsync(Result.Failure<bool, DomainError>(error));
        // Act
        ActionResult resultado = accion switch {
            "consulta" => (await _controller.GetById(Id)).Result!,
            "alta" => (await _controller.Create(alta)).Result!,
            "cambio" => (await _controller.Update(Id, cambio)).Result!,
            _ => (await _controller.Delete(Id)).Result!
        };
        // Assert
        var respuesta = resultado.Should().BeAssignableTo<ObjectResult>().Subject;
        respuesta.StatusCode.Should().Be(estado);
        if (error is ValidationError validacion)
            respuesta.Value.Should().BeEquivalentTo(new { code = error.Code, message = error.Message, details = validacion.ValidationErrors });
        else respuesta.Value.Should().BeEquivalentTo(new { code = error.Code, message = error.Message });
        _service.Verify(s => s.GetById(Id), accion == "consulta" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Create(alta), accion == "alta" ? Times.Once() : Times.Never());
        _service.Verify(s => s.Update(cambio, Id), accion == "cambio" ? Times.Once() : Times.Never());
        _service.Verify(s => s.SoftDelete(Id), accion == "baja" ? Times.Once() : Times.Never());
    }
}
