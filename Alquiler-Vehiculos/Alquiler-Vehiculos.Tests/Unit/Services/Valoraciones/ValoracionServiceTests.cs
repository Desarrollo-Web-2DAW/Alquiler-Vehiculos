using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Valoraciones;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using Alquiler_Vehiculos.Services.Valoraciones;
using Alquiler_Vehiculos.Validators.Valoraciones;
using FluentAssertions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Valoraciones;

/// <summary>
/// Tests unitarios de <see cref="ValoracionService"/> con los repositorios simulados (Moq)
/// y los validadores reales. Recorren todas las ramas de cada operación: validación,
/// existencia de reserva/valoración, propiedad del cliente, estado de la reserva,
/// reserva ya valorada y fallos del repositorio.
/// </summary>
[TestFixture]
[Category("Unit")]
public class ValoracionServiceTests {
    private const string VehiculoId = "VEH00000001";
    private static readonly Guid ClienteId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtroClienteId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid ReservaId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ValoracionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTime FechaOriginal = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

    private Mock<IValoracionesRepository> _repo = null!;
    private Mock<IReservaRepository> _reservaRepo = null!;
    private ValoracionService _service = null!;

    [SetUp]
    public void SetUp() {
        _repo = new Mock<IValoracionesRepository>();
        _reservaRepo = new Mock<IReservaRepository>();
        _service = new ValoracionService(
            _repo.Object,
            _reservaRepo.Object,
            new CreateValoracionValidator(),
            new UpdateValoracionValidator());
    }

    private static Reserva CrearReserva(Guid? clienteId = null, EstadoReserva estado = EstadoReserva.Finalizada) => new() {
        Id = ReservaId,
        ClienteId = clienteId ?? ClienteId,
        VehiculoId = VehiculoId,
        Estado = estado
    };

    private static Valoracion CrearValoracion(Guid? clienteId = null) => new() {
        Id = ValoracionId,
        ReservaId = ReservaId,
        VehiculoId = VehiculoId,
        ClienteId = clienteId ?? ClienteId,
        Puntuacion = 3,
        Texto = "Normal",
        Fecha = FechaOriginal,
        CreatedAt = FechaOriginal
    };

    private void ConfigurarReserva(Reserva? reserva) =>
        _reservaRepo.Setup(r => r.FindByIdAsync(ReservaId, It.IsAny<bool>())).ReturnsAsync(reserva);

    private void VerificarSinEscrituras() {
        _repo.Verify(r => r.Create(It.IsAny<Valoracion>()), Times.Never);
        _repo.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Valoracion>()), Times.Never);
        _repo.Verify(r => r.Delete(It.IsAny<Guid>()), Times.Never);
    }

    // =============================================================== Create

    [Test]
    public async Task Create_DatosValidosYReservaFinalizadaDelCliente_CreaYDevuelveLaValoracion() {
        // Arrange
        ConfigurarReserva(CrearReserva());
        _repo.Setup(r => r.ExistsByReservaId(ReservaId)).ReturnsAsync(false);
        Valoracion? enviada = null;
        _repo.Setup(r => r.Create(It.IsAny<Valoracion>()))
            .Callback<Valoracion>(v => enviada = v)
            .ReturnsAsync((Valoracion v) => v);

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 5, "Excelente"), ClienteId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        enviada.Should().NotBeNull();
        enviada!.Should().BeEquivalentTo(new {
            ReservaId, ClienteId, VehiculoId, Puntuacion = 5, Texto = "Excelente", UpdatedAt = (DateTime?)null
        });
        resultado.Value.Should().Be(new ValoracionDto(enviada.Id, 5, "Excelente", enviada.Fecha));
        _repo.Verify(r => r.Create(It.IsAny<Valoracion>()), Times.Once);
    }

    [Test]
    public async Task Create_VehiculoDeLaValoracion_SeTomaDeLaReservaYNoDelCliente() {
        // Arrange
        var reserva = CrearReserva();
        reserva.VehiculoId = "VEH-OTRO-01";
        ConfigurarReserva(reserva);
        _repo.Setup(r => r.ExistsByReservaId(ReservaId)).ReturnsAsync(false);
        _repo.Setup(r => r.Create(It.IsAny<Valoracion>())).ReturnsAsync((Valoracion v) => v);

        // Act
        await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        _repo.Verify(r => r.Create(It.Is<Valoracion>(v => v.VehiculoId == "VEH-OTRO-01")), Times.Once);
    }

    [TestCase(0, "Texto válido", "Puntuacion")]
    [TestCase(6, "Texto válido", "Puntuacion")]
    [TestCase(3, "", "Texto")]
    [TestCase(3, "a", "Texto")]
    public async Task Create_DatosInvalidos_DevuelveValidationErrorSinTocarRepositorios(
        int puntuacion, string texto, string campo) {
        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, puntuacion, texto), ClienteId);

        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors.Should().ContainKey(campo);
        _reservaRepo.Verify(r => r.FindByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>()), Times.Never);
        _repo.Verify(r => r.ExistsByReservaId(It.IsAny<Guid>()), Times.Never);
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Create_TextoDeMasDe500Caracteres_DevuelveValidationError() {
        // Act
        var resultado = await _service.Create(
            new CreateValoracionDto(ReservaId, 3, new string('a', 501)), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors.Should().ContainKey("Texto");
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Create_ReservaIdVacio_DevuelveValidationError() {
        // Act
        var resultado = await _service.Create(new CreateValoracionDto(Guid.Empty, 3, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors.Should().ContainKey("ReservaId");
        _reservaRepo.Verify(r => r.FindByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>()), Times.Never);
    }

    [Test]
    public async Task Create_ReservaInexistente_DevuelveNotFound() {
        // Arrange
        ConfigurarReserva(null);

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<NotFoundError>()
            .Which.Code.Should().Be("RESERVA_NOT_FOUND");
        _repo.Verify(r => r.ExistsByReservaId(It.IsAny<Guid>()), Times.Never);
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Create_ReservaDeOtroCliente_DevuelveForbidden() {
        // Arrange
        ConfigurarReserva(CrearReserva(clienteId: OtroClienteId));

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ForbiddenError>()
            .Which.Code.Should().Be("VALORACION_FORBIDDEN");
        _repo.Verify(r => r.ExistsByReservaId(It.IsAny<Guid>()), Times.Never);
        VerificarSinEscrituras();
    }

    [TestCase(EstadoReserva.Pendiente)]
    [TestCase(EstadoReserva.Confirmada)]
    [TestCase(EstadoReserva.EnCurso)]
    [TestCase(EstadoReserva.Caducada)]
    [TestCase(EstadoReserva.Cancelada)]
    [TestCase(EstadoReserva.NoPresentado)]
    public async Task Create_ReservaNoFinalizada_DevuelveConflict(EstadoReserva estado) {
        // Arrange
        ConfigurarReserva(CrearReserva(estado: estado));

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be("RESERVA_NO_FINALIZADA");
        _repo.Verify(r => r.ExistsByReservaId(It.IsAny<Guid>()), Times.Never);
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Create_ReservaDeOtroClienteYNoFinalizada_PrevaleceElForbidden() {
        // Arrange
        ConfigurarReserva(CrearReserva(clienteId: OtroClienteId, estado: EstadoReserva.Pendiente));

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ForbiddenError>();
    }

    [Test]
    public async Task Create_ReservaYaValorada_DevuelveConflictSinCrear() {
        // Arrange
        ConfigurarReserva(CrearReserva());
        _repo.Setup(r => r.ExistsByReservaId(ReservaId)).ReturnsAsync(true);

        // Act
        var resultado = await _service.Create(new CreateValoracionDto(ReservaId, 4, "Bien"), ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be("RESERVA_YA_VALORADA");
        VerificarSinEscrituras();
    }

    // =============================================================== Update

    [Test]
    public async Task Update_DatosValidosYValoracionDelCliente_ActualizaYDevuelveElDtoDelRepositorio() {
        // Arrange
        var existente = CrearValoracion();
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(existente);
        Valoracion? enviada = null;
        var devueltaPorRepo = existente with { Puntuacion = 5, Texto = "Genial", UpdatedAt = DateTime.UtcNow };
        _repo.Setup(r => r.Update(ValoracionId, It.IsAny<Valoracion>()))
            .Callback<Guid, Valoracion>((_, v) => enviada = v)
            .ReturnsAsync(devueltaPorRepo);
        var antes = DateTime.UtcNow;

        // Act
        var resultado = await _service.Update(new UpdateValoracionDto(5, "Genial"), ValoracionId, ClienteId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().Be(new ValoracionDto(ValoracionId, 5, "Genial", devueltaPorRepo.Fecha));

        enviada.Should().NotBeNull();
        enviada!.Should().BeEquivalentTo(new {
            Id = ValoracionId, ReservaId, ClienteId, VehiculoId,
            Puntuacion = 5, Texto = "Genial", CreatedAt = FechaOriginal
        });
        enviada.Fecha.Should().BeOnOrAfter(antes);
        _repo.Verify(r => r.Update(ValoracionId, It.IsAny<Valoracion>()), Times.Once);
    }

    [Test]
    public async Task Update_NoModificaLaValoracionOriginalRecibidaDelRepositorio() {
        // Arrange
        var existente = CrearValoracion();
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(existente);
        _repo.Setup(r => r.Update(ValoracionId, It.IsAny<Valoracion>()))
            .ReturnsAsync((Guid _, Valoracion v) => v);

        // Act
        await _service.Update(new UpdateValoracionDto(5, "Genial"), ValoracionId, ClienteId);

        // Assert
        existente.Puntuacion.Should().Be(3);
        existente.Texto.Should().Be("Normal");
        existente.Fecha.Should().Be(FechaOriginal);
    }

    [TestCase(0, "Texto válido", "Puntuacion")]
    [TestCase(6, "Texto válido", "Puntuacion")]
    [TestCase(3, "", "Texto")]
    [TestCase(3, "a", "Texto")]
    public async Task Update_DatosInvalidos_DevuelveValidationErrorSinTocarRepositorio(
        int puntuacion, string texto, string campo) {
        // Act
        var resultado = await _service.Update(new UpdateValoracionDto(puntuacion, texto), ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors.Should().ContainKey(campo);
        _repo.Verify(r => r.GetById(It.IsAny<Guid>()), Times.Never);
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Update_ValoracionInexistente_DevuelveNotFound() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync((Valoracion?)null);

        // Act
        var resultado = await _service.Update(new UpdateValoracionDto(4, "Bien"), ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<NotFoundError>()
            .Which.Code.Should().Be("VALORACION_NOT_FOUND");
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Update_ValoracionDeOtroCliente_DevuelveForbidden() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(CrearValoracion(clienteId: OtroClienteId));

        // Act
        var resultado = await _service.Update(new UpdateValoracionDto(4, "Bien"), ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ForbiddenError>()
            .Which.Code.Should().Be("VALORACION_FORBIDDEN");
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Update_RepositorioDevuelveNull_DevuelveNotFound() {
        // Arrange: la valoración desaparece entre la lectura y la escritura.
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(CrearValoracion());
        _repo.Setup(r => r.Update(ValoracionId, It.IsAny<Valoracion>())).ReturnsAsync((Valoracion?)null);

        // Act
        var resultado = await _service.Update(new UpdateValoracionDto(4, "Bien"), ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<NotFoundError>()
            .Which.Code.Should().Be("VALORACION_NOT_FOUND");
    }

    // =============================================================== Delete

    [Test]
    public async Task Delete_ValoracionDelCliente_DevuelveTrue() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(CrearValoracion());
        _repo.Setup(r => r.Delete(ValoracionId)).ReturnsAsync(true);

        // Act
        var resultado = await _service.Delete(ValoracionId, ClienteId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeTrue();
        _repo.Verify(r => r.Delete(ValoracionId), Times.Once);
    }

    [Test]
    public async Task Delete_ValoracionInexistente_DevuelveNotFound() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync((Valoracion?)null);

        // Act
        var resultado = await _service.Delete(ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<NotFoundError>()
            .Which.Code.Should().Be("VALORACION_NOT_FOUND");
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Delete_ValoracionDeOtroCliente_DevuelveForbiddenSinBorrar() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(CrearValoracion(clienteId: OtroClienteId));

        // Act
        var resultado = await _service.Delete(ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<ForbiddenError>()
            .Which.Code.Should().Be("VALORACION_FORBIDDEN");
        VerificarSinEscrituras();
    }

    [Test]
    public async Task Delete_RepositorioNoBorraNada_DevuelveBusinessRuleError() {
        // Arrange
        _repo.Setup(r => r.GetById(ValoracionId)).ReturnsAsync(CrearValoracion());
        _repo.Setup(r => r.Delete(ValoracionId)).ReturnsAsync(false);

        // Act
        var resultado = await _service.Delete(ValoracionId, ClienteId);

        // Assert
        resultado.Error.Should().BeOfType<BusinessRuleError>()
            .Which.Code.Should().Be("VALORACION_DELETE_ERROR");
    }

    // =============================================================== GetByReservaId

    [Test]
    public async Task GetByReservaId_ConValoracion_DevuelveSuDto() {
        // Arrange
        var valoracion = CrearValoracion();
        _repo.Setup(r => r.GetByReservaId(ReservaId)).ReturnsAsync(valoracion);

        // Act
        var resultado = await _service.GetByReservaId(ReservaId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().Be(new ValoracionDto(ValoracionId, 3, "Normal", FechaOriginal));
    }

    [Test]
    public async Task GetByReservaId_SinValoracion_DevuelveNotFoundDeValoracion() {
        // Arrange
        _repo.Setup(r => r.GetByReservaId(ReservaId)).ReturnsAsync((Valoracion?)null);

        // Act
        var resultado = await _service.GetByReservaId(ReservaId);

        // Assert
        resultado.IsFailure.Should().BeTrue();
        var error = resultado.Error.Should().BeOfType<NotFoundError>().Which;
        error.Code.Should().Be("VALORACION_NOT_FOUND");
        error.Message.Should().Contain(ReservaId.ToString());
    }
}
