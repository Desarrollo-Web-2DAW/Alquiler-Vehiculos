using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Validators.Poliza;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Validators.Poliza;

[TestFixture]
[Category("Unit")]
public class PolizaValidatorTests {
    [TestCase(null, "Nombre")]
    [TestCase("", "Nombre")]
    [TestCase("   ", "Nombre")]
    [TestCase("A", "Nombre")]
    [TestCase(null, "Descripcion")]
    [TestCase("", "Descripcion")]
    [TestCase("   ", "Descripcion")]
    public void Validate_TextoInvalido_DevuelveErrorEnAmbosValidadores(string? texto, string campo) {
        // Arrange
        var alta = new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional" };
        if (campo == "Nombre") alta.Nombre = texto!;
        else alta.Descripcion = texto!;
        var cambio = new UpdatePolizaDto { Nombre = alta.Nombre, Descripcion = alta.Descripcion };
        // Act
        var resultados = new[] { new CreatePolizaValidator().Validate(alta), new UpdatePolizaValidator().Validate(cambio) };
        // Assert
        foreach (var resultado in resultados) {
            resultado.IsValid.Should().BeFalse();
            resultado.Errors.Should().OnlyContain(e => e.PropertyName == campo);
        }
    }

    [TestCase(2, 1, 0, true)]
    [TestCase(100, 500, 10, true)]
    [TestCase(101, 500, 0, false)]
    [TestCase(2, 501, 0, false)]
    [TestCase(2, 1, -1, false)]
    public void Validate_LimitesDeLongitudEImporte_RespetaLasReglas(int nombre, int descripcion, int incremento, bool valido) {
        // Arrange
        var alta = new CreatePolizaDto { Nombre = new string('N', nombre), Descripcion = new string('D', descripcion), IncrementoDiario = incremento, Activo = false };
        var cambio = new UpdatePolizaDto { Nombre = alta.Nombre, Descripcion = alta.Descripcion, IncrementoDiario = incremento, Activo = false };
        // Act
        var resultados = new[] { new CreatePolizaValidator().Validate(alta), new UpdatePolizaValidator().Validate(cambio) };
        // Assert
        foreach (var resultado in resultados) {
            resultado.IsValid.Should().Be(valido);
            if (!valido) resultado.Errors.Should().Contain(e => e.PropertyName == (nombre > 100 ? "Nombre" : descripcion > 500 ? "Descripcion" : "IncrementoDiario"));
        }
    }
}
