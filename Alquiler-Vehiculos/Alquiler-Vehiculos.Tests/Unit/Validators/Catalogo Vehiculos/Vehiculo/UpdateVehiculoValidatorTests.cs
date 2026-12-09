using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Vehiculo;
using FluentAssertions;
using Microsoft.AspNetCore.Http;

namespace Alquiler_Vehiculos.Tests.Unit.Validators.Catalogo_Vehiculos.Vehiculo;

[TestFixture]
[Category("Unit")]
public class UpdateVehiculoValidatorTests {
    private UpdateVehiculoValidator _validator = null!;

    [SetUp]
    public void SetUp() => _validator = new UpdateVehiculoValidator();

    private static UpdateVehiculoDto CrearDtoValido() => new() {
        Foto = CrearFoto(), Matricula = "1234BCD",
        Marca = "Toyota", Modelo = "Corolla", Acriss = "ILAH",
        Color = "Azul", PrecioBaseDia = 45.50m, Plazas = 5, MaleteroLitros = 361,
        AutonomiaKm = 700, Kilometraje = 12000, FechaUltimaRevision = "2026-11-01",
        Concesionario = 10L
    };

    [Test]
    public void Validate_DtoValido_NoDevuelveErrores() {
        // Arrange
        var dto = CrearDtoValido();

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.Errors.Should().BeEmpty();
    }

    [Test]
    public void Validate_SinFoto_EsValidoPorqueSeConservaLaActual() {
        // Arrange: en la modificación la foto es opcional.
        var dto = CrearDtoValido();
        dto.Foto = null;

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeTrue();
    }

    [Test]
    public void Validate_FotoVacia_DevuelveErrorDeFotoVacia() {
        // Arrange: si se envía una foto, tiene que tener contenido.
        using var contenido = new MemoryStream();
        var dto = CrearDtoValido();
        dto.Foto = new FormFile(contenido, 0, 0, "foto", "coche.jpg");

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.Errors.Should().ContainSingle(e => e.PropertyName == "Foto"
            && e.ErrorMessage == "La foto enviada está vacía.");
    }

    [TestCase("ILA")]
    [TestCase("ILAHX")]
    [TestCase("ilah")]
    public void Validate_AcrissConFormatoIncorrecto_DevuelveUnUnicoErrorDeFormato(string acriss) {
        // Arrange
        var dto = CrearDtoValido();
        dto.Acriss = acriss;

        // Act
        var resultado = _validator.Validate(dto);

        // Assert — CascadeMode.Stop: no se evalúan las letras si el formato ya falla.
        resultado.Errors.Should().ContainSingle(e => e.PropertyName == "Acriss"
            && e.ErrorMessage == "El código ACRISS debe constar exactamente de 4 letras.");
    }

    [TestCase("Matricula", "1234BCD", true)]
    [TestCase("Matricula", "0000ZZZ", true)]
    [TestCase("Matricula", "123BCD", false)]
    [TestCase("Matricula", "12345BCD", false)]
    [TestCase("Matricula", "1234ÑBC", false)]
    [TestCase("Matricula", "1234QBC", false)]
    [TestCase("Matricula", "1234ABC", false)]
    [TestCase("Matricula", "1234bcd", false)]
    [TestCase("Matricula", "1234 BCD", false)]
    [TestCase("Acriss", "ILAH", true)]
    [TestCase("Acriss", "CDMV", true)]
    [TestCase("Acriss", "CDMR", false)] // combustible sin especificar
    [TestCase("Acriss", "CDMN", false)] // combustible sin especificar
    [TestCase("Acriss", "ILAA", false)] // hidrógeno, no contemplado
    [TestCase("Acriss", "ILAB", false)] // hidrógeno, no contemplado
    [TestCase("Acriss", "ilah", false)]
    [TestCase("Acriss", "ILA", false)]
    [TestCase("Acriss", "ILAHH", false)]
    [TestCase("Acriss", "1LAH", false)]
    [TestCase("Acriss", "ZLAH", false)]
    [TestCase("Acriss", "IUAH", false)]
    [TestCase("Acriss", "ILZH", false)]
    [TestCase("Acriss", "ILAU", true)] // U es etanol: se mapea a Gasolina con el mapeo documentado.
    [TestCase("Acriss", "ILAK", false)]
    [TestCase("Color", "Azul", true)]
    [TestCase("Color", "rojo", true)]
    [TestCase("Color", "Verde", true)]
    [TestCase("Color", "Naranja", true)]
    [TestCase("Color", "Amarillo", true)]
    [TestCase("Color", "Blanco", true)]
    [TestCase("Color", "Negro", true)]
    [TestCase("Color", "Fucsia", true)]
    [TestCase("Color", "Inexistente", false)]
    public void Validate_FormatoOEnumeracion_RespetaReglaDelCampo(string campo, string valor, bool valido) {
        // Arrange
        var dto = CrearDtoValido();
        AsignarTexto(dto, campo, valor);

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().Be(valido);
        if (valido) resultado.Errors.Should().BeEmpty();
        else {
            resultado.Errors.Should().NotBeEmpty();
            resultado.Errors.Should().OnlyContain(e => e.PropertyName == campo);
        }
    }

    [TestCase("CDMR", "El código ACRISS debe especificar el combustible del vehículo: R y N (sin especificar) no están permitidos.")]
    [TestCase("CDMN", "El código ACRISS debe especificar el combustible del vehículo: R y N (sin especificar) no están permitidos.")]
    [TestCase("ILAA", "El combustible del código ACRISS no está contemplado en la flota: A y B (hidrógeno) no están permitidos.")]
    [TestCase("ILAB", "El combustible del código ACRISS no está contemplado en la flota: A y B (hidrógeno) no están permitidos.")]
    public void Validate_CombustibleFueraDelEsquema_DevuelveMensajeEspecifico(string acriss, string mensaje) {
        // Arrange
        var dto = CrearDtoValido();
        AsignarTexto(dto, "Acriss", acriss);

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.Errors.Should().ContainSingle(e => e.PropertyName == "Acriss" && e.ErrorMessage == mensaje);
    }

    [TestCase("Matricula", "La matrícula no puede estar vacía.")]
    [TestCase("Marca", "La marca no puede estar vacía.")]
    [TestCase("Modelo", "El modelo no puede estar vacío.")]
    [TestCase("Acriss", "El código ACRISS no puede estar vacío.")]
    [TestCase("Color", "El color no puede estar vacío.")]
    [TestCase("FechaUltimaRevision", "La fecha de la última revisión no puede estar vacía.")]
    public void Validate_CampoObligatorioSinContenido_DevuelveErrorConcreto(string campo, string mensaje) {
        // Arrange
        var dto = CrearDtoValido();

        foreach (var valor in new string?[] { null, "", "   " }) {
            AsignarTexto(dto, campo, valor!);

            // Act
            var resultado = _validator.Validate(dto);

            // Assert
            resultado.IsValid.Should().BeFalse();
            resultado.Errors.Should().Contain(e => e.PropertyName == campo && e.ErrorMessage == mensaje);
            resultado.Errors.Should().OnlyContain(e => e.PropertyName == campo);
        }
    }

    [TestCase("Marca", 1, false)]
    [TestCase("Marca", 2, true)]
    [TestCase("Marca", 100, true)]
    [TestCase("Marca", 101, false)]
    [TestCase("Modelo", 1, false)]
    [TestCase("Modelo", 2, true)]
    [TestCase("Modelo", 100, true)]
    [TestCase("Modelo", 101, false)]
    public void Validate_LongitudDeMarcaOModelo_RespetaLimites(string campo, int longitud, bool valido) {
        // Arrange
        var dto = CrearDtoValido();
        AsignarTexto(dto, campo, new string('a', longitud));
        
        // Ajustamos el artículo y nombre según la propiedad real
        var nombre = campo == "Marca" ? "La marca" : "El modelo";
        var mensaje = longitud < 2 ? $"{nombre} no puede tener menos de 2 caracteres."
            : $"{nombre} no puede tener más de 100 caracteres.";

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().Be(valido);
        if (valido) 
        {
            resultado.Errors.Should().BeEmpty();
        }
        else 
        {
            resultado.Errors.Should().ContainSingle(e => e.PropertyName == campo && e.ErrorMessage == mensaje);
        }
    }

    [TestCase("PrecioBaseDia", -1, false, "El precio base por día debe ser mayor que cero.")]
    [TestCase("PrecioBaseDia", 0, false, "El precio base por día debe ser mayor que cero.")]
    [TestCase("PrecioBaseDia", 1, true, "")]
    [TestCase("Plazas", 1, false, "El número de plazas debe estar entre 2 y 9.")]
    [TestCase("Plazas", 2, true, "")]
    [TestCase("Plazas", 9, true, "")]
    [TestCase("Plazas", 10, false, "El número de plazas debe estar entre 2 y 9.")]
    [TestCase("MaleteroLitros", -1, false, "La capacidad del maletero debe estar entre 0 y 6.000 litros.")]
    [TestCase("MaleteroLitros", 0, true, "")]
    [TestCase("MaleteroLitros", 6000, true, "")]
    [TestCase("MaleteroLitros", 6001, false, "La capacidad del maletero debe estar entre 0 y 6.000 litros.")]
    [TestCase("AutonomiaKm", -1, false, "La autonomía en kilómetros debe ser mayor que cero.")]
    [TestCase("AutonomiaKm", 0, false, "La autonomía en kilómetros debe ser mayor que cero.")]
    [TestCase("AutonomiaKm", 1, true, "")]
    [TestCase("Kilometraje", -1, false, "El kilometraje no puede ser negativo.")]
    [TestCase("Kilometraje", 0, true, "")]
    [TestCase("Kilometraje", 1, true, "")]
    [TestCase("Concesionario", -1, false, "El identificador del concesionario debe ser válido.")]
    [TestCase("Concesionario", 0, false, "El identificador del concesionario debe ser válido.")]
    [TestCase("Concesionario", 1, true, "")]
    public void Validate_CampoNumerico_RespetaLimites(string campo, int valor, bool valido, string mensaje) {
        // Arrange
        var dto = CrearDtoValido();
        switch (campo) {
            case "PrecioBaseDia": dto.PrecioBaseDia = valor; break;
            case "Plazas": dto.Plazas = valor; break;
            case "MaleteroLitros": dto.MaleteroLitros = valor; break;
            case "AutonomiaKm": dto.AutonomiaKm = valor; break;
            case "Kilometraje": dto.Kilometraje = valor; break;
            case "Concesionario": dto.Concesionario = valor; break;
        }

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().Be(valido);
        if (valido) resultado.Errors.Should().BeEmpty();
        else resultado.Errors.Should().ContainSingle(e => e.PropertyName == campo && e.ErrorMessage == mensaje);
    }

    [Test]
    public void Validate_PrecioPositivoMenorQueUno_NoDevuelveErrores() {
        // Arrange
        var dto = CrearDtoValido();
        dto.PrecioBaseDia = 0.01m;

        // Act
        var resultado = _validator.Validate(dto);

        // Assert
        resultado.IsValid.Should().BeTrue();
        resultado.Errors.Should().BeEmpty();
    }

    [Test]
    public void Validate_DtoVacio_DevuelveErroresDeTodosLosCamposObligatorios() {
        // Arrange
        var dto = new UpdateVehiculoDto();

        // Act
        var resultado = _validator.Validate(dto);

        // Assert: la foto no aparece porque en la modificación es opcional.
        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Select(e => e.PropertyName).Distinct().Should().BeEquivalentTo(
            "Matricula", "Marca", "Modelo", "Acriss", "Color", "PrecioBaseDia",
            "Plazas", "AutonomiaKm", "FechaUltimaRevision", "Concesionario");
    }

    private static void AsignarTexto(UpdateVehiculoDto dto, string campo, string valor) {
        switch (campo) {
            case "Matricula": dto.Matricula = valor; break;
            case "Marca": dto.Marca = valor; break;
            case "Modelo": dto.Modelo = valor; break;
            case "Acriss": dto.Acriss = valor; break;
            case "Color": dto.Color = valor; break;
            case "FechaUltimaRevision": dto.FechaUltimaRevision = valor; break;
        }
    }

    private static IFormFile CrearFoto() {
        var contenido = new MemoryStream([1]);
        return new FormFile(contenido, 0, contenido.Length, "foto", "coche.jpg");
    }
}
