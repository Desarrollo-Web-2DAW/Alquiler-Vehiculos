using Alquiler_Vehiculos.Models.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Models.Valoraciones;

/// <summary>Pruebas de valores por defecto, asignación, igualdad y copia del record <see cref="Valoracion"/>.</summary>
[TestFixture]
[Category("Unit")]
public class ValoracionModelTests {
    private static readonly DateTime Fecha = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ReservaId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ClienteId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private const string VehiculoId = "000000000000000000000001";

    private static Valoracion CrearValoracion() => new() {
        Id = Id,
        ReservaId = ReservaId,
        VehiculoId = VehiculoId,
        ClienteId = ClienteId,
        Puntuacion = 4,
        Texto = "Muy buen coche",
        Fecha = Fecha,
        CreatedAt = Fecha,
        UpdatedAt = null
    };

    [Test]
    public void Constructor_SinDatos_GeneraIdNoVacio() {
        // Act
        var valoracion = new Valoracion();

        // Assert
        valoracion.Id.Should().NotBe(Guid.Empty);
    }

    [Test]
    public void Constructor_DosInstancias_GeneranIdsDistintos() {
        // Act
        var a = new Valoracion();
        var b = new Valoracion();

        // Assert
        a.Id.Should().NotBe(b.Id);
    }

    [Test]
    public void Constructor_SinDatos_InicializaValoresPorDefecto() {
        // Act
        var valoracion = new Valoracion();

        // Assert
        valoracion.ReservaId.Should().Be(Guid.Empty);
        valoracion.ClienteId.Should().Be(Guid.Empty);
        valoracion.VehiculoId.Should().BeEmpty();
        valoracion.Texto.Should().BeEmpty();
        valoracion.Puntuacion.Should().Be(0);
        valoracion.CreatedAt.Should().Be(default);
        valoracion.UpdatedAt.Should().BeNull();
    }

    [Test]
    public void Constructor_SinDatos_FechaEsLaActualEnUtc() {
        // Arrange
        var antes = DateTime.UtcNow;

        // Act
        var valoracion = new Valoracion();

        // Assert
        valoracion.Fecha.Should().BeOnOrAfter(antes).And.BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        valoracion.Fecha.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Test]
    public void Propiedades_AsignarDatos_ConservaValores() {
        // Act
        var valoracion = CrearValoracion();

        // Assert
        valoracion.Should().BeEquivalentTo(new {
            Id, ReservaId, VehiculoId, ClienteId,
            Puntuacion = 4, Texto = "Muy buen coche",
            Fecha, CreatedAt = Fecha, UpdatedAt = (DateTime?)null
        });
    }

    [Test]
    public void UpdatedAt_AsignarFecha_ConservaValor() {
        // Arrange
        var valoracion = CrearValoracion();

        // Act
        valoracion.UpdatedAt = Fecha.AddDays(1);

        // Assert
        valoracion.UpdatedAt.Should().Be(Fecha.AddDays(1));
    }

    [Test]
    public void Igualdad_ConMismosValores_SonIguales() {
        // Arrange
        var a = CrearValoracion();
        var b = CrearValoracion();

        // Act & Assert
        a.Should().Be(b);
        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Test]
    public void Igualdad_ConDistintaPuntuacion_NoSonIguales() {
        // Arrange
        var a = CrearValoracion();
        var b = CrearValoracion() with { Puntuacion = 1 };

        // Act & Assert
        a.Should().NotBe(b);
        (a != b).Should().BeTrue();
    }

    [Test]
    public void With_ModificarTexto_CreaCopiaSinAlterarOriginal() {
        // Arrange
        var original = CrearValoracion();

        // Act
        var copia = original with { Texto = "Regular" };

        // Assert
        copia.Texto.Should().Be("Regular");
        copia.Id.Should().Be(original.Id);
        original.Texto.Should().Be("Muy buen coche");
        copia.Should().NotBeSameAs(original);
    }
}
