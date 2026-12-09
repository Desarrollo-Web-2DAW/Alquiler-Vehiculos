using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Errors.Vehiculo;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Valoraciones;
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
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

/// <summary>
/// Tests unitarios de <see cref="VehiculoService"/>.
/// Se mockean repositorios, caché, el servicio de fotos y el transaccional; los validadores son
/// reales porque son deterministas y forman parte del contrato que el servicio respeta.
/// </summary>
[TestFixture]
[Category("Unit")]
public partial class VehiculoServiceTests
{
    // Id no numérico a propósito: las claves de vehículo son string.
    private const string VehiculoId = "veh-1";
    private const string Matricula = "1234BBB";
    private const string MatriculaNueva = "5678CCC";
    // Foto que tiene el vehículo guardado y foto nueva que sube cada alta o modificación.
    private const string FotoId = "foto-1";
    private const string FotoNuevaId = "foto-2";
    private const string ClaveVehiculo = "vehiculo:id:";
    private const string ClaveMatricula = "vehiculo:matricula:";
    // C compacto · C 2/4 puertas (Hatchback) · M manual · D diésel con aire.
    private const string AcrissValido = "CCMD";
    // X (Especial) en 2ª posición es un código comercial sin carrocería: el validador lo rechaza.
    private const string AcrissQueFallaEnElMapper = "IXMD";

    private Mock<IVehiculoRepository> _repository = null!;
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
        _fotoService = new Mock<IFotoService>();
        _fotoService.Setup(s => s.Create(It.IsAny<FotoCreateDto>()))
            .ReturnsAsync(Result.Success<Foto, DomainError>(CrearFoto(FotoNuevaId)));
        _fotoService.Setup(s => s.Compensacion(It.IsAny<string>()))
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
        _marcaRepository.Setup(r => r.GetAll()).ReturnsAsync([
            new MarcaModel(MongoDB.Bson.ObjectId.Empty, "Toyota", "Japón", "https://toyota.example", ["Corolla"], false, new DateTime(2026, 1, 1), null, null),
            new MarcaModel(MongoDB.Bson.ObjectId.Empty, "Renault", "Francia", "https://renault.example", ["Megane"], false, new DateTime(2026, 1, 1), null, null)
        ]);
        _tallerService = new Mock<IParteTallerService>();
        _tallerService.Setup(s => s.TienePartesAbiertosAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(false));
        _reservaRepository = new Mock<IReservaRepository>();
        _reservaRepository.Setup(r => r.VehiculoTieneReservasVivasAsync(It.IsAny<string>(), It.IsAny<Guid?>()))
            .ReturnsAsync(false);

        // Por defecto no hay nada en caché: cada test que la necesite lo sobreescribe.
        _cache.Setup(c => c.GetAsync<VehiculoDto>(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehiculoDto?)null);

        _service = CrearServicio();
    }

    private VehiculoService CrearServicio(
        CreateVehiculoValidator? createValidator = null,
        UpdateVehiculoValidator? updateValidator = null) => new(
        _repository.Object,
        _fotoService.Object,
        _transactionsService.Object,
        _cache.Object,
        createValidator ?? new CreateVehiculoValidator(),
        updateValidator ?? new UpdateVehiculoValidator(),
        _concesionarioRepository.Object,
        new QueryRequestVehiculoValidator(),
        _marcaRepository.Object,
        _valoracionesRepository.Object,
        _tallerService.Object,
        _reservaRepository.Object);

    /// <summary>
    /// Validador que lo acepta todo. Solo sirve para alcanzar la rama en la que el mapper rechaza
    /// datos que el validador real ya habría rechazado antes (defensa en profundidad del servicio).
    /// </summary>
    private static TValidator ValidadorPermisivo<TValidator, TDto>()
        where TValidator : AbstractValidator<TDto>
    {
        var validador = new Mock<TValidator> { CallBase = false };
        validador.Setup(v => v.ValidateAsync(It.IsAny<ValidationContext<TDto>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());
        return validador.Object;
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

    private static IFormFile CrearArchivo()
    {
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

    /// <summary>Error que devuelve <c>FotoService</c> para un fichero no válido (400 en «archivo»).</summary>
    private static ValidationError ErrorDeArchivo(string mensaje) =>
        ValidationError.WithFieldErrors(new Dictionary<string, string[]> { ["archivo"] = [mensaje] });

    private void VerificarCacheIntacta()
    {
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerificarSetCache(string clave, Times veces) =>
        _cache.Verify(c => c.SetAsync(clave, It.IsAny<VehiculoDto>(), It.IsAny<TimeSpan?>(),
            It.IsAny<IEnumerable<string>?>(), It.IsAny<CancellationToken>()), veces);

    private void CacheCaida() =>
        _cache.Setup(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Redis no disponible"));

    // ───────────────────────────── Lecturas ─────────────────────────────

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
        _cache.Verify(c => c.GetAsync<VehiculoDto>(ClaveVehiculo + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.GetAsync<VehiculoDto>(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Never);
        VerificarSetCache(ClaveVehiculo + Matricula, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Once());
    }

    [Test]
    public async Task GetAll_ConVehiculos_DevuelveTodosMapeados()
    {
        // Arrange
        _repository.Setup(r => r.GetAll()).ReturnsAsync([CrearModelo(), CrearModelo(MatriculaNueva)]);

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
        _repository.Setup(r => r.GetPaged(2, 1)).ReturnsAsync(([CrearModelo(MatriculaNueva)], 2));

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
        _repository.Setup(r => r.GetPaged(1, 10)).ReturnsAsync((Enumerable.Empty<VehiculoModel>(), 0));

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
        VerificarCacheIntacta();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetDetalle_CuandoEstaEnCache_RefrescaValoraciones(bool porMatricula)
    {
        // Arrange
        var clave = porMatricula ? ClaveMatricula + Matricula : ClaveVehiculo + VehiculoId;
        var valoracion = new Valoracion
        {
            VehiculoId = VehiculoId,
            Puntuacion = 5,
            Texto = "Excelente",
            Fecha = DateTime.UtcNow
        };
        _cache.Setup(c => c.GetAsync<VehiculoDto>(clave, It.IsAny<CancellationToken>())).ReturnsAsync(CrearDto());
        _valoracionesRepository.Setup(r => r.GetByVehiculoId(VehiculoId)).ReturnsAsync([valoracion]);

        // Act
        var resultado = porMatricula
            ? await _service.GetByMatricula(Matricula)
            : await _service.GetById(VehiculoId);

        // Assert
        resultado.Value.Valoraciones.Should().ContainSingle().Which.Puntuacion.Should().Be(5);
        _valoracionesRepository.Verify(r => r.GetByVehiculoId(VehiculoId), Times.Once);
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
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Once());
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
        VerificarCacheIntacta();
    }

    // ───────────────────────────── Create ─────────────────────────────

    [Test]
    public async Task Create_CuandoLosDatosNoSonValidos_DevuelveValidationErrorSinConsultarNada()
    {
        // Arrange
        var dto = CrearCreateValido();
        dto.Matricula = "123";

        // Act
        var resultado = await _service.Create(dto);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Matricula");
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoElAcrissNoEsMapeable_ElValidadorLoRechazaSinSubirFoto()
    {
        // Arrange
        var dto = CrearCreateValido();
        dto.Acriss = AcrissQueFallaEnElMapper;

        // Act
        var resultado = await _service.Create(dto);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Acriss");
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoLaMatriculaYaExiste_Devuelve409SinSubirFoto()
    {
        // Arrange
        _repository.Setup(r => r.ExistByMatricula(Matricula)).ReturnsAsync(true);

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(Matricula));
        resultado.Error.ToHttpResult().Should().BeOfType<ConflictObjectResult>();
        _concesionarioRepository.Verify(r => r.ExistById(It.IsAny<long>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Create_ConcesionarioInexistente_Devuelve400SinSubirFoto()
    {
        // Arrange
        _concesionarioRepository.Setup(r => r.ExistById(1)).ReturnsAsync(false);

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.Message.Should().Contain("concesionario").And.Contain("no existe");
        resultado.Error.ToHttpResult().Should().BeOfType<BadRequestObjectResult>();
        _concesionarioRepository.Verify(r => r.ExistById(1), Times.Once);
        _concesionarioRepository.Verify(r => r.GetById(It.IsAny<long>()), Times.Never);
        _marcaRepository.Verify(r => r.GetAll(), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Create_CuandoLaFotoNoEsValida_DevuelveElErrorDeFotoSinCompensar()
    {
        // Arrange: el servicio de fotos rechaza el fichero como lo hace en la aplicación.
        var errorFoto = ErrorDeArchivo("La extensión del archivo no está permitida.");
        _fotoService.Setup(s => s.Create(It.IsAny<FotoCreateDto>()))
            .ReturnsAsync(Result.Failure<Foto, DomainError>(errorFoto));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().BeSameAs(errorFoto);
        resultado.Error.ToHttpResult().Should().BeOfType<BadRequestObjectResult>();
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Create_SubeLaFotoEnLaCarpetaDeVehiculosConElArchivoDelDto()
    {
        // Arrange
        var dto = CrearCreateValido();
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m with { Id = VehiculoId }));

        // Act
        await _service.Create(dto);

        // Assert
        _fotoService.Verify(s => s.Create(It.Is<FotoCreateDto>(f =>
            f.Archivo == dto.Foto && f.FolderName == "vehiculos")), Times.Once);
    }

    [Test]
    public async Task Create_ElMapperRechazaLosDatosTrasSubirLaFoto_CompensaLaFotoNueva()
    {
        // Arrange: con el validador real esta rama no se alcanza; se simula uno permisivo
        // para comprobar que el servicio no deja la foto huérfana si el mapper falla.
        var service = CrearServicio(createValidator: ValidadorPermisivo<CreateVehiculoValidator, CreateVehiculoDto>());
        var dto = CrearCreateValido() with { FechaUltimaRevision = "9999-01-01" };

        // Act
        var resultado = await service.Create(dto);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.Message.Should().Contain("fecha");
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Create_ElRepositorioRechazaElVehiculo_CompensaLaFotoYDevuelveElError()
    {
        // Arrange: otra petición insertó la misma matrícula entre la comprobación y el guardado.
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(VehiculoError.VehiculoYaExiste(Matricula)));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(Matricula));
        resultado.Error.ToHttpResult().Should().BeOfType<ConflictObjectResult>();
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Create_ElRepositorioLanzaExcepcion_CompensaLaFotoYPropagaLaExcepcion()
    {
        // Arrange
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ThrowsAsync(new InvalidOperationException("Fallo de persistencia"));

        // Act
        var accion = () => _service.Create(CrearCreateValido());

        // Assert: la excepción no se oculta, pero antes se borra la foto nueva.
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("Fallo de persistencia");
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_MapeaCreaYNoCompensa()
    {
        // Arrange
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m with { Id = VehiculoId }));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        (resultado.Value.Matricula, resultado.Value.Estado, resultado.Value.IsActivo)
            .Should().Be((Matricula, "Disponible", true));
        _repository.Verify(r => r.Create(It.Is<VehiculoModel>(m =>
            m.Matrícula == Matricula
            && m.FotoFk == FotoNuevaId
            && m.Marca == "Toyota"
            && m.Carroceria == TipoCarroceria.Hatchback
            && m.Combustible == TipoCombustible.Diesel
            && m.Transmision == TipoTransmision.Manual
            && m.Estado == EstadoVehiculo.Disponible
            && m.Activo)), Times.Once);
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task Create_CuandoTodoEsCorrecto_GuardaEnCachePorIdYMatricula()
    {
        // Arrange
        _repository.Setup(r => r.Create(It.IsAny<VehiculoModel>()))
            .ReturnsAsync((VehiculoModel m) => Result.Success<VehiculoModel, DomainError>(m with { Id = VehiculoId }));

        // Act
        var resultado = await _service.Create(CrearCreateValido());

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Once());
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
        alta.Error.ToHttpResult().Should().BeOfType<BadRequestObjectResult>();
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<VehiculoModel>()), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _concesionarioRepository.Verify(r => r.ExistById(It.IsAny<long>()), Times.Never);
        VerificarCacheIntacta();
    }

    // ───────────────────────────── Update ─────────────────────────────

    /// <summary>Prepara un Update que llega hasta el repositorio y lo guarda devolviendo <paramref name="guardado"/>.</summary>
    private void PrepararUpdateCorrecto(VehiculoModel? guardado = null)
    {
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync(guardado ?? CrearModelo(fotoFk: FotoNuevaId));
    }

    [Test]
    public async Task Update_CuandoLosDatosNoSonValidos_DevuelveValidationErrorSinConsultarNada()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Acriss = "ZZ";

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Acriss");
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
    }

    [Test]
    public async Task Update_CuandoElAcrissNoEsMapeable_ElValidadorLoRechazaSinSubirFoto()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Acriss = AcrissQueFallaEnElMapper;

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Should().ContainKey("Acriss");
        _repository.Verify(r => r.GetById(It.IsAny<string>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
    }

    [Test]
    public async Task Update_CuandoElVehiculoNoExiste_Devuelve404SinSubirFoto()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        resultado.Error.ToHttpResult().Should().BeOfType<NotFoundObjectResult>();
        _concesionarioRepository.Verify(r => r.GetById(It.IsAny<long>()), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Update_ConcesionarioInexistenteODadoDeBaja_Devuelve400SinSubirFoto()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _concesionarioRepository.Setup(r => r.GetById(1)).ReturnsAsync((ConcesionarioModel?)null);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>()
            .Which.Message.Should().Contain("concesionario").And.Contain("dado de baja");
        resultado.Error.ToHttpResult().Should().BeOfType<BadRequestObjectResult>();
        _concesionarioRepository.Verify(r => r.ExistById(It.IsAny<long>()), Times.Never);
        _marcaRepository.Verify(r => r.GetAll(), Times.Never);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_CuandoLaMatriculaCambiaYEstaEnUso_Devuelve409SinSubirFoto()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.ExistByMatricula(MatriculaNueva)).ReturnsAsync(true);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(MatriculaNueva), VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoYaExiste(MatriculaNueva));
        resultado.Error.ToHttpResult().Should().BeOfType<ConflictObjectResult>();
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Update_CuandoLaMatriculaNoCambia_NoConsultaDuplicados()
    {
        // Arrange
        PrepararUpdateCorrecto();

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.ExistByMatricula(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task Update_CuandoLaFotoNoEsValida_DevuelveElErrorDeFotoSinModificarNiCompensar()
    {
        // Arrange
        var errorFoto = ErrorDeArchivo("El tipo de contenido no está permitido.");
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _fotoService.Setup(s => s.Create(It.IsAny<FotoCreateDto>()))
            .ReturnsAsync(Result.Failure<Foto, DomainError>(errorFoto));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().BeSameAs(errorFoto);
        resultado.Error.ToHttpResult().Should().BeOfType<BadRequestObjectResult>();
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_ElMapperRechazaLosDatosTrasSubirLaFoto_CompensaLaFotoNueva()
    {
        // Arrange: validador permisivo para alcanzar la rama defensiva del mapper.
        var service = CrearServicio(updateValidator: ValidadorPermisivo<UpdateVehiculoValidator, UpdateVehiculoDto>());
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        var dto = CrearUpdateValido() with { FechaUltimaRevision = "9999-01-01" };

        // Act
        var resultado = await service.Update(dto, VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>().Which.Message.Should().Contain("fecha");
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        _fotoService.Verify(s => s.Compensacion(FotoId), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_ElRepositorioLanzaExcepcion_CompensaSoloLaFotoNuevaYPropaga()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ThrowsAsync(new InvalidOperationException("Fallo de persistencia"));

        // Act
        var accion = () => _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert: la foto antigua sigue siendo la del vehículo, así que no se toca.
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("Fallo de persistencia");
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        _fotoService.Verify(s => s.Compensacion(FotoId), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_ElRepositorioNoActualiza_CompensaLaFotoNuevaYDevuelveNoActualizable()
    {
        // Arrange: el repositorio devuelve null si el vehículo está dado de baja.
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo() with { Activo = false });
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>())).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoActualizable(VehiculoId));
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Once);
        _fotoService.Verify(s => s.Compensacion(FotoId), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_CuandoTodoEsCorrecto_GuardaConLaFotoNuevaYBorraLaAnterior()
    {
        // Arrange
        var dto = CrearUpdateValido();
        dto.Marca = "Renault";
        dto.Modelo = "Megane";
        dto.Concesionario = 9;
        PrepararUpdateCorrecto();

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _fotoService.Verify(s => s.Create(It.Is<FotoCreateDto>(f =>
            f.Archivo == dto.Foto && f.FolderName == "vehiculos")), Times.Once);
        _repository.Verify(r => r.Update(VehiculoId, It.Is<VehiculoModel>(m =>
            m.Marca == "Renault"
            && m.Modelo == "Megane"
            && m.ConesionarioFk == 9
            && m.FotoFk == FotoNuevaId)), Times.Once);
        _fotoService.Verify(s => s.Compensacion(FotoId), Times.Once);
        _fotoService.Verify(s => s.Compensacion(FotoNuevaId), Times.Never);
    }

    [Test]
    public async Task Update_CuandoTodoEsCorrecto_DevuelveElVehiculoGuardadoPorElRepositorio()
    {
        // Arrange: el repositorio conserva Id, estado y fecha de creación del vehículo existente.
        var guardado = CrearModelo(fotoFk: FotoNuevaId);
        guardado.CambiarEstadoMapper(EstadoVehiculo.Reservado);
        PrepararUpdateCorrecto(guardado);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.Value.Id.Should().Be(VehiculoId);
        resultado.Value.Estado.Should().Be("Reservado");
        resultado.Value.FechaUltimaRevision.Should().Be("2025-01-01");
    }

    [Test]
    public async Task Update_FallaElBorradoDeLaFotoAnterior_LaActualizacionSigueSiendoCorrecta()
    {
        // Arrange: el vehículo ya está guardado; un fallo al limpiar la foto vieja solo se registra.
        PrepararUpdateCorrecto();
        _fotoService.Setup(s => s.Compensacion(FotoId))
            .ReturnsAsync(Result.Failure<bool, DomainError>(StorageError.ErrorEliminando()));

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
    }

    [Test]
    public async Task Update_MismaMatricula_InvalidaYGuardaLaCacheSinBorrarClavesDeMas()
    {
        // Arrange
        PrepararUpdateCorrecto();

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Once());
    }

    [Test]
    public async Task Update_CambiaLaMatricula_InvalidaLaAntiguaYLaNuevaYGuardaLaNueva()
    {
        // Arrange
        PrepararUpdateCorrecto(CrearModelo(MatriculaNueva, FotoNuevaId));
        _repository.Setup(r => r.ExistByMatricula(MatriculaNueva)).ReturnsAsync(false);

        // Act
        var resultado = await _service.Update(CrearUpdateValido(MatriculaNueva), VehiculoId);

        // Assert
        resultado.Value.Matricula.Should().Be(MatriculaNueva);
        _repository.Verify(r => r.ExistByMatricula(MatriculaNueva), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + MatriculaNueva, It.IsAny<CancellationToken>()), Times.Once);
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
        VerificarSetCache(ClaveMatricula + MatriculaNueva, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Never());
    }

    // ─────────────────────── Update sin foto: se conserva la actual ───────────────────────

    private static UpdateVehiculoDto CrearUpdateSinFoto(string matricula = Matricula)
    {
        var dto = CrearUpdateValido(matricula);
        dto.Foto = null;
        return dto;
    }

    [Test]
    public async Task Update_SinFoto_ConservaLaFotoActualSinSubirNiBorrarNada()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync((string _, VehiculoModel v) => v with { Id = VehiculoId });
        var dto = CrearUpdateSinFoto();
        dto.Kilometraje = 2500;

        // Act
        var resultado = await _service.Update(dto, VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.FotoRuta.Should().Be(FotoId);
        resultado.Value.Kilometraje.Should().Be(2500);
        _repository.Verify(r => r.Update(VehiculoId, It.Is<VehiculoModel>(m => m.FotoFk == FotoId)), Times.Once);
        _fotoService.Verify(s => s.Create(It.IsAny<FotoCreateDto>()), Times.Never);
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
    }

    [Test]
    public async Task Update_SinFotoYVehiculoLeidoSinNavegacion_ConservaLaClaveDeSuFoto()
    {
        // Arrange: si la lectura no trae la navegación Foto, se conserva igualmente su FotoFk.
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo() with { Foto = null });
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync((string _, VehiculoModel v) => v with { Id = VehiculoId });

        // Act
        var resultado = await _service.Update(CrearUpdateSinFoto(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.Update(VehiculoId, It.Is<VehiculoModel>(m => m.FotoFk == FotoId)), Times.Once);
    }

    [Test]
    public async Task Update_SinFotoYElRepositorioNoActualiza_DevuelveNoActualizableSinCompensar()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo() with { Activo = false });
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>())).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.Update(CrearUpdateSinFoto(), VehiculoId);

        // Assert: no se subió nada, así que no hay nada que deshacer; la foto actual no se toca.
        resultado.Error.Should().Be(VehiculoError.NoActualizable(VehiculoId));
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Update_SinFotoYElRepositorioLanza_PropagaSinCompensar()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ThrowsAsync(new InvalidOperationException("Fallo de persistencia"));

        // Act
        var accion = () => _service.Update(CrearUpdateSinFoto(), VehiculoId);

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
    }

    [Test]
    public async Task Update_SinFotoYElMapperRechaza_DevuelveElErrorSinCompensar()
    {
        // Arrange: validador permisivo para alcanzar la rama defensiva del mapper.
        var service = CrearServicio(updateValidator: ValidadorPermisivo<UpdateVehiculoValidator, UpdateVehiculoDto>());
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        var dto = CrearUpdateSinFoto() with { FechaUltimaRevision = "9999-01-01" };

        // Act
        var resultado = await service.Update(dto, VehiculoId);

        // Assert
        resultado.Error.Should().BeOfType<ValidationError>();
        _fotoService.Verify(s => s.Compensacion(It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<string>(), It.IsAny<VehiculoModel>()), Times.Never);
    }

    [Test]
    public async Task Update_SinFotoYCambioDeMatricula_InvalidaLasDosClavesDeCache()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _repository.Setup(r => r.ExistByMatricula(MatriculaNueva)).ReturnsAsync(false);
        _repository.Setup(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()))
            .ReturnsAsync((string _, VehiculoModel v) => v with { Id = VehiculoId });

        // Act
        var resultado = await _service.Update(CrearUpdateSinFoto(MatriculaNueva), VehiculoId);

        // Assert
        resultado.Value.Matricula.Should().Be(MatriculaNueva);
        resultado.Value.FotoRuta.Should().Be(FotoId);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + MatriculaNueva, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Update_LaCacheFalla_DevuelveExitoPorqueElCambioYaEstaGuardado()
    {
        // Arrange
        PrepararUpdateCorrecto();
        CacheCaida();

        // Act
        var resultado = await _service.Update(CrearUpdateValido(), VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Id.Should().Be(VehiculoId);
        _repository.Verify(r => r.Update(VehiculoId, It.IsAny<VehiculoModel>()), Times.Once);
    }

    // ───────────────────────────── SoftDelete ─────────────────────────────

    [Test]
    public async Task SoftDelete_CuandoElVehiculoNoExiste_Devuelve404SinConsultarNadaMas()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync((VehiculoModel?)null);

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NotFoundVehiculo(VehiculoId));
        _tallerService.Verify(s => s.TienePartesAbiertosAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _transactionsService.Verify(t => t.SoftDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerificarCacheIntacta();
    }

    [TestCase(EstadoVehiculo.Reservado)]
    [TestCase(EstadoVehiculo.EnAlquiler)]
    [TestCase(EstadoVehiculo.Mantenimiento)]
    [TestCase(EstadoVehiculo.Retirado)]
    public async Task SoftDelete_VehiculoNoDisponible_DevuelveNoDisponibleParaBaja(EstadoVehiculo estado)
    {
        // Arrange
        var vehiculo = CrearModelo();
        vehiculo.CambiarEstadoMapper(estado);
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(vehiculo);

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.NoDisponibleParaBaja(estado));
        _tallerService.Verify(s => s.TienePartesAbiertosAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _transactionsService.Verify(t => t.SoftDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task SoftDelete_FallaLaConsultaDelTaller_PropagaElErrorSinDarDeBaja()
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
        _reservaRepository.Verify(r => r.VehiculoTieneReservasVivasAsync(It.IsAny<string>(), It.IsAny<Guid?>()), Times.Never);
        _transactionsService.Verify(t => t.SoftDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerificarCacheIntacta();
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
        _transactionsService.Verify(t => t.SoftDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task SoftDelete_ConReservasVivas_Devuelve409SinDarDeBaja()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _reservaRepository.Setup(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null)).ReturnsAsync(true);

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(VehiculoError.VehiculoConReservasVivas(VehiculoId));
        resultado.Error.ToHttpResult().Should().BeOfType<ConflictObjectResult>();
        _transactionsService.Verify(t => t.SoftDeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task SoftDelete_LaTransaccionFalla_PropagaElErrorSinTocarLaCache()
    {
        // Arrange: otro proceso cambió el estado entre las validaciones y la baja.
        var error = VehiculoError.NoDisponibleParaBaja(EstadoVehiculo.Reservado);
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _transactionsService.Setup(t => t.SoftDeleteAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<bool, DomainError>(error));

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Error.Should().Be(error);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task SoftDelete_CuandoSeDaDeBaja_InvalidaLaCachePorIdYMatricula()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _transactionsService.Setup(t => t.SoftDeleteAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.Value.Should().BeTrue();
        _reservaRepository.Verify(r => r.VehiculoTieneReservasVivasAsync(VehiculoId, null), Times.Once);
        _transactionsService.Verify(t => t.SoftDeleteAsync(VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _repository.Verify(r => r.SoftDelete(It.IsAny<string>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task SoftDelete_LaCacheFalla_DevuelveExitoPorqueLaBajaYaEstaGuardada()
    {
        // Arrange
        _repository.Setup(r => r.GetById(VehiculoId)).ReturnsAsync(CrearModelo());
        _transactionsService.Setup(t => t.SoftDeleteAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));
        CacheCaida();

        // Act
        var resultado = await _service.SoftDelete(VehiculoId);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeTrue();
    }

    // ───────────────────────────── Restore ─────────────────────────────

    [Test]
    public async Task Restore_LaTransaccionFalla_PropagaElErrorSinTocarLaCache()
    {
        // Arrange
        var error = VehiculoError.NoRetiradoParaRestaurar(EstadoVehiculo.Disponible);
        _transactionsService.Setup(t => t.RestoreAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure<VehiculoModel, DomainError>(error));

        // Act
        var resultado = await _service.Restore(VehiculoId);

        // Assert
        resultado.Error.Should().Be(error);
        VerificarCacheIntacta();
    }

    [Test]
    public async Task Restore_CuandoTodoEsCorrecto_GuardaElDtoEnCachePorIdYMatricula()
    {
        // Arrange
        _transactionsService.Setup(t => t.RestoreAsync(VehiculoId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<VehiculoModel, DomainError>(CrearModelo()));

        // Act
        var resultado = await _service.Restore(VehiculoId);

        // Assert
        resultado.Value.Should().BeEquivalentTo(CrearDto());
        _cache.Verify(c => c.RemoveAsync(ClaveVehiculo + VehiculoId, It.IsAny<CancellationToken>()), Times.Once);
        _cache.Verify(c => c.RemoveAsync(ClaveMatricula + Matricula, It.IsAny<CancellationToken>()), Times.Once);
        VerificarSetCache(ClaveVehiculo + VehiculoId, Times.Once());
        VerificarSetCache(ClaveMatricula + Matricula, Times.Once());
    }
}
