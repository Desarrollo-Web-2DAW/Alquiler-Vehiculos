using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using Alquiler_Vehiculos.Repositories.Vehiculo.Concesionario;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Repositories.Vehiculo.Marca;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Vehiculo;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Query;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Vehiculo;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using MongoDB.Bson;

namespace Alquiler_Vehiculos.Storage.Tests;

/// <summary>
/// <see cref="VehiculoService"/> con <see cref="FotoService"/>, disco y PostgreSQL reales; solo se simula
/// el repositorio de vehículos para forzar fallos después de haber subido la foto nueva.
/// Comprueba que nunca queda una foto (registro o fichero) que ningún vehículo use.
/// </summary>
[TestFixture]
[Category("Integration")]
public class VehiculoFotosDescarteTests : StorageTestBase {
    private const string VehiculoId = "vehiculo-1";
    private Mock<IVehiculoRepository> _vehiculos = null!;
    private FotoService _fotoService = null!;
    private VehiculoService _service = null!;

    [SetUp]
    public void CrearServicio() {
        _fotoService = CrearFotoService();
        _vehiculos = new Mock<IVehiculoRepository>();
        _vehiculos.Setup(r => r.ExistByMatricula(It.IsAny<string>())).ReturnsAsync(false);

        var concesionario = new Mock<IConcesionarioRepository>();
        concesionario.Setup(r => r.ExistById(1)).ReturnsAsync(true);
        concesionario.Setup(r => r.GetById(1))
            .ReturnsAsync(new ConcesionarioModel(1, "Concesionario pruebas", "Leganés", "912345678",
                "pruebas@example.test", false, DateTime.UtcNow, null, null));
        var marcas = new Mock<IMarcaRepository>();
        marcas.Setup(r => r.GetAll()).ReturnsAsync([
            new MarcaModel(ObjectId.Empty, "Toyota", "Japón", "https://toyota.example",
                ["Corolla"], false, DateTime.UtcNow, null, null)
        ]);

        _service = new VehiculoService(
            _vehiculos.Object,
            _fotoService,
            new Mock<IVehiculoTransactionsService>().Object,
            new Mock<ICacheService>().Object,
            new CreateVehiculoValidator(),
            new UpdateVehiculoValidator(),
            concesionario.Object,
            new QueryRequestVehiculoValidator(),
            marcas.Object,
            new Mock<IValoracionesRepository>().Object,
            new Mock<IParteTallerService>().Object,
            new Mock<IReservaRepository>().Object);
    }

    private static FormFile CrearArchivo(byte[]? datos = null) {
        datos ??= [1, 2, 3, 4];
        return new FormFile(new MemoryStream(datos), 0, datos.Length, "foto", "nueva.jpg") {
            Headers = new HeaderDictionary(), ContentType = "image/jpeg"
        };
    }

    private static CreateVehiculoDto CrearDto() => new() {
        Foto = CrearArchivo(), Matricula = "1234BCD", Marca = "Toyota", Modelo = "Corolla", Acriss = "CCMD",
        Color = "Rojo", PrecioBaseDia = 55, Plazas = 5, MaleteroLitros = 470, AutonomiaKm = 900,
        Kilometraje = 1000, FechaUltimaRevision = "2026-01-15", Concesionario = 1
    };

    private static UpdateVehiculoDto UpdateDto() => new() {
        Foto = CrearArchivo([9, 9, 9]), Matricula = "1234BCD", Marca = "Toyota", Modelo = "Corolla", Acriss = "CCMD",
        Color = "Rojo", PrecioBaseDia = 55, Plazas = 5, MaleteroLitros = 470, AutonomiaKm = 900,
        Kilometraje = 1000, FechaUltimaRevision = "2026-01-15", Concesionario = 1
    };

    /// <summary>Guarda la foto que ya tiene el vehículo y devuelve el vehículo que la referencia.</summary>
    private async Task<VehiculoModel> VehiculoConFotoGuardada() {
        var foto = (await _fotoService.Create(new FotoCreateDto(CrearArchivo([7, 7]), "vehiculos"))).Value;
        var vehiculo = new VehiculoModel {
            Id = VehiculoId, Matrícula = "1234BCD", Marca = "Toyota", Modelo = "Corolla", Acriss = "CCMD",
            FotoFk = foto.Nombre, Foto = foto, ConesionarioFk = 1, Activo = true
        };
        vehiculo.CambiarEstadoMapper(EstadoVehiculo.Disponible);
        _vehiculos.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(vehiculo);
        return vehiculo;
    }

    private async Task<List<Foto>> FotosEnBd() {
        await using var lectura = CrearContextoDeLectura();
        return await lectura.Fotos.AsNoTracking().ToListAsync();
    }

    // ───────────────────────────── Create ─────────────────────────────

    [TestCase(false)]
    [TestCase(true)]
    public async Task Create_FallaAlGuardarElVehiculo_BorraFicheroYRegistroDeLaFotoNueva(bool excepcion) {
        // Arrange
        if (excepcion)
            _vehiculos.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
                .ThrowsAsync(new InvalidOperationException("Fallo controlado"));
        else
            _vehiculos.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
                .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(VehiculoError.VehiculoYaExiste("1234BCD")));

        // Act
        if (excepcion) {
            var actuar = () => _service.Create(CrearDto());
            await actuar.Should().ThrowAsync<InvalidOperationException>().WithMessage("Fallo controlado");
        } else {
            var resultado = await _service.Create(CrearDto());
            resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste("1234BCD"));
        }

        // Assert: la foto nueva no queda ni en disco ni en BD.
        _vehiculos.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Once);
        FicherosEnUploads().Should().BeEmpty();
        (await FotosEnBd()).Should().BeEmpty();
    }

    [Test]
    public async Task Create_TodoCorrecto_ConservaFicheroYRegistroDeLaFoto() {
        // Arrange
        _vehiculos.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel v) => Result.Success<VehiculoModel, DomainError>(v with { Id = VehiculoId }));

        // Act
        var resultado = await _service.Create(CrearDto());

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        var foto = (await FotosEnBd()).Should().ContainSingle().Subject;
        foto.Activo.Should().BeTrue();
        FicherosEnUploads().Should().ContainSingle().Which.Should().EndWith(foto.Nombre);
        _vehiculos.Verify(r => r.Create(It.Is<VehiculoModel>(v => v.FotoFk == foto.Nombre)), Times.Once);
    }

    // ───────────────────────────── Update ─────────────────────────────

    [TestCase(false)]
    [TestCase(true)]
    public async Task Update_FallaAlGuardarElVehiculo_BorraLaFotoNuevaYConservaLaAnterior(bool excepcion) {
        // Arrange
        var original = await VehiculoConFotoGuardada();
        if (excepcion)
            _vehiculos.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
                .ThrowsAsync(new InvalidOperationException("Fallo controlado"));
        else
            _vehiculos.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>())).ReturnsAsync((VehiculoModel?)null);

        // Act
        if (excepcion) {
            var actuar = () => _service.Update(UpdateDto(), VehiculoId);
            await actuar.Should().ThrowAsync<InvalidOperationException>().WithMessage("Fallo controlado");
        } else {
            var resultado = await _service.Update(UpdateDto(), VehiculoId);
            resultado.Error.Should().Be(VehiculoError.NoActualizable(VehiculoId));
        }

        // Assert: solo queda la foto que el vehículo sigue usando.
        var foto = (await FotosEnBd()).Should().ContainSingle().Subject;
        foto.Nombre.Should().Be(original.FotoFk);
        FicherosEnUploads().Should().ContainSingle().Which.Should().EndWith(original.FotoFk);
    }

    [Test]
    public async Task Update_SinFoto_ConservaRegistroYFicheroDeLaFotoActual() {
        // Arrange
        var original = await VehiculoConFotoGuardada();
        var ficheroAntes = FicherosEnUploads().Should().ContainSingle().Subject;
        _vehiculos.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync((string _, VehiculoModel v) => v with { Id = VehiculoId });
        var dto = UpdateDto();
        dto.Foto = null;

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert: ni se sube una foto nueva ni se borra la actual.
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.FotoRuta.Should().EndWith(original.FotoFk);
        var foto = (await FotosEnBd()).Should().ContainSingle().Subject;
        foto.Nombre.Should().Be(original.FotoFk);
        foto.Activo.Should().BeTrue();
        FicherosEnUploads().Should().Equal(ficheroAntes);
        File.ReadAllBytes(ficheroAntes).Should().Equal(7, 7);
        _vehiculos.Verify(r => r.Update(VehiculoId, It.Is<VehiculoModel>(v => v.FotoFk == original.FotoFk)), Times.Once);
    }

    [Test]
    public async Task Update_TodoCorrecto_BorraFisicamenteLaFotoAnteriorYConservaLaNueva() {
        // Arrange
        var original = await VehiculoConFotoGuardada();
        _vehiculos.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync((string _, VehiculoModel v) => v with { Id = VehiculoId });

        // Act
        var resultado = await _service.Update(UpdateDto(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        var foto = (await FotosEnBd()).Should().ContainSingle().Subject;
        foto.Nombre.Should().NotBe(original.FotoFk);
        var fichero = FicherosEnUploads().Should().ContainSingle().Subject;
        fichero.Should().EndWith(foto.Nombre);
        File.ReadAllBytes(fichero).Should().Equal(9, 9, 9);
        _vehiculos.Verify(r => r.Update(VehiculoId, It.Is<VehiculoModel>(v => v.FotoFk == foto.Nombre)), Times.Once);
    }
}
