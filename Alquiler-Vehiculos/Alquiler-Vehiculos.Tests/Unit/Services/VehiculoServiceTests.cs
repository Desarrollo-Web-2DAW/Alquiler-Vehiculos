using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Valoraciones;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Storage;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Repositories.Vehiculo.Concesionario;
using Alquiler_Vehiculos.Repositories.Vehiculo.Marca;
using Alquiler_Vehiculos.Services.Vehiculo;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Services.Taller;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Query;
using Alquiler_Vehiculos.Validators.Catalogo_Vehiculos.Vehiculo;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Moq;
using Microsoft.AspNetCore.Http;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

/// <summary>
/// Tests unitarios de <see cref="VehiculoService"/>.
/// Se mockean repositorios, caché y el servicio transaccional; los validadores son
/// reales porque son deterministas y forman parte del contrato que el servicio respeta.
/// </summary>
[TestFixture]
[Category("Unit")]
public partial class VehiculoServiceTests
{
    [Test]
    public async Task GetById_IdIgualAMatricula_UsaClavesDistintas()
    {
        // Arrange
        var vehiculo = CrearModelo() with { Id = Matricula };
        _repository.Setup(r => r.GetById(Matricula)).ReturnsAsync(vehiculo);

        // Act
        var resultado = await _service.GetById(Matricula);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.GetById(Matricula), Times.Once);
        _cache.Verify(c => c.GetAsync<VehiculoDto>("vehiculo:id:" + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.GetAsync<VehiculoDto>("vehiculo:matricula:" + Matricula, It.IsAny<CancellationToken>()), Times.Never);
        _cache.Verify(c => c.SetAsync("vehiculo:id:" + Matricula, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.SetAsync("vehiculo:matricula:" + Matricula, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Guardar_ConcesionarioInexistente_Devuelve400SinPersistir(bool actualizar)
    {
        // Arrange
        if (actualizar)
            _concesionarioRepository.Setup(r => r.GetById(1)).ReturnsAsync((ConcesionarioModel?)null);
        else
            _concesionarioRepository.Setup(r => r.ExistById(1)).ReturnsAsync(false);

        // Act
        var resultado = actualizar
            ? await _service.Update(CrearUpdateValido(), VehiculoId)
            : await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.Message.Should().Contain("concesionario").And.Contain("no existe");
        Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(resultado.Error)
            .Should().BeOfType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>();
        _concesionarioRepository.Verify(r => r.ExistById(1), actualizar ? Times.Never() : Times.Once());
        _concesionarioRepository.Verify(r => r.GetById(1), actualizar ? Times.Once() : Times.Never());
        _repository.Verify(r => r.GetById(VehiculoId), Times.Never);
        _repository.Verify(r => r.ExistByMatricula(Matricula), actualizar ? Times.Never() : Times.Once());
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        _fotoRepository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _transactionsService.Verify(t => t.UpdateAsync(It.IsAny<string>(), It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()), Times.Never);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Create_MatriculaInsertadaTrasLaComprobacion_Devuelve409SinCachear()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(VehiculoError.VehiculoYaExiste(Matricula)));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(Matricula));
        Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(resultado.Error)
            .Should().BeOfType<Microsoft.AspNetCore.Mvc.ConflictObjectResult>();
        _repository.Verify(r => r.ExistByMatricula(Matricula), Times.Once);
        _repository.Verify(r => r.Create(It.Is<VehiculoModel>(v => v.Matrícula == Matricula)), Times.Once);
        _concesionarioRepository.Verify(r => r.ExistById(1), Times.Once);
        _fotoService.Verify(s => s.Create(It.IsAny<IFormFile>(), "vehiculos"), Times.Once);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Create_FallaAlGuardarElVehiculoTrasCrearLaFoto_DescartaLaFotoNueva()
    {
        // Arrange: la foto ya está creada cuando el repositorio rechaza el vehículo
        // (otra petición insertó la misma matrícula entre la comprobación y el guardado).
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(VehiculoError.VehiculoYaExiste(Matricula)));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert: RF-48, no queda una foto activa en el catálogo sin vehículo.
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(Matricula));
        _fotoService.Verify(s => s.Create(It.IsAny<IFormFile>(), "vehiculos"), Times.Once);
        _fotoService.Verify(s => s.SoftDelete(FotoId), Times.Once);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Create_ElRepositorioLanzaExcepcionTrasCrearLaFoto_DescartaLaFotoYPropagaLaExcepcion()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ThrowsAsync(new InvalidOperationException("Fallo de persistencia"));

        // Act
        var accion = () => _service.Create(CrearCreateValido());

        // Assert: la excepción no se oculta, pero antes se descarta la foto nueva.
        await accion.Should().ThrowAsync<InvalidOperationException>();
        _fotoService.Verify(s => s.SoftDelete(FotoId), Times.Once);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_NoDescartaLaFoto()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel v) => Result.Success<VehiculoModel, DomainError>(v with { Id = VehiculoId }));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _fotoService.Verify(s => s.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    [TestCase("no-es-una-fecha")]
    [TestCase("9999-01-01")]
    public async Task Create_YUpdate_FechaInvalidaOFutura_Devuelven400SinGuardar(string fecha)
    {
        // Arrange
        var create = CrearCreateValido() with { FechaUltimaRevision = fecha };
        var update = CrearUpdateValido() with { FechaUltimaRevision = fecha };

        // Act
        var alta = await _service.Create(create);
        var modificacion = await _service.Update(update, VehiculoId);

        // Assert
        alta.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("FechaUltimaRevision");
        modificacion.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("FechaUltimaRevision");
        var http = Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(alta.Error);
        http.Should().BeOfType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>();
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        _fotoRepository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _transactionsService.Verify(t => t.UpdateAsync(It.IsAny<string>(), It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()), Times.Never);
        _concesionarioRepository.Verify(r => r.ExistById(It.IsAny<long>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Id no numérico a propósito: las claves de vehículo son string (antes NotFoundVehiculo lanzaba FormatException).
    private const string VehiculoId = "veh-1";
    private const string Matricula = "1234BBB";
    private const string MatriculaNueva = "5678CCC";
    // La foto se referencia por su Nombre, que es la clave de IFotoRepository.
    private const string FotoId = "foto-1";
    private const string ClaveVehiculo = "vehiculo:id:";
    private const string ClaveMatricula = "vehiculo:matricula:";
    // C compacto · C 2/4 puertas (Hatchback) · M manual · D diésel con aire.
    private const string AcrissValido = "CCMD";
    // X (Especial) en 2ª posición es un código comercial sin carrocería: se rechaza antes de consultar dependencias.
    private const string AcrissQueFallaEnElMapper = "IXMD";

    private Mock<IVehiculoRepository> _repository = null!;
    private Mock<IFotoRepository> _fotoRepository = null!;
    private Mock<IFotoService> _fotoService = null!;
    private Mock<IVehiculoTransactionsService> _transactionsService = null!;
    private Mock<ICacheService> _cache = null!;
    private Mock<IConcesionarioRepository> _concesionarioRepository = null!;
    private Mock<IMarcaRepository> _marcaRepository = null!;
    private Mock<IValoracionesRepository> _valoracionesRepository = null!;
    private Mock<IParteTallerService> _tallerService = null!;
    private Mock<IReservaRepository> _reservaRepository = null!;
    private VehiculoService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = new Mock<IVehiculoRepository>();
        _fotoRepository = new Mock<IFotoRepository>();
        _fotoService = new Mock<IFotoService>();
        _fotoService.Setup(s => s.Create(It.IsAny<IFormFile>(), "vehiculos"))
            .ReturnsAsync(Result.Success<Foto, DomainError>(CrearFoto()));
        _fotoService.Setup(s => s.PrepareAsync(
                It.IsAny<IFormFile>(), "vehiculos", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<Foto, DomainError>(CrearFoto()));
        _fotoService.Setup(s => s.DeletePreparedFileAsync(It.IsAny<string>(), "vehiculos"))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));
        _fotoService.Setup(s => s.SoftDelete(It.IsAny<string>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));
        _transactionsService = new Mock<IVehiculoTransactionsService>();
        _cache = new Mock<ICacheService>();
        _concesionarioRepository = new Mock<IConcesionarioRepository>();
        _valoracionesRepository = new Mock<IValoracionesRepository>();
        _valoracionesRepository
            .Setup(r => r.GetByVehiculoId(It.IsAny<string>()))
            .ReturnsAsync(Enumerable.Empty<Valoracion>());
        _concesionarioRepository.Setup(r => r.ExistById(It.IsAny<long>())).ReturnsAsync(true);
        _concesionarioRepository.Setup(r => r.GetById(It.IsAny<long>()))
            .ReturnsAsync(new ConcesionarioModel(1, "Concesionario pruebas", "Leganés", "912345678",
                "pruebas@example.test", false, new DateTime(2026, 1, 1), null, null));
        _marcaRepository = new Mock<IMarcaRepository>();
        _tallerService = new Mock<IParteTallerService>();
        _tallerService.Setup(s => s.TienePartesAbiertosAsync(
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(false));
        _reservaRepository = new Mock<IReservaRepository>();
        _reservaRepository.Setup(r => r.VehiculoTieneReservasVivasAsync(It.IsAny<string>(), It.IsAny<Guid?>()))
            .ReturnsAsync(false);
        _marcaRepository.Setup(r => r.GetAll()).ReturnsAsync([
            new MarcaModel(MongoDB.Bson.ObjectId.Empty, "Toyota", "Japón", "https://toyota.example", ["Corolla"], false, new DateTime(2026, 1, 1), null, null),
            new MarcaModel(MongoDB.Bson.ObjectId.Empty, "Renault", "Francia", "https://renault.example", ["Megane"], false, new DateTime(2026, 1, 1), null, null)
        ]);

        // Por defecto no hay nada en caché: cada test que la necesite lo sobreescribe.
        _cache.Setup(c => c.GetAsync<VehiculoDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehiculoDto?)null);

        _service = new VehiculoService(
            _repository.Object,
            _fotoService.Object,
            _transactionsService.Object,
            _cache.Object,
            new CreateVehiculoValidator(),
            new UpdateVehiculoValidator(),
            _concesionarioRepository.Object,
            new QueryRequestVehiculoValidator(),
            _marcaRepository.Object,
            _valoracionesRepository.Object,
            _tallerService.Object,
            _reservaRepository.Object);
    }

    private static CreateVehiculoDto CrearCreateValido() => new()
    {
        Foto = CrearArchivo(),
        Matricula = Matricula,
        Marca = "Toyota",
        Modelo = "Corolla",
        Acriss = AcrissValido,
        Color = "Rojo",
        PrecioBaseDia = 50m,
        Plazas = 5,
        MaleteroLitros = 400,
        AutonomiaKm = 600,
        Kilometraje = 1500,
        FechaUltimaRevision = "2025-01-01",
        Concesionario = 1
    };

    private static UpdateVehiculoDto CrearUpdateValido(string matricula = Matricula) => new()
    {
        Foto = CrearArchivo(),
        Matricula = matricula,
        Marca = "Toyota",
        Modelo = "Corolla",
        Acriss = AcrissValido,
        Color = "Rojo",
        PrecioBaseDia = 50m,
        Plazas = 5,
        MaleteroLitros = 400,
        AutonomiaKm = 600,
        Kilometraje = 1500,
        FechaUltimaRevision = "2025-01-01",
        Concesionario = 1
    };

    private static VehiculoModel CrearModelo(string matricula = Matricula, string fotoFk = FotoId) => new()
    {
        Id = VehiculoId,
        FotoFk = fotoFk,
        Foto = new Foto { Nombre = fotoFk, Ruta = fotoFk },
        Matrícula = matricula,
        Marca = "Toyota",
        Modelo = "Corolla",
        Acriss = AcrissValido,
        Carroceria = TipoCarroceria.Hatchback,
        Combustible = TipoCombustible.Diesel,
        Transmision = TipoTransmision.Manual,
        Color = TipoColor.Rojo,
        PrecioBaseDia = 50m,
        Plazas = 5,
        MaleteroLitros = 400,
        AutonomiaKm = 600,
        Kilometraje = 1500,
        FechaUltimaRevision = new DateTime(2025, 1, 1),
        ConesionarioFk = 1,
        Activo = true,
        CreatedAt = new DateTime(2025, 1, 1)
    };

    private static Foto CrearFoto(string id = FotoId) => new()
    {
        Nombre = id,
        Ruta = id,
        Extension = ".jpg",
        Tamano = 1024
    };

    private static Result<UpdateVehiculoResult, DomainError> ResultadoActualizacion(
        VehiculoModel vehiculo, string matriculaAnterior = Matricula) =>
        Result.Success<UpdateVehiculoResult, DomainError>(new(vehiculo, matriculaAnterior));

    private static IFormFile CrearArchivo() {
        var contenido = new MemoryStream([1]);
        return new FormFile(contenido, 0, contenido.Length, "foto", "coche.jpg");
    }

    private static VehiculoDto CrearDto(string matricula = Matricula) => new()
    {
        Id = VehiculoId,
        FotoRuta = FotoId,
        Matricula = matricula,
        Marca = "Toyota",
        Modelo = "Corolla",
        Acriss = AcrissValido,
        Categoria = "Hatchback",
        Combustible = "Diesel",
        Transmision = "Manual",
        Estado = "Disponible",
        Color = "Rojo",
        PrecioBaseDia = 50m,
        Plazas = 5,
        MaleteroLitros = 400,
        AutonomiaKm = 600,
        Kilometraje = 1500,
        FechaUltimaRevision = "2025-01-01",
        Concesionario = 1,
        IsActivo = true
    };

    [Test]
    public async Task GetAll_ConVehiculos_DevuelveTodosMapeados()
    {
        // Arrange
        _repository.Setup(r => r.GetAll())
            .ReturnsAsync([CrearModelo(), CrearModelo(MatriculaNueva)]);

        // Act
        var resultado = await _service.GetAll();

        // Assert
        resultado.Should().BeEquivalentTo([CrearDto(), CrearDto(MatriculaNueva)]);

        _repository.Verify(r => r.GetAll(), Times.Once);
    }

    [Test]
    public async Task GetAll_SinVehiculos_DevuelveColeccionVacia()
    {
        // Arrange
        _repository.Setup(r => r.GetAll()).ReturnsAsync([]);

        // Act
        var resultado = await _service.GetAll();

        // Assert
        resultado.Should().BeEmpty();

        _repository.Verify(r => r.GetAll(), Times.Once);
    }

    [Test]
    public async Task GetPaged_ConVehiculos_DevuelveLaPaginaMapeadaYElTotal()
    {
        // Arrange
        _repository.Setup(r => r.GetPaged(2, 1))
            .ReturnsAsync(([CrearModelo(MatriculaNueva)], 2));

        // Act
        var (items, total) = await _service.GetPaged(2, 1);

        // Assert
        (items.ToList(), total).Should().BeEquivalentTo((new List<VehiculoDto> { CrearDto(MatriculaNueva) }, 2));

        _repository.Verify(r => r.GetPaged(2, 1), Times.Once);
        _repository.Verify(r => r.GetAll(), Times.Never);
    }

    [Test]
    public async Task GetPaged_SinVehiculos_DevuelvePaginaVaciaYTotalCero()
    {
        // Arrange
        _repository.Setup(r => r.GetPaged(1, 10))
            .ReturnsAsync((Enumerable.Empty<VehiculoModel>(), 0));

        // Act
        var (items, total) = await _service.GetPaged(1, 10);

        // Assert
        (items.Any(), total).Should().Be((false, 0));

        _repository.Verify(r => r.GetPaged(1, 10), Times.Once);
    }

    [Test]
    public async Task GetById_CuandoEstaEnCache_DevuelveElDtoSinConsultarElRepositorio()
    {
        // Arrange
        _cache.Setup(c => c.GetAsync<VehiculoDto>(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CrearDto());

        // Act
        var resultado = await _service.GetById(VehiculoId);

        // Assert
        resultado.Value.Should().BeEquivalentTo(CrearDto());

        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _cache.Verify(
            c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_CuandoEstaEnCache_RefrescaValoraciones(bool porMatricula)
    {
        var dto = CrearDto();
        var clave = porMatricula
            ? ClaveMatricula + Matricula
            : ClaveVehiculo + VehiculoId;
        var valoracion = new Valoracion
        {
            VehiculoId = VehiculoId,
            Puntuacion = 5,
            Texto = "Excelente",
            Fecha = DateTime.UtcNow
        };
        _cache.Setup(c => c.GetAsync<VehiculoDto>(clave, It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);
        _valoracionesRepository
            .Setup(r => r.GetByVehiculoId(VehiculoId))
            .ReturnsAsync([valoracion]);

        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        resultado.Value.Valoraciones.Should().ContainSingle()
            .Which.Puntuacion.Should().Be(5);
        _valoracionesRepository.Verify(
            r => r.GetByVehiculoId(VehiculoId),
            Times.Once);
    }

    [Test]
    public async Task GetById_CuandoNoEstaEnCacheYExiste_GuardaEnCachePorIdYMatricula()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());

        // Act
        var resultado = await _service.GetById(VehiculoId);

        // Assert
        resultado.Value.Should().BeEquivalentTo(CrearDto());

        _cache.Verify(
            c => c.SetAsync(ClaveVehiculo + VehiculoId, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _cache.Verify(
            c => c.SetAsync(ClaveMatricula + Matricula, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task GetById_CuandoNoExiste_DevuelveNotFound()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.GetById(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));

        _cache.Verify(
            c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Create_CuandoLosDatosNoSonValidos_DevuelveValidationErrorSinConsultarElRepositorio()
    {
        // Arrange
        var dto = CrearCreateValido();
        dto.Matricula = "123";

        // Act
        var resultado = await _service.Create(dto);

        // Assert
        var error = resultado.Error.Should().BeOfType<ValidationError>().Subject;
        error.ValidationErrors.Should().ContainKey("Matricula");

        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoLaMatriculaYaExiste_DevuelveConflict()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(true);

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(Matricula));

        _fotoRepository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoLaFotoNoEsValida_Devuelve400SinCrearElVehiculo()
    {
        // Arrange: el servicio de fotos rechaza el fichero como lo hace en la aplicación.
        var errorFoto = ErrorDeArchivo("La extensión del archivo no está permitida.");
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoService.Setup(s => s.Create(It.IsAny<IFormFile>(), "vehiculos"))
            .ReturnsAsync(Result.Failure<Foto, DomainError>(errorFoto));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().BeSameAs(errorFoto);
        Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(resultado.Error)
            .Should().BeOfType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>();
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        _fotoService.Verify(s => s.SoftDelete(It.IsAny<string>()), Times.Never);
    }

    /// <summary>Error que devuelve <c>FotoService</c> para un fichero no válido (400 en «archivo»).</summary>
    private static ValidationError ErrorDeArchivo(string mensaje) =>
        ValidationError.WithFieldErrors(new Dictionary<string, string[]> { ["archivo"] = [mensaje] });

    [Test]
    public async Task Create_CuandoElAcrissNoEsMapeable_DevuelveValidacionSinGuardar()
    {
        // Arrange
        var dto = CrearCreateValido();
        dto.Acriss = AcrissQueFallaEnElMapper;
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());

        // Act
        var resultado = await _service.Create(dto);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Acriss");
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<IFormFile>(), "vehiculos"), Times.Never);
        _fotoService.Verify(s => s.SoftDelete(It.IsAny<string>()), Times.Never);

        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_MapeaYCreaElVehiculo()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Value.Matricula.Should().Be(Matricula);

        _repository.Verify(r => r.Create(It.Is<VehiculoModel>(m =>
            m.Matrícula == Matricula
            && m.FotoFk == FotoId
            && m.Marca == "Toyota"
            && m.Carroceria == TipoCarroceria.Hatchback
            && m.Combustible == TipoCombustible.Diesel
            && m.Transmision == TipoTransmision.Manual)), Times.Once);
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_ElVehiculoNaceDisponibleYActivo()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        (resultado.Value.Estado, resultado.Value.IsActivo).Should().Be(("Disponible", true));

        _repository.Verify(r => r.Create(It.Is<VehiculoModel>(m =>
            m.Estado == EstadoVehiculo.Disponible && m.Activo)), Times.Once);
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_GuardaEnCachePorIdYMatricula()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m with { Id = VehiculoId }));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);

        _cache.Verify(
            c => c.SetAsync(ClaveVehiculo + VehiculoId, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _cache.Verify(
            c => c.SetAsync(ClaveMatricula + Matricula, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Update_CuandoLosDatosNoSonValidos_DevuelveValidationErrorSinConsultarElRepositorio()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Acriss = "ZZ";

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        var error = resultado.Error.Should().BeOfType<ValidationError>().Subject;
        error.ValidationErrors.Should().ContainKey("Acriss");

        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _transactionsService.Verify(
            t => t.UpdateAsync(It.IsAny<string>(), It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Update_CuandoElVehiculoNoExiste_DevuelveNotFound()
    {
        // Arrange
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<UpdateVehiculoResult, DomainError>(
                VehiculoError.NotFoundVehiculo(VehiculoId)));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));

        _fotoService.Verify(s => s.DeletePreparedFileAsync(It.IsAny<string>(), "vehiculos"), Times.Once);
    }

    [Test]
    public async Task Update_CuandoLaMatriculaCambiaYEstaEnUso_DevuelveConflict()
    {
        // Arrange
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<UpdateVehiculoResult, DomainError>(
                VehiculoError.VehiculoYaExiste(MatriculaNueva)));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(MatriculaNueva), VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(MatriculaNueva));

        _transactionsService.Verify(
            t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task Update_CuandoLaMatriculaNoCambia_NoConsultaDuplicados()
    {
        // Arrange
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoActualizacion(CrearModelo()));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();

        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task Update_CuandoLaFotoNoEsValida_Devuelve400SinModificarElVehiculo()
    {
        // Arrange: el servicio de fotos rechaza el fichero como lo hace en la aplicación.
        var errorFoto = ErrorDeArchivo("El tipo de contenido no está permitido.");
        _fotoService.Setup(s => s.PrepareAsync(
                It.IsAny<IFormFile>(), "vehiculos", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<Foto, DomainError>(errorFoto));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().BeSameAs(errorFoto);
        Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(resultado.Error)
            .Should().BeOfType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>();
        _fotoService.Verify(s => s.DeletePreparedFileAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);

        _transactionsService.Verify(
            t => t.UpdateAsync(It.IsAny<string>(), It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Update_CuandoElAcrissNoEsMapeable_DevuelveValidacionSinGuardar()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Acriss = AcrissQueFallaEnElMapper;
        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Acriss");
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.PrepareAsync(
            It.IsAny<IFormFile>(), "vehiculos", It.IsAny<CancellationToken>()), Times.Never);
        _fotoService.Verify(s => s.DeletePreparedFileAsync(It.IsAny<string>(), "vehiculos"), Times.Never);

        _transactionsService.Verify(
            t => t.UpdateAsync(It.IsAny<string>(), It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Update_CuandoLaTransaccionFalla_PropagaElErrorSinTocarLaCache()
    {
        // Arrange
        var error = new BusinessRuleError("ACTUALIZACION_FOTO", "No se pudo actualizar el vehículo: fallo al eliminar la foto anterior.");
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<UpdateVehiculoResult, DomainError>(error));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().Be(error);

        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _cache.Verify(
            c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Update_CuandoTodoEsCorrecto_ConservaElIdYLaFechaDeCreacion()
    {
        // Arrange
        var existente = CrearModelo();
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoActualizacion(existente, Matricula));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Value.Id.Should().Be(existente.Id);
        resultado.Value.FechaUltimaRevision.Should().Be(existente.FechaUltimaRevision.ToString("yyyy-MM-dd"));
        _transactionsService.Verify(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Update_CuandoTodoEsCorrecto_AplicaMarcaModeloYConcesionarioDelDto()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Marca = "Renault";
        dto.Modelo = "Megane";
        dto.Concesionario = 9;
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoActualizacion(CrearModelo()));

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();

        _transactionsService.Verify(t => t.UpdateAsync(VehiculoId, It.Is<VehiculoModel>(m =>
            m.Estado == EstadoVehiculo.Disponible
            && m.Marca == "Renault"
            && m.Modelo == "Megane"
            && m.ConesionarioFk == 9
            && m.FotoFk == FotoId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(EstadoVehiculo.Disponible, true)]
    [TestCase(EstadoVehiculo.Reservado, true)]
    [TestCase(EstadoVehiculo.EnAlquiler, true)]
    [TestCase(EstadoVehiculo.Mantenimiento, true)]
    [TestCase(EstadoVehiculo.Retirado, false)]
    public async Task Update_ConEstadoExistente_ConservaEstadoYActivo(EstadoVehiculo estado, bool activo)
    {
        // Arrange
        var existente = CrearModelo() with { Activo = activo };
        existente.CambiarEstadoMapper(estado);
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoActualizacion(existente, Matricula));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        (resultado.Value.Estado, resultado.Value.IsActivo).Should().Be((estado.ToString(), activo));
        (existente.Estado, existente.Activo).Should().Be((estado, activo));
        _repository.Verify(r => r.GetById(VehiculoId), Times.Never);
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.PrepareAsync(
            It.IsAny<IFormFile>(), "vehiculos", It.IsAny<CancellationToken>()), Times.Once);
        _concesionarioRepository.Verify(r => r.GetById(1), Times.Once);
        _transactionsService.Verify(t => t.UpdateAsync(VehiculoId,
            It.IsAny<VehiculoModel>(),
            It.IsAny<CancellationToken>()), Times.Once);
        _transactionsService.Verify(t => t.RestoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.SetAsync(ClaveVehiculo + VehiculoId,
            It.Is<VehiculoDto>(d => d.Estado == estado.ToString() && d.IsActivo == activo),
            It.IsAny<TimeSpan?>(), It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.SetAsync(ClaveMatricula + Matricula,
            It.Is<VehiculoDto>(d => d.Estado == estado.ToString() && d.IsActivo == activo),
            It.IsAny<TimeSpan?>(), It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Update_CuandoTodoEsCorrecto_InvalidaLaCacheAntiguaYGuardaLaNueva()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.ExistByMatricula(MatriculaNueva)).ReturnsAsync(false);
        _fotoRepository.Setup(r => r.GetById(FotoId)).ReturnsAsync(CrearFoto());
        _transactionsService
            .Setup(t => t.UpdateAsync(VehiculoId, It.IsAny<VehiculoModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ResultadoActualizacion(CrearModelo(MatriculaNueva), Matricula));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(MatriculaNueva), VehiculoId);

        // Assert
        resultado.Value.Matricula.Should().Be(MatriculaNueva);

        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + MatriculaNueva, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(
            c => c.SetAsync(ClaveVehiculo + VehiculoId, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _cache.Verify(
            c => c.SetAsync(ClaveMatricula + MatriculaNueva, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Test]
    public async Task SoftDelete_CuandoLaTransaccionFalla_PropagaElErrorSinTocarLaCache()
    {
        // Arrange
        var error = new ConflictError("TALLER_NO_DISPONIBLE", "No se pudo consultar el taller.");
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _tallerService.Setup(s => s.TienePartesAbiertosAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<bool, DomainError>(error));

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(error);
        _repository.Verify(r => r.SoftDelete(VehiculoId), Times.Never);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task SoftDelete_ConReservasVivas_Devuelve409SinBorrarNiTocarLaCache()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _reservaRepository.Setup(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().Be(VehiculoError.VehiculoConReservasVivas(VehiculoId));
        Alquiler_Vehiculos.Extensions.DomainErrorExtensions.ToHttpResult(resultado.Error)
            .Should().BeOfType<Microsoft.AspNetCore.Mvc.ConflictObjectResult>();
        _reservaRepository.Verify(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null), Times.Once);
        _repository.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task SoftDelete_ConPartesAbiertos_Devuelve409SinConsultarReservas()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _tallerService.Setup(s => s.TienePartesAbiertosAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoConPartesAbiertos(VehiculoId));
        _reservaRepository.Verify(r => r.VehiculoTieneReservasVivasAsync(It.IsAny<string>(), It.IsAny<Guid?>()), Times.Never);
        _repository.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task SoftDelete_CuandoSeBorra_InvalidaLaCachePorIdYMatricula()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.SoftDelete(VehiculoId)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Value.Should().BeTrue();
        _reservaRepository.Verify(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null), Times.Once);
        _repository.Verify(r => r.SoftDelete(VehiculoId), Times.Once);

        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Restore_CuandoLaTransaccionFalla_PropagaElErrorSinTocarLaCache()
    {
        // Arrange
        var error = VehiculoError.NotFoundVehiculo(VehiculoId);
        _transactionsService
            .Setup(t => t.RestoreAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(error));

        // Act
        var resultado = await _service.Restore(VehiculoId);

        // Assert
        resultado.Error.Should().Be(error);

        _cache.Verify(
            c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Test]
    public async Task Restore_CuandoTodoEsCorrecto_GuardaElDtoEnCachePorIdYMatricula()
    {
        // Arrange
        _transactionsService
            .Setup(t => t.RestoreAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<VehiculoModel, DomainError>(CrearModelo()));

        // Act
        var resultado = await _service.Restore(VehiculoId);

        // Assert
        resultado.Value.Matricula.Should().Be(Matricula);
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);

        _cache.Verify(
            c => c.SetAsync(ClaveVehiculo + VehiculoId, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _cache.Verify(
            c => c.SetAsync(ClaveMatricula + Matricula, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
                It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
