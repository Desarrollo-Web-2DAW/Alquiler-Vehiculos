using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Mappers.Poliza;
using FluentAssertions;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Unit.Mappers;

[TestFixture]
[Category("Unit")]
public class PolizaMapperTests {
    [TestCase(true)]
    [TestCase(false)]
    public void ToPoliza_Alta_InicializaIdentidadYAuditoria(bool activa) {
        // Arrange
        var dto = new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.25m, Activo = activa };
        var antes = DateTime.UtcNow;
        // Act
        var modelo = dto.ToPoliza();
        var otro = dto.ToPoliza();
        // Assert
        modelo.Id.Should().NotBe(Guid.Empty).And.NotBe(otro.Id);
        modelo.Nombre.Should().Be(dto.Nombre);
        modelo.Descripcion.Should().Be(dto.Descripcion);
        modelo.IncrementoDiario.Should().Be(dto.IncrementoDiario);
        modelo.Activo.Should().Be(activa);
        modelo.EsBasica.Should().BeFalse();
        modelo.IsDeleted.Should().BeFalse();
        modelo.CreatedAt.Should().BeOnOrAfter(antes).And.BeOnOrBefore(DateTime.UtcNow);
        modelo.UpdatedAt.Should().BeNull();
        modelo.DeletedAt.Should().BeNull();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ToPoliza_Cambio_CopiaLosCamposEditables(bool activa) {
        // Arrange
        var dto = new UpdatePolizaDto { Nombre = "Premium", Descripcion = "Todo riesgo", IncrementoDiario = 10.25m, Activo = activa };
        // Act
        var modelo = dto.ToPoliza();
        // Assert
        modelo.Nombre.Should().Be(dto.Nombre);
        modelo.Descripcion.Should().Be(dto.Descripcion);
        modelo.IncrementoDiario.Should().Be(dto.IncrementoDiario);
        modelo.Activo.Should().Be(activa);
        modelo.EsBasica.Should().BeFalse();
        modelo.IsDeleted.Should().BeFalse();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ToDto_Modelo_CopiaTodosLosCamposPublicos(bool activa) {
        // Arrange
        var modelo = new PolizaModel { Nombre = "Premium", Descripcion = "Todo riesgo", IncrementoDiario = 10.25m, Activo = activa };
        // Act
        var dto = modelo.ToDto();
        // Assert
        dto.Should().BeEquivalentTo(new PolizaDto { Id = modelo.Id, Nombre = modelo.Nombre, Descripcion = modelo.Descripcion, IncrementoDiario = modelo.IncrementoDiario, IsActivo = activa });
    }
}
