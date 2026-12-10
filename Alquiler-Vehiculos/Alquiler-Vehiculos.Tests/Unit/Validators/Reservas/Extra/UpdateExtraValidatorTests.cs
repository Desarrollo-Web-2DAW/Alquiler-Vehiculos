using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Validators.Reservas.Extra;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Validators.Reservas.Extra;

/// <summary>
/// Tests unitarios del validador de modificación de extra.
/// Requisitos cubiertos: RF-24.
/// </summary>
[Category("Unit")]
public class UpdateExtraValidatorTests {
    private static readonly UpdateExtraValidator Validador = new();

    private static UpdateExtraDto DtoValido() {
        return new UpdateExtraDto(
            "Navegador GPS",
            "Navegador con mapas de España y Portugal actualizados",
            4.90m);
    }

    [TestFixture]
    public class CasosPositivos {
        /// <summary>
        /// Dado un extra con todos los datos correctos, cuando se valida,
        /// entonces es válido.
        /// </summary>
        [Test]
        public async Task ValidateAsync_DatosCorrectos_EsValido() {
            // Arrange
            var dto = DtoValido();

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeTrue();
        }

        /// <summary>
        /// Dado un nombre y una descripción en su longitud mínima,
        /// cuando se valida, entonces es válido.
        /// </summary>
        [Test]
        public async Task ValidateAsync_LongitudesMinimas_EsValido() {
            // Arrange
            var dto = DtoValido() with { Nombre = "GP", Descripción = "Ok" };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeTrue();
        }

        /// <summary>
        /// Dado un nombre y una descripción en su longitud máxima,
        /// cuando se valida, entonces es válido.
        /// </summary>
        [Test]
        public async Task ValidateAsync_LongitudesMaximas_EsValido() {
            // Arrange
            var dto = DtoValido() with {
                Nombre = new string('A', 100),
                Descripción = new string('B', 300)
            };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeTrue();
        }

        /// <summary>
        /// Dado el precio más bajo permitido (un céntimo), cuando se valida,
        /// entonces es válido.
        /// </summary>
        [Test]
        public async Task ValidateAsync_PrecioMinimo_EsValido() {
            // Arrange
            var dto = DtoValido() with { PrecioBaseDia = 0.01m };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeTrue();
        }

        /// <summary>
        /// Dado el precio más alto permitido, cuando se valida,
        /// entonces es válido.
        /// </summary>
        [Test]
        public async Task ValidateAsync_PrecioMaximo_EsValido() {
            // Arrange
            var dto = DtoValido() with { PrecioBaseDia = 99999999.99m };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeTrue();
        }
    }

    [TestFixture]
    public class CasosNegativos {
        /// <summary>
        /// Dado un nombre vacío, en blanco o de una letra, cuando se valida,
        /// entonces hay error en el nombre.
        /// </summary>
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("A")]
        public async Task ValidateAsync_NombreIncorrecto_ErrorEnNombre(string nombre) {
            // Arrange
            var dto = DtoValido() with { Nombre = nombre };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("Nombre");
        }

        /// <summary>
        /// Dado un nombre de más de 100 caracteres, cuando se valida,
        /// entonces hay error en el nombre.
        /// </summary>
        [Test]
        public async Task ValidateAsync_NombreDemasiadoLargo_ErrorEnNombre() {
            // Arrange
            var dto = DtoValido() with { Nombre = new string('A', 101) };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("Nombre");
        }

        /// <summary>
        /// Dada una descripción vacía, en blanco o de una letra, cuando se valida,
        /// entonces hay error en la descripción.
        /// </summary>
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("B")]
        public async Task ValidateAsync_DescripcionIncorrecta_ErrorEnDescripcion(string descripcion) {
            // Arrange
            var dto = DtoValido() with { Descripción = descripcion };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("Descripción");
        }

        /// <summary>
        /// Dada una descripción de más de 300 caracteres, cuando se valida,
        /// entonces hay error en la descripción.
        /// </summary>
        [Test]
        public async Task ValidateAsync_DescripcionDemasiadoLarga_ErrorEnDescripcion() {
            // Arrange
            var dto = DtoValido() with { Descripción = new string('B', 301) };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("Descripción");
        }

        /// <summary>
        /// Dado un precio de cero, cuando se valida,
        /// entonces hay error en el precio.
        /// </summary>
        [Test]
        public async Task ValidateAsync_PrecioCero_ErrorEnPrecio() {
            // Arrange
            var dto = DtoValido() with { PrecioBaseDia = 0m };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("PrecioBaseDia");
        }

        /// <summary>
        /// Dado un precio negativo, cuando se valida,
        /// entonces hay error en el precio.
        /// </summary>
        [Test]
        public async Task ValidateAsync_PrecioNegativo_ErrorEnPrecio() {
            // Arrange
            var dto = DtoValido() with { PrecioBaseDia = -5m };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("PrecioBaseDia");
        }

        /// <summary>
        /// Dado un precio por encima del máximo permitido, cuando se valida,
        /// entonces hay error en el precio.
        /// </summary>
        [Test]
        public async Task ValidateAsync_PrecioPorEncimaDelMaximo_ErrorEnPrecio() {
            // Arrange
            var dto = DtoValido() with { PrecioBaseDia = 100000000m };

            // Act
            var resultado = await Validador.ValidateAsync(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.ToDictionary().Should().ContainKey("PrecioBaseDia");
        }
    }
}
