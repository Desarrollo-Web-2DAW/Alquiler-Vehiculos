using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Mappers.Valoraciones;
using Alquiler_Vehiculos.Models.Valoraciones;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Mappers;

/// <summary>
/// Tests unitarios de <see cref="ValoracionMapper"/>.
/// Cubren la traducción DTO de creación → modelo (incluidos cliente, vehículo y auditoría)
/// y la traducción modelo → DTO de salida.
/// </summary>
[TestFixture]
[Category("Unit")]
public class ValoracionMapperTests
{
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ReservaId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ClienteId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private const string VehiculoId = "000000000000000000000007";
    private static readonly DateTime Fecha = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

    private static CreateValoracionDto CrearDto() => new(ReservaId, 5, "Excelente experiencia");

    private static Valoracion CrearModelo() => new()
    {
        Id = Id,
        ReservaId = ReservaId,
        VehiculoId = VehiculoId,
        ClienteId = ClienteId,
        Puntuacion = 4,
        Texto = "Muy buen coche",
        Fecha = Fecha,
        CreatedAt = Fecha,
        UpdatedAt = Fecha.AddDays(1)
    };

    [Test]
    public void ToModel_ConDtoValido_CopiaLasPropiedadesDeNegocio()
    {
        // Arrange
        var dto = CrearDto();

        // Act
        var modelo = dto.ToModel(ClienteId, VehiculoId);

        // Assert
        modelo.Should().BeEquivalentTo(new
        {
            ReservaId,
            VehiculoId,
            ClienteId,
            Puntuacion = 5,
            Texto = "Excelente experiencia"
        });
    }

    [Test]
    public void ToModel_Siempre_GeneraUnIdNuevo()
    {
        // Arrange
        var dto = CrearDto();

        // Act
        var a = dto.ToModel(ClienteId, VehiculoId);
        var b = dto.ToModel(ClienteId, VehiculoId);

        // Assert
        a.Id.Should().NotBe(Guid.Empty);
        a.Id.Should().NotBe(b.Id);
    }

    [Test]
    public void ToModel_CuandoSeCrea_RegistraLaFechaActualDeCreacionYValoracion()
    {
        // Arrange
        var antes = DateTime.UtcNow;

        // Act
        var modelo = CrearDto().ToModel(ClienteId, VehiculoId);

        // Assert
        modelo.CreatedAt.Should().BeOnOrAfter(antes).And.BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        modelo.Fecha.Should().BeOnOrAfter(antes).And.BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Test]
    public void ToModel_CuandoSeCrea_NoTieneFechaDeModificacion()
    {
        // Act
        var modelo = CrearDto().ToModel(ClienteId, VehiculoId);

        // Assert
        modelo.UpdatedAt.Should().BeNull();
    }

    [Test]
    public void ToModel_UsaClienteYVehiculoRecibidosPorParametro()
    {
        // Arrange
        var otroCliente = Guid.NewGuid();
        const string otroVehiculo = "000000000000000000000099";

        // Act
        var modelo = CrearDto().ToModel(otroCliente, otroVehiculo);

        // Assert
        modelo.ClienteId.Should().Be(otroCliente);
        modelo.VehiculoId.Should().Be(otroVehiculo);
    }

    [Test]
    public void ToDto_ConModelo_DevuelveUnDtoConLosMismosDatos()
    {
        // Arrange
        var modelo = CrearModelo();

        // Act
        var dto = modelo.ToDto();

        // Assert
        dto.Should().Be(new ValoracionDto(Id, 4, "Muy buen coche", Fecha));
    }

    [Test]
    public void ToDto_NoExponeDatosInternos()
    {
        // Act
        var propiedades = typeof(ValoracionDto).GetProperties().Select(p => p.Name);

        // Assert
        propiedades.Should().BeEquivalentTo("Id", "Puntuacion", "Texto", "Fecha");
    }

    [Test]
    public void ToModel_YToDto_IdaYVuelta_ConservaPuntuacionYTexto()
    {
        // Arrange
        var dto = CrearDto();

        // Act
        var modelo = dto.ToModel(ClienteId, VehiculoId);
        var salida = modelo.ToDto();

        // Assert
        salida.Id.Should().Be(modelo.Id);
        salida.Puntuacion.Should().Be(dto.Puntuacion);
        salida.Texto.Should().Be(dto.Texto);
        salida.Fecha.Should().Be(modelo.Fecha);
    }
}
