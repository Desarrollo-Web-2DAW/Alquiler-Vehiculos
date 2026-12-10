using Alquiler_Vehiculos.Controllers.Analytics;
using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Services.Analytics;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

[TestFixture]
[Category("Unit")]
public class EstadisticasControllerTests {
    private Mock<IEstadisticasService> _service = null!;
    private EstadisticasController _controller = null!;

    [SetUp]
    public void SetUp() {
        _service = new Mock<IEstadisticasService>();
        _controller = new EstadisticasController(_service.Object, NullLogger<EstadisticasController>.Instance);
    }

    [TestCase("modelos", "2026-13", 10)]
    [TestCase("polizas", "2026-00", 10)]
    [TestCase("categorias", "12-2026", 10)]
    [TestCase("modelos", "2026-12", 0)]
    [TestCase("polizas", "2026-12", 101)]
    [TestCase("categorias", "2026-12", -1)]
    public async Task Ranking_ParametrosInvalidos_Devuelve400SinConsultar(string ranking, string periodo, int limite) {
        // Arrange
        // Act
        ActionResult resultado = ranking switch {
            "modelos" => (await _controller.ObtenerModelosMasReservados(periodo, limite)).Result!,
            "polizas" => (await _controller.ObtenerPolizasMasContratadas(periodo, limite)).Result!,
            _ => (await _controller.ObtenerCategoriasMasAlquiladas(periodo, limite)).Result!
        };
        // Assert
        resultado.Should().BeOfType<BadRequestObjectResult>().Which.Value.Should().Be(
            limite is < 1 or > 100 ? "El límite debe estar entre 1 y 100." :
            ranking == "categorias" ? "El mes debe tener el formato yyyy-MM." : "El periodo debe tener el formato yyyy-MM.");
        _service.Verify(s => s.ObtenerModelosMasReservadosAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _service.Verify(s => s.ObtenerPolizasMasContratadasAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _service.Verify(s => s.ObtenerCategoriasMasAlquiladasPorMesAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(1)]
    [TestCase(100)]
    public async Task ObtenerModelosMasReservados_LimiteValido_DevuelveDatosDelServicio(int limite) {
        // Arrange
        using var cancelacion = new CancellationTokenSource();
        IReadOnlyList<ModeloMasReservadoDto> datos = [new("2026-12", "Seat", "Leon", 5)];
        _service.Setup(s => s.ObtenerModelosMasReservadosAsync("2026-12", limite, cancelacion.Token)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerModelosMasReservados("2026-12", limite, cancelacion.Token);
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerModelosMasReservadosAsync("2026-12", limite, cancelacion.Token), Times.Once);
    }

    [Test]
    public async Task ObtenerPolizasMasContratadas_PeriodoValido_DevuelveDatosDelServicio() {
        // Arrange
        IReadOnlyList<PolizaMasContratadaDto> datos = [new("2026-12", "Básica", 8)];
        _service.Setup(s => s.ObtenerPolizasMasContratadasAsync("2026-12", 10, default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerPolizasMasContratadas("2026-12");
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerPolizasMasContratadasAsync("2026-12", 10, default), Times.Once);
    }

    [Test]
    public async Task ObtenerCategoriasMasAlquiladas_MesValido_DevuelveDatosDelServicio() {
        // Arrange
        IReadOnlyList<CategoriaMasAlquiladaDto> datos = [new("2026-12", "Suv", 9)];
        _service.Setup(s => s.ObtenerCategoriasMasAlquiladasPorMesAsync("2026-12", 10, default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerCategoriasMasAlquiladas("2026-12");
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerCategoriasMasAlquiladasPorMesAsync("2026-12", 10, default), Times.Once);
    }

    [TestCase("2026-02-29")]
    [TestCase("10/12/2026")]
    [TestCase("")]
    public async Task ConsultasPorFecha_FechaInvalida_Devuelven400SinConsultar(string fecha) {
        // Arrange
        // Act
        var ocupacion = await _controller.ObtenerOcupacionFlota(fecha);
        var eventos = await _controller.ObtenerEventosPorDia(fecha);
        // Assert
        ocupacion.Result.Should().BeOfType<BadRequestObjectResult>().Which.Value.Should().Be("La fecha debe tener el formato yyyy-MM-dd.");
        eventos.Result.Should().BeOfType<BadRequestObjectResult>().Which.Value.Should().Be("La fecha debe tener el formato yyyy-MM-dd.");
        _service.Verify(s => s.ObtenerOcupacionFlotaAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _service.Verify(s => s.ObtenerEventosPorDiaAsync(It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ObtenerOcupacionFlota_FechaValida_DevuelveDatos() {
        // Arrange
        IReadOnlyList<OcupacionFlotaEstadoDto> datos = [new("2026-12-10", "Disponible", 4)];
        _service.Setup(s => s.ObtenerOcupacionFlotaAsync("2026-12-10", default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerOcupacionFlota("2026-12-10");
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerOcupacionFlotaAsync("2026-12-10", default), Times.Once);
    }

    [Test]
    public async Task ObtenerEventosPorDia_FechaValida_ConvierteAFechaYDevuelveDatos() {
        // Arrange
        IReadOnlyList<EventoEstadisticaDto> datos = [];
        var dia = new DateOnly(2026, 12, 10);
        _service.Setup(s => s.ObtenerEventosPorDiaAsync(dia, default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerEventosPorDia("2026-12-10");
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerEventosPorDiaAsync(dia, default), Times.Once);
    }

    [Test]
    public async Task ObtenerEventosPorReserva_IdValido_DevuelveDatos() {
        // Arrange
        var id = Guid.NewGuid();
        IReadOnlyList<EventoEstadisticaDto> datos = [];
        _service.Setup(s => s.ObtenerEventosPorReservaAsync(id, default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerEventosPorReserva(id);
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerEventosPorReservaAsync(id, default), Times.Once);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task ObtenerEventosPorVehiculo_IdVacio_Devuelve400SinConsultar(string? id) {
        // Arrange
        // Act
        var resultado = await _controller.ObtenerEventosPorVehiculo(id!);
        // Assert
        resultado.Result.Should().BeOfType<BadRequestObjectResult>().Which.Value.Should().Be("El identificador del vehículo es obligatorio.");
        _service.Verify(s => s.ObtenerEventosPorVehiculoAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ObtenerEventosPorVehiculo_IdValido_DevuelveDatos() {
        // Arrange
        IReadOnlyList<EventoEstadisticaDto> datos = [];
        _service.Setup(s => s.ObtenerEventosPorVehiculoAsync("veh-1", default)).ReturnsAsync(datos);
        // Act
        var resultado = await _controller.ObtenerEventosPorVehiculo("veh-1");
        // Assert
        resultado.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(datos);
        _service.Verify(s => s.ObtenerEventosPorVehiculoAsync("veh-1", default), Times.Once);
    }

    [Test]
    public async Task ProcesarEstadisticas_SolicitudValida_EjecutaProcesoYDevuelve204() {
        // Arrange
        using var cancelacion = new CancellationTokenSource();
        _service.Setup(s => s.ProcesarEstadisticasAsync(cancelacion.Token)).Returns(Task.CompletedTask);
        // Act
        var resultado = await _controller.ProcesarEstadisticas(cancelacion.Token);
        // Assert
        resultado.Should().BeOfType<NoContentResult>();
        _service.Verify(s => s.ProcesarEstadisticasAsync(cancelacion.Token), Times.Once);
    }
}
