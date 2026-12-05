using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Validators.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Validators.Valoraciones;

/// <summary>Comprueba la puntuación y el texto al crear una valoración.</summary>
[TestFixture]
[Category("Unit")]
public class CreateValoracionValidatorTests {
    private const string MensajeReserva = "La reserva es obligatoria.";
    private const string MensajePuntuacion = "La puntuación debe estar comprendida entre 1 y 5.";
    private const string MensajeVacio = "El texto no puede estar vacío.";
    private const string MensajeMinimo = "El texto no puede tener menos de 2 caracteres.";
    private const string MensajeMaximo = "El texto no puede tener más de 500 caracteres.";

    private CreateValoracionValidator _validator = null!;

    [SetUp]
    public void SetUp() {
        _validator = new CreateValoracionValidator();
    }

    private static CreateValoracionDto CrearDtoValido() =>
        new(Guid.Parse("22222222-2222-2222-2222-222222222222"), 4, "Muy buen coche");

    [Test]
    public void Validate_DatosValidos_NoDevuelveErrores() {
        // Arrange
        var dto = CrearDtoValido();

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeTrue();
        resultado.Errors.Should().BeEmpty();
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(5)]
    public void Validate_PuntuacionDentroDelRango_EsValida(int puntuacion) {
        // Arrange
        var dto = CrearDtoValido() with { Puntuacion = puntuacion };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeTrue();
    }

    [TestCase(int.MinValue)]
    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(6)]
    [TestCase(int.MaxValue)]
    public void Validate_PuntuacionFueraDelRango_DevuelveError(int puntuacion) {
        // Arrange
        var dto = CrearDtoValido() with { Puntuacion = puntuacion };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle()
            .Which.Should().Match<FluentValidation.Results.ValidationFailure>(e =>
                e.PropertyName == nameof(CreateValoracionDto.Puntuacion) && e.ErrorMessage == MensajePuntuacion);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_TextoSinContenido_DevuelveErrorDeCampoObligatorio(string? texto) {
        // Arrange
        var dto = CrearDtoValido() with { Texto = texto! };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(CreateValoracionDto.Texto) && e.ErrorMessage == MensajeVacio);
        resultado.Errors.Should().HaveCount(1);
    }

    [Test]
    public void Validate_TextoDeUnCaracter_DevuelveErrorDeLongitudMinima() {
        // Arrange
        var dto = CrearDtoValido() with { Texto = "a" };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(CreateValoracionDto.Texto) && e.ErrorMessage == MensajeMinimo);
    }

    [Test]
    public void Validate_TextoDeMasDe500Caracteres_DevuelveErrorDeLongitudMaxima() {
        // Arrange
        var dto = CrearDtoValido() with { Texto = new string('a', 501) };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(CreateValoracionDto.Texto) && e.ErrorMessage == MensajeMaximo);
    }

    [TestCase(1, false)]
    [TestCase(2, true)]
    [TestCase(250, true)]
    [TestCase(500, true)]
    [TestCase(501, false)]
    public void Validate_LongitudDelTexto_RespetaLosLimites(int longitud, bool esperado) {
        // Arrange
        var dto = CrearDtoValido() with { Texto = new string('a', longitud) };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().Be(esperado);
    }

    [Test]
    public void Validate_PuntuacionYTextoInvalidos_DevuelveErroresDeAmbosCampos() {
        // Arrange
        var dto = CrearDtoValido() with { Puntuacion = 0, Texto = "a" };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Select(e => e.PropertyName).Should()
            .BeEquivalentTo(nameof(CreateValoracionDto.Puntuacion), nameof(CreateValoracionDto.Texto));
    }

    [Test]
    public void Validate_ReservaIdVacio_DevuelveErrorDeReservaObligatoria() {
        // Arrange
        var dto = CrearDtoValido() with { ReservaId = Guid.Empty };

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(CreateValoracionDto.ReservaId) && e.ErrorMessage == MensajeReserva);
        resultado.Errors.Should().HaveCount(1);
    }
}
