using Alquiler_Vehiculos.Controllers.Reservas;
using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Reservas;
using Alquiler_Vehiculos.Services.Reservas.Extra;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

/// <summary>
/// Tests unitarios del controlador de extras con el servicio simulado:
/// comprueban que cada resultado del servicio se traduce al código HTTP correcto.
/// Requisitos cubiertos: RF-24.
/// </summary>
[TestFixture]
[Category("Unit")]
public class ExtraControllerTests {
    private Mock<IExtraService> _service = null!;
    private ExtraController _controller = null!;
    private static readonly Guid Id = Guid.Parse("7f3e2a10-5b4c-4d8e-9a61-2c0b8d4e6f19");

    private static readonly ExtraDto Dto = new(
        Id,
        "Silla infantil",
        "Asiento homologado para niños de 9 a 18 kg",
        6.50m,
        true,
        new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
        null,
        null);

    private static readonly CreateExtraDto Alta = new("Silla infantil", "Asiento homologado para niños de 9 a 18 kg", 6.50m);
    private static readonly UpdateExtraDto Cambio = new("Silla elevadora", "Elevador para niños de 15 a 36 kg", 4.25m);

    [SetUp]
    public void SetUp() {
        _service = new Mock<IExtraService>();
        _controller = new ExtraController(_service.Object);
    }

    [TestFixture]
    public class CasosPositivos : ExtraControllerTests {
        [Test]
        public async Task GetAll_ConExtras_Devuelve200ConLaLista() {
            // Arrange
            ExtraDto[] lista = [Dto];
            _service.Setup(s => s.GetAll()).ReturnsAsync(lista);

            // Act
            var resultado = await _controller.GetAll();

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(lista);
            _service.Verify(s => s.GetAll(), Times.Once);
        }

        [Test]
        public async Task GetByNombre_ExtraExistente_Devuelve200ConElExtra() {
            // Arrange
            _service.Setup(s => s.GetByNombre("Silla infantil")).ReturnsAsync(Result.Success<ExtraDto, DomainError>(Dto));

            // Act
            var resultado = await _controller.GetByNombre("Silla infantil");

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(Dto);
            _service.Verify(s => s.GetByNombre("Silla infantil"), Times.Once);
        }

        [Test]
        public async Task GetById_ExtraExistente_Devuelve200ConElExtra() {
            // Arrange
            _service.Setup(s => s.GetById(Id)).ReturnsAsync(Result.Success<ExtraDto, DomainError>(Dto));

            // Act
            var resultado = await _controller.GetById(Id);

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(Dto);
            _service.Verify(s => s.GetById(Id), Times.Once);
        }

        [Test]
        public async Task GetAllHistory_ConExtras_Devuelve200ConElHistorico() {
            // Arrange
            IEnumerable<ExtraDto> historico = [Dto, Dto with { Id = Guid.NewGuid(), Nombre = "GPS", IsActive = false }];
            _service.Setup(s => s.GetAllHistory()).ReturnsAsync(Result.Success<IEnumerable<ExtraDto>, DomainError>(historico));

            // Act
            var resultado = await _controller.GetAllHistory();

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(historico);
            _service.Verify(s => s.GetAllHistory(), Times.Once);
        }

        [Test]
        public async Task Create_DatosValidos_Devuelve201ConUbicacion() {
            // Arrange
            _service.Setup(s => s.Create(Alta)).ReturnsAsync(Result.Success<ExtraDto, DomainError>(Dto));

            // Act
            var resultado = await _controller.Create(Alta);

            // Assert
            var respuesta = resultado.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
            respuesta.StatusCode.Should().Be(201);
            respuesta.Value.Should().BeSameAs(Dto);
            respuesta.ActionName.Should().Be(nameof(ExtraController.GetById));
            respuesta.RouteValues!["id"].Should().Be(Id);
            _service.Verify(s => s.Create(Alta), Times.Once);
        }

        [Test]
        public async Task Update_DatosValidos_Devuelve200ConElExtraActualizado() {
            // Arrange
            var actualizado = Dto with { Nombre = "Silla elevadora" };
            _service.Setup(s => s.Update(Cambio, Id)).ReturnsAsync(Result.Success<ExtraDto, DomainError>(actualizado));

            // Act
            var resultado = await _controller.Update(Id, Cambio);

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(actualizado);
            _service.Verify(s => s.Update(Cambio, Id), Times.Once);
        }

        [Test]
        public async Task SoftDelete_ExtraActivo_Devuelve200ConTrue() {
            // Arrange
            _service.Setup(s => s.SoftDelete(Id)).ReturnsAsync(Result.Success<bool, DomainError>(true));

            // Act
            var resultado = await _controller.SoftDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(true);
            _service.Verify(s => s.SoftDelete(Id), Times.Once);
            _service.Verify(s => s.HardDelete(It.IsAny<Guid>()), Times.Never);
        }

        [Test]
        public async Task HardDelete_ExtraSinReservas_Devuelve200ConTrue() {
            // Arrange
            _service.Setup(s => s.HardDelete(Id)).ReturnsAsync(Result.Success<bool, DomainError>(true));

            // Act
            var resultado = await _controller.HardDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(true);
            _service.Verify(s => s.HardDelete(Id), Times.Once);
            _service.Verify(s => s.SoftDelete(It.IsAny<Guid>()), Times.Never);
        }

        [Test]
        public async Task Restore_ExtraInactivo_Devuelve200ConElExtra() {
            // Arrange
            _service.Setup(s => s.Restore(Id)).ReturnsAsync(Result.Success<ExtraDto, DomainError>(Dto));

            // Act
            var resultado = await _controller.Restore(Id);

            // Assert
            resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(Dto);
            _service.Verify(s => s.Restore(Id), Times.Once);
        }
    }

    [TestFixture]
    public class CasosNegativos : ExtraControllerTests {
        [Test]
        public async Task GetByNombre_NombreInexistente_Devuelve404() {
            // Arrange
            _service.Setup(s => s.GetByNombre("Cadenas para nieve"))
                .ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.NotFoundExtraNombre("Cadenas para nieve")));

            // Act
            var resultado = await _controller.GetByNombre("Cadenas para nieve");

            // Assert
            resultado.Result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Test]
        public async Task GetById_IdInexistente_Devuelve404() {
            // Arrange
            _service.Setup(s => s.GetById(Id)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.NotFoundExtra(Id)));

            // Act
            var resultado = await _controller.GetById(Id);

            // Assert
            resultado.Result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Test]
        public async Task Create_DatosInvalidos_Devuelve400ConLosCampos() {
            // Arrange
            var error = ValidationError.WithFieldErrors(new Dictionary<string, string[]> {
                ["PrecioBaseDia"] = ["El precio debe ser mayor que cero."]
            });
            _service.Setup(s => s.Create(Alta)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(error));

            // Act
            var resultado = await _controller.Create(Alta);

            // Assert
            resultado.Result.Should().BeOfType<BadRequestObjectResult>();
        }

        [Test]
        public async Task Create_NombreDuplicado_Devuelve409() {
            // Arrange
            _service.Setup(s => s.Create(Alta)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.ExtraYaExiste("Silla infantil")));

            // Act
            var resultado = await _controller.Create(Alta);

            // Assert
            resultado.Result.Should().BeOfType<ConflictObjectResult>();
        }

        [Test]
        public async Task Update_IdInexistente_Devuelve404() {
            // Arrange
            _service.Setup(s => s.Update(Cambio, Id)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.NotFoundExtra(Id)));

            // Act
            var resultado = await _controller.Update(Id, Cambio);

            // Assert
            resultado.Result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Test]
        public async Task Update_NombreDeOtroExtra_Devuelve409() {
            // Arrange
            _service.Setup(s => s.Update(Cambio, Id)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.ExtraYaExiste("Silla elevadora")));

            // Act
            var resultado = await _controller.Update(Id, Cambio);

            // Assert
            resultado.Result.Should().BeOfType<ConflictObjectResult>();
        }

        [Test]
        public async Task SoftDelete_IdInexistente_Devuelve404() {
            // Arrange
            _service.Setup(s => s.SoftDelete(Id)).ReturnsAsync(Result.Failure<bool, DomainError>(ExtraError.NotFoundExtra(Id)));

            // Act
            var resultado = await _controller.SoftDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<NotFoundObjectResult>();
        }

        [Test]
        public async Task SoftDelete_ExtraYaInactivo_Devuelve409() {
            // Arrange
            _service.Setup(s => s.SoftDelete(Id)).ReturnsAsync(Result.Failure<bool, DomainError>(ExtraError.ExtraYaInactivo(Id)));

            // Act
            var resultado = await _controller.SoftDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<ConflictObjectResult>();
        }

        [Test]
        public async Task HardDelete_ExtraConReservas_Devuelve409() {
            // Arrange
            _service.Setup(s => s.HardDelete(Id))
                .ReturnsAsync(Result.Failure<bool, DomainError>(ExtraError.ExtraTieneReservasReferenciadas(Id)));

            // Act
            var resultado = await _controller.HardDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<ConflictObjectResult>();
        }

        [Test]
        public async Task HardDelete_FalloAlBorrar_Devuelve422() {
            // Arrange
            _service.Setup(s => s.HardDelete(Id)).ReturnsAsync(Result.Failure<bool, DomainError>(ExtraError.BorradoError()));

            // Act
            var resultado = await _controller.HardDelete(Id);

            // Assert
            resultado.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(422);
        }

        [Test]
        public async Task Restore_ExtraYaActivo_Devuelve409() {
            // Arrange
            _service.Setup(s => s.Restore(Id)).ReturnsAsync(Result.Failure<ExtraDto, DomainError>(ExtraError.ExtraYaActivo(Id)));

            // Act
            var resultado = await _controller.Restore(Id);

            // Assert
            resultado.Result.Should().BeOfType<ConflictObjectResult>();
        }
    }
}
