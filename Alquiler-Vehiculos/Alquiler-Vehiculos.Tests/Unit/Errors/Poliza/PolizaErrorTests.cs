using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Poliza;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Errors.Poliza;

[TestFixture]
[Category("Unit")]
public class PolizaErrorTests {
    [Test]
    public void NotFoundPoliza_IdConcreto_IncluyeIdentificadorYCodigoEstable() {
        // Arrange
        var id = Guid.Parse("c5ad71bb-745a-45b2-bfd1-99580d435d26");
        // Act
        var error = PolizaError.NotFoundPoliza(id);
        // Assert
        error.Should().BeOfType<NotFoundError>();
        error.Code.Should().Be("POLIZA_NO_ENCONTRADA");
        error.Message.Should().Contain(id.ToString()).And.Contain("no encontrada");
    }

    [Test]
    public void PolizaInactiva_IdConcreto_DevuelveConflictoConIdentificador() {
        // Arrange
        var id = Guid.Parse("c5ad71bb-745a-45b2-bfd1-99580d435d26");
        // Act
        var error = PolizaError.PolizaInactiva(id);
        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("POLIZA_INACTIVA");
        error.Message.Should().Contain(id.ToString()).And.Contain("desactivada");
    }

    [TestCase(true, "POLIZA_BASICA_PROTEGIDA")]
    [TestCase(false, "BORRADO_POLIZA")]
    public void ReglaDeNegocio_ProteccionOBorrado_DevuelveErrorConCodigoEstable(bool basica, string codigo) {
        // Arrange
        var mensajeEsperado = basica ? "incremento diario debe permanecer en 0 euros" : "baja lógica";
        // Act
        var error = basica ? PolizaError.PolizaBasicaProtegida() : PolizaError.BorradoError();
        // Assert
        error.Should().BeOfType<BusinessRuleError>();
        error.Code.Should().Be(codigo);
        error.Message.Should().Contain(mensajeEsperado);
    }
}
