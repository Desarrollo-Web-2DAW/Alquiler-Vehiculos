using Alquiler_Vehiculos.Dto.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Dto.Valoraciones;

[TestFixture]
[Category("Unit")]
public class ValoracionDtoTests {
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Fecha = new(2026, 11, 1, 10, 30, 0, DateTimeKind.Utc);

    [Test]
    public void Constructor_ConDatos_AsignaPropiedades() {
        // Act
        var dto = new ValoracionDto(Id, 4, "Muy bien", Fecha);

        // Assert
        dto.Id.Should().Be(Id);
        dto.Puntuacion.Should().Be(4);
        dto.Texto.Should().Be("Muy bien");
        dto.Fecha.Should().Be(Fecha);
    }

    [Test]
    public void Igualdad_ConMismosValores_SonIguales() {
        // Arrange
        var a = new ValoracionDto(Id, 4, "Muy bien", Fecha);
        var b = new ValoracionDto(Id, 4, "Muy bien", Fecha);

        // Act & Assert
        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Test]
    public void Igualdad_ConDistintaFecha_NoSonIguales() {
        // Arrange
        var a = new ValoracionDto(Id, 4, "Muy bien", Fecha);
        var b = new ValoracionDto(Id, 4, "Muy bien", Fecha.AddDays(1));

        // Act & Assert
        a.Should().NotBe(b);
    }

    [Test]
    public void With_ModificarPuntuacion_CreaCopiaSinAlterarOriginal() {
        // Arrange
        var original = new ValoracionDto(Id, 4, "Muy bien", Fecha);

        // Act
        var copia = original with { Puntuacion = 5 };

        // Assert
        copia.Puntuacion.Should().Be(5);
        copia.Id.Should().Be(Id);
        original.Puntuacion.Should().Be(4);
    }

    [Test]
    public void Deconstruct_DevuelveLosValoresEnOrden() {
        // Arrange
        var dto = new ValoracionDto(Id, 4, "Muy bien", Fecha);

        // Act
        var (id, puntuacion, texto, fecha) = dto;

        // Assert
        (id, puntuacion, texto, fecha).Should().Be((Id, 4, "Muy bien", Fecha));
    }
}
