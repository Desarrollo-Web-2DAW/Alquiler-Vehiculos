using Alquiler_Vehiculos.Dto.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Dto.Valoraciones;

[TestFixture]
[Category("Unit")]
public class UpdateValoracionDtoTests {
    [Test]
    public void Constructor_ConDatos_AsignaPropiedades() {
        // Act
        var dto = new UpdateValoracionDto(3, "Correcto");

        // Assert
        dto.Puntuacion.Should().Be(3);
        dto.Texto.Should().Be("Correcto");
    }

    [Test]
    public void Igualdad_ConMismosValores_SonIguales() {
        // Arrange
        var a = new UpdateValoracionDto(3, "Correcto");
        var b = new UpdateValoracionDto(3, "Correcto");

        // Act & Assert
        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Test]
    public void Igualdad_ConDistintoTexto_NoSonIguales() {
        // Arrange
        var a = new UpdateValoracionDto(3, "Correcto");
        var b = new UpdateValoracionDto(3, "Otro texto");

        // Act & Assert
        a.Should().NotBe(b);
    }

    [Test]
    public void With_ModificarTexto_CreaCopiaSinAlterarOriginal() {
        // Arrange
        var original = new UpdateValoracionDto(3, "Correcto");

        // Act
        var copia = original with { Texto = "Actualizado" };

        // Assert
        copia.Texto.Should().Be("Actualizado");
        copia.Puntuacion.Should().Be(3);
        original.Texto.Should().Be("Correcto");
    }

    [Test]
    public void Deconstruct_DevuelveLosValoresEnOrden() {
        // Arrange
        var dto = new UpdateValoracionDto(1, "Malo");

        // Act
        var (puntuacion, texto) = dto;

        // Assert
        (puntuacion, texto).Should().Be((1, "Malo"));
    }
}
