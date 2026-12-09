using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Validators.Storage;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

/// <summary>
/// Tests unitarios de <see cref="FotoService"/>. El validador de ficheros es real; el repositorio,
/// el almacenamiento y el logger se simulan para forzar cada rama y comprobar qué se registra.
/// </summary>
[TestFixture]
[Category("Unit")]
public class FotoServiceTests {
    private const string Nombre = "20260101000000_abcd1234.jpg";
    private const string Ruta = "/uploads/vehiculos/" + Nombre;

    private Mock<IFotoRepositoryRefactor> _repository = null!;
    private Mock<IStorageService> _storage = null!;
    private Mock<ILogger<FotoService>> _logger = null!;
    private FotoService _service = null!;

    [SetUp]
    public void SetUp() {
        _repository = new Mock<IFotoRepositoryRefactor>();
        _storage = new Mock<IStorageService>();
        _storage.Setup(s => s.GetFileName(It.IsAny<string>())).Returns((string ruta) => Path.GetFileName(ruta));
        _storage.Setup(s => s.SaveFileAsync(It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<string, DomainError>(Ruta));
        _storage.Setup(s => s.DeleteFileAsync(It.IsAny<string?>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));
        _logger = new Mock<ILogger<FotoService>>();
        var settings = Options.Create(new StorageSettings {
            MaxFileSize = 1024,
            AllowedExtensions = [".jpg"],
            AllowedContentTypes = ["image/jpeg"]
        });
        _service = new FotoService(new FileValidator(settings), _repository.Object, _storage.Object, _logger.Object);
    }

    private static IFormFile CrearArchivo(string nombre = "Coche.JPG", string tipo = "image/jpeg") {
        var contenido = new MemoryStream([1, 2, 3]);
        return new FormFile(contenido, 0, contenido.Length, "archivo", nombre) {
            Headers = new HeaderDictionary(), ContentType = tipo
        };
    }

    private static FotoCreateDto Dto(IFormFile? archivo = null, string carpeta = "vehiculos") =>
        new(archivo ?? CrearArchivo(), carpeta);

    private static Foto CrearFoto(bool activa = true, DateTime? borrada = null) => new() {
        Nombre = Nombre, Ruta = Ruta, Extension = ".jpg", Tamano = 3, Activo = activa, DeletedAt = borrada
    };

    /// <summary>Comprueba cuántas veces se registró un mensaje que contiene <paramref name="texto"/> con el nivel indicado.</summary>
    private void VerificarLog(LogLevel nivel, string texto, Times veces) =>
        _logger.Verify(l => l.Log(
            nivel,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((estado, _) => estado.ToString()!.Contains(texto)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), veces);

    // ───────────────────────────── Create ─────────────────────────────

    [Test]
    public async Task Create_SinArchivo_Devuelve400EnElCampoArchivoSinEscribir() {
        // Act
        var resultado = await _service.Create(new FotoCreateDto(null!, "vehiculos"));

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors.Should().ContainKey("archivo")
            .WhoseValue.Should().Contain("Debe proporcionar una imagen con contenido.");
        _storage.Verify(s => s.SaveFileAsync(It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<Foto>()), Times.Never);
        VerificarLog(LogLevel.Information, "no se ha enviado ningún archivo", Times.Once());
    }

    [TestCase("coche.pdf", "application/pdf")]
    [TestCase("coche.jpg", "application/pdf")]
    public async Task Create_ArchivoNoValido_Devuelve400SinEscribirNiPersistir(string nombre, string tipo) {
        // Act
        var resultado = await _service.Create(Dto(CrearArchivo(nombre, tipo)));

        // Assert: todos los errores del fichero se agrupan bajo «archivo».
        var errores = resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors;
        errores.Keys.Should().Equal("archivo");
        errores["archivo"].Should().Contain("El tipo de contenido no está permitido.");
        _storage.Verify(s => s.SaveFileAsync(It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<Foto>()), Times.Never);
        VerificarLog(LogLevel.Information, $"Archivo {nombre} rechazado", Times.Once());
    }

    [Test]
    public async Task Create_ArchivoVacio_Devuelve400EnElCampoArchivo() {
        // Arrange
        var vacio = new FormFile(new MemoryStream(), 0, 0, "archivo", "coche.jpg") {
            Headers = new HeaderDictionary(), ContentType = "image/jpeg"
        };

        // Act
        var resultado = await _service.Create(Dto(vacio));

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.ValidationErrors["archivo"].Should().Contain("Debe proporcionar una imagen con contenido.");
    }

    [Test]
    public async Task Create_FallaElGuardadoEnDisco_DevuelveElErrorDelStorageSinPersistir() {
        // Arrange
        _storage.Setup(s => s.SaveFileAsync(It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<string, DomainError>(StorageError.ErrorGuardando()));

        // Act
        var resultado = await _service.Create(Dto());

        // Assert
        resultado.Error.Should().Be(StorageError.ErrorGuardando());
        _repository.Verify(r => r.Create(It.IsAny<Foto>()), Times.Never);
        _storage.Verify(s => s.DeleteFileAsync(It.IsAny<string?>()), Times.Never);
    }

    [Test]
    public async Task Create_TodoCorrecto_GuardaEnLaCarpetaDelDtoYPersisteLosMetadatos() {
        // Arrange
        var archivo = CrearArchivo();
        _repository.Setup(r => r.Create(It.IsAny<Foto>())).ReturnsAsync((Foto f) => f);
        var antes = DateTime.UtcNow;

        // Act
        var resultado = await _service.Create(Dto(archivo, "marcas"));

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _storage.Verify(s => s.SaveFileAsync(archivo, "marcas", It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.Create(It.Is<Foto>(f =>
            f.Nombre == Nombre
            && f.Ruta == Ruta
            && f.Extension == ".jpg"
            && f.Tamano == 3
            && f.Activo
            && f.DeletedAt == null
            && f.CreatedAt >= antes)), Times.Once);
        _storage.Verify(s => s.DeleteFileAsync(It.IsAny<string?>()), Times.Never);
        VerificarLog(LogLevel.Information, $"Foto {Nombre} creada", Times.Once());
    }

    [Test]
    public async Task Create_LaExtensionSeGuardaEnMinusculasAunqueElFicheroVengaEnMayusculas() {
        // Arrange: el nombre generado conserva la extensión del original.
        _storage.Setup(s => s.SaveFileAsync(It.IsAny<IFormFile>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<string, DomainError>("/uploads/vehiculos/foto.JPG"));
        _repository.Setup(r => r.Create(It.IsAny<Foto>())).ReturnsAsync((Foto f) => f);

        // Act
        var resultado = await _service.Create(Dto());

        // Assert
        resultado.Value.Extension.Should().Be(".jpg");
    }

    [Test]
    public async Task Create_FallaElRegistroEnBd_BorraElFicheroYDevuelveNoSePudoCrear() {
        // Arrange
        var excepcion = new InvalidOperationException("BD caída");
        _repository.Setup(r => r.Create(It.IsAny<Foto>())).ThrowsAsync(excepcion);

        // Act
        var resultado = await _service.Create(Dto());

        // Assert: el fichero estaba guardado; se borra para no dejarlo sin registro.
        resultado.Error.Should().Be(FotoError.NosePudoCrear(Nombre));
        _storage.Verify(s => s.DeleteFileAsync(Ruta), Times.Once);
        _logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), excepcion,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        VerificarLog(LogLevel.Error, "huérfano", Times.Never());
    }

    [Test]
    public async Task Create_FallaElRegistroYTambienElBorradoDelFichero_RegistraElFicheroHuerfano() {
        // Arrange
        _repository.Setup(r => r.Create(It.IsAny<Foto>())).ThrowsAsync(new InvalidOperationException("BD caída"));
        _storage.Setup(s => s.DeleteFileAsync(Ruta))
            .ReturnsAsync(Result.Failure<bool, DomainError>(StorageError.ErrorEliminando()));

        // Act
        var resultado = await _service.Create(Dto());

        // Assert: el error al cliente sigue siendo el de registro; el huérfano queda en el log.
        resultado.Error.Should().Be(FotoError.NosePudoCrear(Nombre));
        VerificarLog(LogLevel.Error, "huérfano", Times.Once());
    }

    // ───────────────────────────── Consultas ─────────────────────────────

    [Test]
    public async Task GetById_FotoActiva_LaDevuelve() {
        // Arrange
        var foto = CrearFoto();
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(foto);

        // Act
        var resultado = await _service.GetById(Nombre);

        // Assert
        resultado.Value.Should().BeSameAs(foto);
    }

    [TestCase("inexistente")]
    [TestCase("inactiva")]
    [TestCase("conFechaDeBaja")]
    public async Task GetById_FotoInexistenteODadaDeBaja_Devuelve404(string caso) {
        // Arrange: el público no distingue entre una foto que no existe y una dada de baja.
        var foto = caso switch {
            "inactiva" => CrearFoto(activa: false),
            "conFechaDeBaja" => CrearFoto(borrada: DateTime.UtcNow),
            _ => null
        };
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(foto);

        // Act
        var resultado = await _service.GetById(Nombre);

        // Assert
        resultado.Error.Should().Be(FotoError.FotoNotFound(Nombre));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetHistoricoById_FotoActivaODadaDeBaja_LaDevuelve(bool activa) {
        // Arrange
        var foto = CrearFoto(activa, activa ? null : DateTime.UtcNow);
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(foto);

        // Act
        var resultado = await _service.GetHistoricoById(Nombre);

        // Assert
        resultado.Value.Should().BeSameAs(foto);
    }

    [Test]
    public async Task GetHistoricoById_FotoInexistente_Devuelve404() {
        // Arrange
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync((Foto?)null);

        // Act
        var resultado = await _service.GetHistoricoById(Nombre);

        // Assert
        resultado.Error.Should().Be(FotoError.FotoNotFound(Nombre));
    }

    [Test]
    public async Task GetAll_SoloDevuelveLasFotosActivas() {
        // Arrange
        var activa = CrearFoto() with { Nombre = "activa.jpg" };
        IEnumerable<Foto> fotos = [
            activa,
            CrearFoto(activa: false) with { Nombre = "inactiva.jpg" },
            CrearFoto(borrada: DateTime.UtcNow) with { Nombre = "con-fecha-de-baja.jpg" }
        ];
        _repository.Setup(r => r.GetAll()).ReturnsAsync(fotos);

        // Act
        var resultado = await _service.GetAll();

        // Assert
        resultado.Should().ContainSingle().Which.Should().BeSameAs(activa);
    }

    [Test]
    public async Task GetAll_SinFotos_DevuelveColeccionVacia() {
        // Arrange
        _repository.Setup(r => r.GetAll()).ReturnsAsync([]);

        // Act + Assert
        (await _service.GetAll()).Should().BeEmpty();
    }

    // ───────────────────────────── SoftDelete / Restore ─────────────────────────────

    [Test]
    public async Task SoftDelete_FotoExistente_DevuelveTrueYConservaElFichero() {
        // Arrange
        _repository.Setup(r => r.SoftDelete(Nombre)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDelete(Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        _storage.Verify(s => s.DeleteFileAsync(It.IsAny<string?>()), Times.Never);
        VerificarLog(LogLevel.Information, "dada de baja", Times.Once());
    }

    [Test]
    public async Task SoftDelete_FotoUsadaPorUnVehiculo_Devuelve409SinDarlaDeBaja() {
        // Arrange
        _repository.Setup(r => r.IsReferencedByVehicle(Nombre)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDelete(Nombre);

        // Assert
        resultado.Error.Should().Be(FotoError.FotoReferenciada(Nombre));
        _repository.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
        VerificarLog(LogLevel.Warning, "la usa un vehículo", Times.Once());
    }

    [Test]
    public async Task SoftDelete_FotoInexistente_Devuelve404() {
        // Arrange
        _repository.Setup(r => r.SoftDelete(Nombre)).ReturnsAsync(false);

        // Act
        var resultado = await _service.SoftDelete(Nombre);

        // Assert
        resultado.Error.Should().Be(FotoError.FotoNotFound(Nombre));
        VerificarLog(LogLevel.Warning, "no existe", Times.Once());
    }

    [Test]
    public async Task Restore_FotoExistente_DevuelveLaFotoRestaurada() {
        // Arrange
        var foto = CrearFoto();
        _repository.Setup(r => r.Restore(Nombre)).ReturnsAsync(foto);

        // Act
        var resultado = await _service.Restore(Nombre);

        // Assert
        resultado.Value.Should().BeSameAs(foto);
        VerificarLog(LogLevel.Information, "restaurada", Times.Once());
    }

    [Test]
    public async Task Restore_FotoInexistente_Devuelve404() {
        // Arrange
        _repository.Setup(r => r.Restore(Nombre)).ReturnsAsync((Foto?)null);

        // Act
        var resultado = await _service.Restore(Nombre);

        // Assert
        resultado.Error.Should().Be(FotoError.FotoNotFound(Nombre));
        VerificarLog(LogLevel.Warning, "no existe", Times.Once());
    }

    // ───────────────────────────── Compensacion ─────────────────────────────

    [Test]
    public async Task Compensacion_FotoInexistente_EsIdempotenteYNoTocaNada() {
        // Arrange
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync((Foto?)null);

        // Act
        var resultado = await _service.Compensacion(Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        _repository.Verify(r => r.HardDelete(It.IsAny<string>()), Times.Never);
        _storage.Verify(s => s.DeleteFileAsync(It.IsAny<string?>()), Times.Never);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Compensacion_FotoExistente_BorraPrimeroElRegistroYDespuesElFichero(bool activa) {
        // Arrange: también se aplica a fotos ya dadas de baja (la foto antigua de un Update).
        var orden = new List<string>();
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(CrearFoto(activa));
        _repository.Setup(r => r.HardDelete(Nombre)).ReturnsAsync(true).Callback(() => orden.Add("registro"));
        _storage.Setup(s => s.DeleteFileAsync(Ruta))
            .ReturnsAsync(Result.Success<bool, DomainError>(true)).Callback(() => orden.Add("fichero"));

        // Act
        var resultado = await _service.Compensacion(Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        orden.Should().Equal("registro", "fichero");
        VerificarLog(LogLevel.Information, "borrada físicamente", Times.Once());
    }

    [Test]
    public async Task Compensacion_ElRegistroYaNoExistia_BorraIgualmenteElFichero() {
        // Arrange: otra petición borró el registro entre la lectura y el borrado.
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.HardDelete(Nombre)).ReturnsAsync(false);

        // Act
        var resultado = await _service.Compensacion(Nombre);

        // Assert
        resultado.Value.Should().BeTrue();
        _storage.Verify(s => s.DeleteFileAsync(Ruta), Times.Once);
        VerificarLog(LogLevel.Warning, "No se pudo borrar el registro", Times.Once());
    }

    [Test]
    public async Task Compensacion_FallaElBorradoDelFichero_DevuelveElErrorYRegistraElHuerfano() {
        // Arrange
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.HardDelete(Nombre)).ReturnsAsync(true);
        _storage.Setup(s => s.DeleteFileAsync(Ruta))
            .ReturnsAsync(Result.Failure<bool, DomainError>(StorageError.ErrorEliminando()));

        // Act
        var resultado = await _service.Compensacion(Nombre);

        // Assert
        resultado.Error.Should().Be(StorageError.ErrorEliminando());
        VerificarLog(LogLevel.Error, "huérfano", Times.Once());
        VerificarLog(LogLevel.Information, "borrada físicamente", Times.Never());
    }

    [Test]
    public async Task Compensacion_ElBorradoDelRegistroLanza_PropagaLaExcepcionSinBorrarElFichero() {
        // Arrange: p. ej. violación de la FK si la foto sigue referenciada por un vehículo.
        _repository.Setup(r => r.GetById(Nombre)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.HardDelete(Nombre)).ThrowsAsync(new InvalidOperationException("FK violada"));

        // Act
        var accion = () => _service.Compensacion(Nombre);

        // Assert: el fichero se conserva porque el registro sigue apuntando a él.
        await accion.Should().ThrowAsync<InvalidOperationException>();
        _storage.Verify(s => s.DeleteFileAsync(It.IsAny<string?>()), Times.Never);
    }
}
