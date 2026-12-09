using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Mappers.Reservas.Extra;
using Alquiler_Vehiculos.Models.Reservas;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Mappers;

/// <summary>
/// Tests unitarios de las conversiones de extra.
/// 
/// </summary>
[Category("Unit")]
public class ExtraMapperTests {
    [TestFixture]
    public class CasosPositivos {
        /// <summary>
        /// Dado un alta de extra, cuando se convierte en modelo,
        /// entonces el modelo lleva el nombre, la descripción y el precio del alta.
        /// </summary>
        [Test]
        public void ToModel_AltaCompleta_CopiaLosDatos() {
            // Arrange
            var dto = new CreateExtraDto("Cadenas de nieve", "Juego de cadenas para ruedas de 15 a 17 pulgadas", 3.75m);

            // Act
            var extra = dto.ToModel();

            // Assert
            extra.Nombre.Should().Be("Cadenas de nieve");
            extra.Descripción.Should().Be("Juego de cadenas para ruedas de 15 a 17 pulgadas");
            extra.PrecioBaseDia.Should().Be(3.75m);
        }

        /// <summary>
        /// Dado un alta de extra, cuando se convierte en modelo,
        /// entonces queda activo, con fecha de creación actual y sin fechas de cambio ni de baja.
        /// </summary>
        [Test]
        public void ToModel_AltaNueva_QuedaActivaYSinFechasDeCambio() {
            // Arrange
            var dto = new CreateExtraDto("Cadenas de nieve", "Juego de cadenas para ruedas de 15 a 17 pulgadas", 3.75m);

            // Act
            var extra = dto.ToModel();

            // Assert
            extra.IsActive.Should().BeTrue();
            extra.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
            extra.UpdatedAt.Should().BeNull();
            extra.DeletedAt.Should().BeNull();
        }

        /// <summary>
        /// Dado un alta sin identificador, cuando se convierte en modelo,
        /// entonces el identificador queda vacío para que lo genere la base de datos.
        /// </summary>
        [Test]
        public void ToModel_SinIdentificador_IdentificadorVacio() {
            // Arrange
            var dto = new CreateExtraDto("Cadenas de nieve", "Juego de cadenas para ruedas de 15 a 17 pulgadas", 3.75m);

            // Act
            var extra = dto.ToModel();

            // Assert
            extra.Id.Should().Be(Guid.Empty);
        }

        /// <summary>
        /// Dado un alta con identificador, cuando se convierte en modelo,
        /// entonces el modelo usa ese identificador.
        /// </summary>
        [Test]
        public void ToModel_ConIdentificador_UsaEseIdentificador() {
            // Arrange
            var id = Guid.NewGuid();
            var dto = new CreateExtraDto("Cadenas de nieve", "Juego de cadenas para ruedas de 15 a 17 pulgadas", 3.75m);

            // Act
            var extra = dto.ToModel(id);

            // Assert
            extra.Id.Should().Be(id);
        }

        /// <summary>
        /// Dado un extra activo, cuando se convierte en DTO,
        /// entonces el DTO lleva los mismos datos.
        /// </summary>
        [Test]
        public void ToDto_ExtraActivo_CopiaTodosLosDatos() {
            // Arrange
            var id = Guid.NewGuid();
            var creado = new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc);
            var extra = new Extra(id, "Conductor adicional", "Segundo conductor autorizado durante el alquiler",
                8.00m, true, creado, null, null);

            // Act
            var dto = extra.ToDto();

            // Assert
            dto.Id.Should().Be(id);
            dto.Nombre.Should().Be("Conductor adicional");
            dto.Descripción.Should().Be("Segundo conductor autorizado durante el alquiler");
            dto.PrecioBaseDia.Should().Be(8.00m);
            dto.IsActive.Should().BeTrue();
            dto.CreatedAt.Should().Be(creado);
            dto.UpdatedAt.Should().BeNull();
            dto.DeletedAt.Should().BeNull();
        }
    }

    [TestFixture]
    public class CasosNegativos {
        /// <summary>
        /// Dado un extra dado de baja, cuando se convierte en DTO,
        /// entonces el DTO indica que está inactivo y conserva sus fechas de cambio y de baja.
        /// </summary>
        [Test]
        public void ToDto_ExtraDadoDeBaja_IndicaLaBajaYSusFechas() {
            // Arrange
            var creado = new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc);
            var modificado = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
            var baja = new DateTime(2026, 12, 1, 18, 15, 0, DateTimeKind.Utc);
            var extra = new Extra(Guid.NewGuid(), "Conductor adicional", "Segundo conductor autorizado durante el alquiler",
                8.00m, false, creado, modificado, baja);

            // Act
            var dto = extra.ToDto();

            // Assert
            dto.IsActive.Should().BeFalse();
            dto.UpdatedAt.Should().Be(modificado);
            dto.DeletedAt.Should().Be(baja);
        }
    }
}
