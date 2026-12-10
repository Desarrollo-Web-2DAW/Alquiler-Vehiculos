using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Reservas;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Errors.Reservas;

/// <summary>
/// Tests unitarios de la factoría de errores de extras: tipo, código y mensaje de cada error.
/// Requisitos cubiertos: RF-24.
/// </summary>
[TestFixture]
[Category("Unit")]
public class ExtraErrorTests {
    private static readonly Guid Id = Guid.Parse("7f3e2a10-5b4c-4d8e-9a61-2c0b8d4e6f19");

    [Test]
    public void NotFoundExtra_IdConcreto_DevuelveNoEncontradoConElId() {
        // Arrange
        // Act
        var error = ExtraError.NotFoundExtra(Id);

        // Assert
        error.Should().BeOfType<NotFoundError>();
        error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
        error.Message.Should().Contain(Id.ToString());
    }

    [Test]
    public void NotFoundExtraNombre_NombreConcreto_DevuelveNoEncontradoConElNombre() {
        // Arrange
        // Act
        var error = ExtraError.NotFoundExtraNombre("Cadenas para nieve");

        // Assert
        error.Should().BeOfType<NotFoundError>();
        error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
        error.Message.Should().Contain("Cadenas para nieve");
    }

    [Test]
    public void ExtraYaExiste_NombreDuplicado_DevuelveConflictoConElNombre() {
        // Arrange
        // Act
        var error = ExtraError.ExtraYaExiste("GPS");

        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("EXTRA_NOMBRE_DUPLICADO");
        error.Message.Should().Contain("GPS");
    }

    [Test]
    public void ExtraYaInactivo_IdConcreto_DevuelveConflictoConElId() {
        // Arrange
        // Act
        var error = ExtraError.ExtraYaInactivo(Id);

        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("EXTRA_YA_INACTIVO");
        error.Message.Should().Contain(Id.ToString());
    }

    [Test]
    public void ExtraTieneReservasReferenciadas_IdConcreto_DevuelveConflictoConElId() {
        // Arrange
        // Act
        var error = ExtraError.ExtraTieneReservasReferenciadas(Id);

        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("EXTRA_TIENE_RESERVAS_REFERENCIADAS");
        error.Message.Should().Contain(Id.ToString());
    }

    [Test]
    public void ExtraYaActivo_IdConcreto_DevuelveConflictoConElId() {
        // Arrange
        // Act
        var error = ExtraError.ExtraYaActivo(Id);

        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("EXTRA_YA_ACTIVO");
        error.Message.Should().Contain(Id.ToString());
    }

    [Test]
    public void ExtraConReservas_IdConcreto_DevuelveConflictoConElId() {
        // Arrange
        // Act
        var error = ExtraError.ExtraConReservas(Id);

        // Assert
        error.Should().BeOfType<ConflictError>();
        error.Code.Should().Be("EXTRA_CON_RESERVAS");
        error.Message.Should().Contain(Id.ToString());
    }

    [Test]
    public void BorradoError_SinDatos_DevuelveReglaDeNegocio() {
        // Arrange
        // Act
        var error = ExtraError.BorradoError();

        // Assert
        error.Should().BeOfType<BusinessRuleError>();
        error.Code.Should().Be("BORRADO_EXTRA");
        error.Message.Should().Contain("borrado");
    }

    [Test]
    public void RestauracionError_SinDatos_DevuelveReglaDeNegocio() {
        // Arrange
        // Act
        var error = ExtraError.RestauracionError();

        // Assert
        error.Should().BeOfType<BusinessRuleError>();
        error.Code.Should().Be("RESTAURACION_EXTRA");
        error.Message.Should().Contain("restauración");
    }
}
