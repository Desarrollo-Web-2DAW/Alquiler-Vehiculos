using Alquiler_Vehiculos.Dto.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Dto.Valoraciones;

[TestFixture]
[Category("Unit")]
public class CreateValoracionDtoTests {
    private static readonly Guid ReservaId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Test]
    public void Constructor_ConDatos_AsignaPropiedades() {
        // Act
        var dto = new CreateValoracionDto(ReservaId, 5, "Excelente");

        // Assert
        dto.ReservaId.Should().Be(ReservaId);
        dto.Puntuacion.Should().Be(5);
        dto.Texto.Should().Be("Excelente");
    }

    [Test]
    public void Igualdad_ConMismosValores_SonIguales() {
        // Arrange
        var a = new CreateValoracionDto(ReservaId, 5, "Excelente");
        var b = new CreateValoracionDto(ReservaId, 5, "Excelente");

        // Act & Assert
        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Test]
    public void Igualdad_ConDistintaReserva_NoSonIguales() {
        // Arrange
        var a = new CreateValoracionDto(ReservaId, 5, "Excelente");
        var b = new CreateValoracionDto(Guid.NewGuid(), 5, "Excelente");

        // Act & Assert
        a.Should().NotBe(b);
    }

    [Test]
    public void With_ModificarPuntuacion_CreaCopiaSinAlterarOriginal() {
        // Arrange
        var original = new CreateValoracionDto(ReservaId, 5, "Excelente");

        // Act
        var copia = original with { Puntuacion = 3 };

        // Assert
        copia.Puntuacion.Should().Be(3);
        copia.ReservaId.Should().Be(ReservaId);
        original.Puntuacion.Should().Be(5);
    }

    [Test]
    public void Deconstruct_DevuelveLosValoresEnOrden() {
        // Arrange
        var dto = new CreateValoracionDto(ReservaId, 2, "Mejorable");

        // Act
        var (reservaId, puntuacion, texto) = dto;

        // Assert
        (reservaId, puntuacion, texto).Should().Be((ReservaId, 2, "Mejorable"));
    }
}
