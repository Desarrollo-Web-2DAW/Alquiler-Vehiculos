using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Alquiler_Vehiculos.Storage.Tests;

/// <summary>
/// <c>FotoService</c> con disco y PostgreSQL reales: comprueba que fichero y registro
/// quedan siempre coherentes (ni ficheros huérfanos ni registros sin fichero).
/// </summary>
public partial class StorageServiceTests {
    private static FormFile ArchivoFoto(byte[] datos, string nombre = "foto.jpg", string tipo = "image/jpeg") =>
        new(new MemoryStream(datos), 0, datos.Length, "archivo", nombre) {
            Headers = new HeaderDictionary(), ContentType = tipo
        };

    [Test]
    public async Task FotoCreate_ArchivoValido_GuardaFicheroYRegistroCoherentes() {
        // Arrange
        var service = CrearFotoService();
        byte[] datos = [1, 2, 3];

        // Act
        var resultado = await service.Create(new FotoCreateDto(ArchivoFoto(datos), "vehiculos"));

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        var foto = resultado.Value;
        File.ReadAllBytes(Path.Combine(Uploads, "vehiculos", foto.Nombre)).Should().Equal(datos);
        await using var lectura = CrearContextoDeLectura();
        var guardada = await lectura.Fotos.SingleAsync();
        guardada.Nombre.Should().Be(foto.Nombre);
        guardada.Ruta.Should().Be($"/uploads/vehiculos/{foto.Nombre}");
        guardada.Tamano.Should().Be(datos.Length);
        guardada.Activo.Should().BeTrue();
    }

    [Test]
    public async Task FotoCreate_ArchivoNoValido_NoEscribeEnDiscoNiEnBd() {
        // Arrange
        var service = CrearFotoService();

        // Act
        var resultado = await service.Create(new FotoCreateDto(ArchivoFoto([1], "foto.pdf", "application/pdf"), "vehiculos"));

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>();
        FicherosEnUploads().Should().BeEmpty();
        await using var lectura = CrearContextoDeLectura();
        (await lectura.Fotos.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task FotoCreate_SinArchivo_Devuelve400SinEscribir() {
        // Arrange
        var service = CrearFotoService();

        // Act
        var resultado = await service.Create(new FotoCreateDto(null!, "vehiculos"));

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("archivo");
        FicherosEnUploads().Should().BeEmpty();
    }

    [Test]
    public async Task FotoCreate_FallaLaInsercionDeMetadatos_EliminaElArchivoFisico() {
        // Arrange
        var repository = new Mock<IFotoRepositoryRefactor>();
        repository.Setup(r => r.Create(It.IsAny<Foto>())).ThrowsAsync(new InvalidOperationException("Fallo controlado"));
        var service = CrearFotoService(repository: repository.Object);

        // Act
        var resultado = await service.Create(new FotoCreateDto(ArchivoFoto([1, 2, 3]), "vehiculos"));

        // Assert
        resultado.Error.Should().BeOfType<InternalError>();
        FicherosEnUploads().Should().BeEmpty();
        repository.Verify(r => r.Create(It.IsAny<Foto>()), Times.Once);
    }

    [Test]
    public async Task FotoCompensacion_FotoCreada_BorraRegistroYFichero() {
        // Arrange
        var service = CrearFotoService();
        var creada = (await service.Create(new FotoCreateDto(ArchivoFoto([1, 2, 3]), "vehiculos"))).Value;

        // Act
        var resultado = await service.Compensacion(creada.Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        FicherosEnUploads().Should().BeEmpty();
        await using var lectura = CrearContextoDeLectura();
        (await lectura.Fotos.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task FotoCompensacion_RegistroYaBorradoPeroFicheroEnDisco_BorraElFichero() {
        // Arrange: queda un fichero sin registro (p. ej. una compensación anterior a medias).
        var service = CrearFotoService();
        var creada = (await service.Create(new FotoCreateDto(ArchivoFoto([1, 2, 3]), "vehiculos"))).Value;
        var repository = new Mock<IFotoRepositoryRefactor>();
        repository.Setup(r => r.GetById(creada.Nombre)).ReturnsAsync(creada);
        repository.Setup(r => r.HardDelete(creada.Nombre)).ReturnsAsync(false);

        // Act
        var resultado = await CrearFotoService(repository: repository.Object).Compensacion(creada.Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        FicherosEnUploads().Should().BeEmpty();
    }

    [Test]
    public async Task FotoSoftDelete_FotoCreada_LaDesactivaYConservaElFichero() {
        // Arrange
        var service = CrearFotoService();
        var creada = (await service.Create(new FotoCreateDto(ArchivoFoto([1, 2, 3]), "vehiculos"))).Value;

        // Act
        var resultado = await service.SoftDelete(creada.Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        FicherosEnUploads().Should().ContainSingle().Which.Should().EndWith(creada.Nombre);
        (await service.GetById(creada.Nombre)).Error.Should().Be(FotoError.FotoNotFound(creada.Nombre));
        (await service.GetHistoricoById(creada.Nombre)).Value.Activo.Should().BeFalse();
    }

    [Test]
    public async Task FotoRestore_FotoDadaDeBaja_LaVuelveAPublicar() {
        // Arrange
        var service = CrearFotoService();
        var creada = (await service.Create(new FotoCreateDto(ArchivoFoto([1, 2, 3]), "vehiculos"))).Value;
        await service.SoftDelete(creada.Nombre);

        // Act
        var resultado = await service.Restore(creada.Nombre);

        // Assert
        resultado.Value.Activo.Should().BeTrue();
        (await service.GetById(creada.Nombre)).IsSuccess.Should().BeTrue();
    }
}
