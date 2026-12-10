using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Services.Storage;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace Alquiler_Vehiculos.Storage.Tests;

/// <summary>
/// Tests de <see cref="StorageService"/> contra el disco real de un contenedor Linux.
/// Cada test trabaja en una raíz temporal propia.
/// </summary>
[TestFixture]
[Category("Integration")]
public partial class StorageServiceTests : StorageTestBase {
    private static FormFile Archivo(Stream contenido, string nombre = "coche.jpg", string tipo = "image/jpeg") =>
        new(contenido, 0, contenido.Length, "file", nombre) {
            Headers = new HeaderDictionary(), ContentType = tipo
        };

    private static void VerificarLog(Mock<ILogger<StorageService>> logger, LogLevel nivel, string texto, Times veces) =>
        logger.Verify(l => l.Log(
            nivel,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((estado, _) => estado.ToString()!.Contains(texto)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), veces);

    // ───────────────────────────── Constructor ─────────────────────────────

    [Test]
    public void Constructor_RaizConfigurada_CreaUploads() {
        // Act
        CrearServicio();

        // Assert
        Directory.Exists(Uploads).Should().BeTrue();
    }

    [Test]
    public void Constructor_UploadsExistente_ConservaArchivos() {
        // Arrange
        Directory.CreateDirectory(Uploads);
        var archivo = Path.Combine(Uploads, "existente.jpg");
        File.WriteAllText(archivo, "conservar");

        // Act
        CrearServicio();

        // Assert
        File.ReadAllText(archivo).Should().Be("conservar");
    }

    [Test]
    public void Constructor_SinRaizPersonalizada_UsaElDirectorioActual() {
        // Arrange
        var actual = Environment.CurrentDirectory;
        var settings = CrearStorageSettings();
        settings.CustomRootPath = string.Empty;
        Environment.CurrentDirectory = RootPath;
        try {
            // Act
            var servicio = new StorageService(Options.Create(settings),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<StorageService>.Instance);

            // Assert
            Directory.Exists(Path.Combine(RootPath, "uploads")).Should().BeTrue();
            servicio.GetFullPath("coche.jpg").Should().Be(Path.Combine(RootPath, "uploads", "coche.jpg"));
        } finally {
            Environment.CurrentDirectory = actual;
        }
    }

    // ───────────────────────────── SaveFileAsync ─────────────────────────────

    [TestCase("coche.jpg", ".jpg")]
    [TestCase("mi-coche.JPG", ".jpg")]
    [TestCase("mi coche.png", ".png")]
    [TestCase("coche.gif", ".gif")]
    public async Task SaveFileAsync_ArchivoValido_GuardaBytesConNombreUnicoYDevuelveRutaPublica(string original, string extension) {
        // Arrange
        var servicio = CrearServicio();
        byte[] datos = [1, 2, 3, 4];
        using var contenido = new MemoryStream(datos);

        // Act
        var resultado = await servicio.SaveFileAsync(Archivo(contenido, original), "vehiculos");

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        var nombre = Path.GetFileName(resultado.Value);
        resultado.Value.Should().Be($"/uploads/vehiculos/{nombre}");
        nombre.Should().MatchRegex($@"^\d{{14}}_[0-9a-f]{{8}}\{extension}$");
        File.ReadAllBytes(Path.Combine(Uploads, "vehiculos", nombre)).Should().Equal(datos);
    }

    [Test]
    public async Task SaveFileAsync_DosArchivosConElMismoNombre_NoSeSobrescriben() {
        // Arrange
        var servicio = CrearServicio();
        using var primero = new MemoryStream([1]);
        using var segundo = new MemoryStream([2]);

        // Act
        var a = await servicio.SaveFileAsync(Archivo(primero), "vehiculos");
        var b = await servicio.SaveFileAsync(Archivo(segundo), "vehiculos");

        // Assert
        a.Value.Should().NotBe(b.Value);
        FicherosEnUploads().Should().HaveCount(2);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SaveFileAsync_CarpetaNuevaOExistente_GuardaEnEsaCarpeta(bool existe) {
        // Arrange
        var servicio = CrearServicio();
        var carpeta = Path.Combine(Uploads, "marcas");
        if (existe) Directory.CreateDirectory(carpeta);
        using var contenido = new MemoryStream([1]);

        // Act
        var resultado = await servicio.SaveFileAsync(Archivo(contenido), "marcas");

        // Assert
        resultado.Value.Should().StartWith("/uploads/marcas/");
        Directory.GetFiles(carpeta).Should().ContainSingle();
    }

    [Test]
    public async Task SaveFileAsync_FallaLaCopia_LimpiaElArchivoParcialYRegistraElError() {
        // Arrange
        var logger = new Mock<ILogger<StorageService>>();
        var servicio = CrearServicio(logger: logger.Object);
        var archivo = new Mock<IFormFile>();
        archivo.SetupGet(f => f.Length).Returns(1);
        archivo.SetupGet(f => f.FileName).Returns("coche.jpg");
        archivo.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Copia interrumpida"));

        // Act
        var resultado = await servicio.SaveFileAsync(archivo.Object, "vehiculos");

        // Assert
        resultado.Error.Should().Be(StorageError.ErrorGuardando());
        FicherosEnUploads().Should().BeEmpty();
        logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<IOException>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Test]
    public async Task SaveFileAsync_Cancelado_LimpiaElArchivoParcialYLoRegistraComoAviso() {
        // Arrange
        var logger = new Mock<ILogger<StorageService>>();
        var servicio = CrearServicio(logger: logger.Object);
        var archivo = new Mock<IFormFile>();
        archivo.SetupGet(f => f.FileName).Returns("coche.jpg");
        archivo.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        // Act
        var resultado = await servicio.SaveFileAsync(archivo.Object, "vehiculos");

        // Assert
        resultado.Error.Should().Be(StorageError.ErrorGuardando());
        FicherosEnUploads().Should().BeEmpty();
        VerificarLog(logger, LogLevel.Warning, "Guardado cancelado", Times.Once());
        logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    [Test]
    public async Task SaveFileAsync_CarpetaOcupadaPorUnFichero_DevuelveErrorGuardando() {
        // Arrange: no se puede crear la carpeta porque ya existe un fichero con ese nombre.
        var servicio = CrearServicio();
        File.WriteAllText(Path.Combine(Uploads, "vehiculos"), "bloqueo");
        using var contenido = new MemoryStream([1]);

        // Act
        var resultado = await servicio.SaveFileAsync(Archivo(contenido), "vehiculos");

        // Assert
        resultado.Error.Should().Be(StorageError.ErrorGuardando());
        File.ReadAllText(Path.Combine(Uploads, "vehiculos")).Should().Be("bloqueo");
    }

    // ───────────────────────────── DeleteFileAsync ─────────────────────────────

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task DeleteFileAsync_SinNombre_DevuelveExitoSinTocarNada(string? nombre) {
        // Act
        var resultado = await CrearServicio().DeleteFileAsync(nombre);

        // Assert
        resultado.Value.Should().BeTrue();
    }

    [Test]
    public async Task DeleteFileAsync_ArchivoInexistente_DevuelveExitoYAvisa() {
        // Arrange
        var logger = new Mock<ILogger<StorageService>>();

        // Act
        var resultado = await CrearServicio(logger: logger.Object).DeleteFileAsync("/uploads/vehiculos/inexistente.jpg");

        // Assert
        resultado.Value.Should().BeTrue();
        VerificarLog(logger, LogLevel.Warning, "se considera ya eliminado", Times.Once());
    }

    [TestCase("/uploads/vehiculos/borrar.jpg")]
    [TestCase("vehiculos/borrar.jpg")]
    public async Task DeleteFileAsync_ArchivoExistente_LoEliminaConRutaPublicaORelativa(string ruta) {
        // Arrange
        var servicio = CrearServicio();
        Directory.CreateDirectory(Path.Combine(Uploads, "vehiculos"));
        var fisica = Path.Combine(Uploads, "vehiculos", "borrar.jpg");
        File.WriteAllText(fisica, "foto");

        // Act
        var resultado = await servicio.DeleteFileAsync(ruta);

        // Assert
        resultado.Value.Should().BeTrue();
        File.Exists(fisica).Should().BeFalse();
    }

    [TestCase("../fuera.jpg")]
    [TestCase("/uploads/../fuera.jpg")]
    [TestCase("vehiculos/../../fuera.jpg")]
    public async Task DeleteFileAsync_RutaFueraDelAlmacenamiento_LaRechazaYRegistraError(string ruta) {
        // Arrange: un fichero real fuera de uploads que no debe tocarse.
        var logger = new Mock<ILogger<StorageService>>();
        var servicio = CrearServicio(logger: logger.Object);
        var fuera = Path.Combine(RootPath, "fuera.jpg");
        File.WriteAllText(fuera, "no tocar");

        // Act
        var resultado = await servicio.DeleteFileAsync(ruta);

        // Assert
        resultado.Error.Should().Be(StorageError.RutaFueraDelAlmacenamiento());
        File.Exists(fuera).Should().BeTrue();
        VerificarLog(logger, LogLevel.Error, "Borrado rechazado", Times.Once());
    }

    [Test]
    public async Task DeleteFileAsync_DirectorioSinPermisoDeEscritura_DevuelveErrorEliminandoYConservaElFichero() {
        // Arrange
        if (!OperatingSystem.IsLinux()) throw new InvalidOperationException("Este caso requiere el contenedor Linux.");
        var logger = new Mock<ILogger<StorageService>>();
        var servicio = CrearServicio(logger: logger.Object);
        var ruta = Path.Combine(Uploads, "conservar.jpg");
        File.WriteAllText(ruta, "foto");
        File.SetUnixFileMode(Uploads, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try {
            // Act
            var resultado = await servicio.DeleteFileAsync("conservar.jpg");

            // Assert
            resultado.Error.Should().Be(StorageError.ErrorEliminando());
            File.Exists(ruta).Should().BeTrue();
            VerificarLog(logger, LogLevel.Error, "el fichero sigue en disco", Times.Once());
        } finally {
            File.SetUnixFileMode(Uploads, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // ───────────────────────────── FileExists ─────────────────────────────

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("inexistente.jpg", false)]
    [TestCase("existente.jpg", true)]
    [TestCase("/uploads/existente.jpg", true)]
    [TestCase("../existente.jpg", false)]
    public void FileExists_NombreRecibido_CompruebaArchivoRealDentroDelAlmacenamiento(string? nombre, bool esperado) {
        // Arrange
        var servicio = CrearServicio();
        File.WriteAllText(Path.Combine(Uploads, "existente.jpg"), "foto");
        File.WriteAllText(Path.Combine(RootPath, "existente.jpg"), "fuera");

        // Act + Assert
        servicio.FileExists(nombre).Should().Be(esperado);
    }

    // ───────────────────────────── GetFullPath ─────────────────────────────

    [TestCase("coche.jpg", "coche.jpg")]
    [TestCase("vehiculos/coche.jpg", "vehiculos/coche.jpg")]
    [TestCase("vehiculos\\coche.jpg", "vehiculos/coche.jpg")]
    [TestCase("/uploads/vehiculos/coche.jpg", "vehiculos/coche.jpg")]
    [TestCase("/UPLOADS/vehiculos/coche.jpg", "vehiculos/coche.jpg")]
    [TestCase("uploads/vehiculos/coche.jpg", "vehiculos/coche.jpg")]
    public void GetFullPath_RutaRelativaOPublica_SeResuelveDentroDeUploads(string entrada, string relativaEsperada) {
        // Act
        var ruta = CrearServicio().GetFullPath(entrada);

        // Assert
        ruta.Should().Be(Path.Combine(Uploads, relativaEsperada));
    }

    [Test]
    public void GetFullPath_RutaAbsolutaDentroDeUploads_SeDevuelveTalCual() {
        // Arrange
        var absoluta = Path.Combine(Uploads, "vehiculos", "coche.jpg");

        // Act + Assert
        CrearServicio().GetFullPath(absoluta).Should().Be(absoluta);
    }

    [Test]
    public void GetFullPath_RutaAbsolutaFueraDeUploads_SeReinterpretaDentroDeUploads() {
        // Act: nunca se resuelve fuera de la raíz; se trata como relativa a uploads.
        var ruta = CrearServicio().GetFullPath("/etc/passwd");

        // Assert
        ruta.Should().Be(Path.Combine(Uploads, "etc", "passwd"));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("..")]
    [TestCase(".")]
    [TestCase("../coche.jpg")]
    [TestCase("vehiculos/../../coche.jpg")]
    public void GetFullPath_RutaVaciaOQueEscapaDeUploads_LanzaArgumentException(string entrada) {
        // Act
        var accion = () => CrearServicio().GetFullPath(entrada);

        // Assert
        accion.Should().Throw<ArgumentException>().WithParameterName("filename");
    }

    // ───────────────────────────── GetRelativePath / GetFileName ─────────────────────────────

    [TestCase(null, "/uploads/vehiculos/coche.jpg")]
    [TestCase("marcas", "/uploads/marcas/coche.jpg")]
    public void GetRelativePath_CarpetaIndicadaOPorDefecto_DevuelveRutaPublica(string? carpeta, string esperado) {
        // Arrange
        var servicio = CrearServicio();

        // Act
        var ruta = carpeta is null ? servicio.GetRelativePath("coche.jpg") : servicio.GetRelativePath("coche.jpg", carpeta);

        // Assert
        ruta.Should().Be(esperado);
    }

    [TestCase("/uploads/vehiculos/coche.jpg", "coche.jpg")]
    [TestCase("uploads\\vehiculos\\coche.jpg", "coche.jpg")]
    [TestCase("coche.jpg", "coche.jpg")]
    public void GetFileName_RutaConBarrasDeCualquierTipo_DevuelveElNombre(string ruta, string esperado) {
        // Act + Assert
        CrearServicio().GetFileName(ruta).Should().Be(esperado);
    }

    [TestCase("")]
    [TestCase("  ")]
    public void GetFileName_RutaVacia_LanzaArgumentException(string ruta) {
        // Act
        var accion = () => CrearServicio().GetFileName(ruta);

        // Assert
        accion.Should().Throw<ArgumentException>().WithParameterName("path");
    }
}
