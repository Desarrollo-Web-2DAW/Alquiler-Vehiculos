using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Services.Reservas.Extra;
using Alquiler_Vehiculos.Validators.Reservas.Extra;
using FluentAssertions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Reservas;

/// <summary>
/// Tests unitarios del servicio de extras con el repositorio y la caché simulados.
/// Requisitos cubiertos: RF-24.
/// </summary>
[Category("Unit")]
public class ExtraServiceTests {
    protected Mock<IExtraRepository> RepositorioMock = null!;
    protected Mock<ICacheService> CacheMock = null!;
    protected ExtraService Servicio = null!;

    [SetUp]
    public void SetUp() {
        RepositorioMock = new Mock<IExtraRepository>();
        CacheMock = new Mock<ICacheService>();
        Servicio = new ExtraService(
            RepositorioMock.Object,
            CacheMock.Object,
            new CreateExtraValidator(),
            new UpdateExtraValidator());
    }

    protected static Extra NuevoExtra(string nombre = "Silla infantil", bool activo = true) => new(
        Guid.NewGuid(),
        nombre,
        "Asiento homologado para niños de 9 a 18 kg",
        6.50m,
        activo,
        new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
        null,
        activo ? null : new DateTime(2026, 12, 1, 18, 0, 0, DateTimeKind.Utc));

    [TestFixture]
    public class GetAll : ExtraServiceTests {
        /// <summary>
        /// Dado un repositorio con extras activos, cuando se piden todos,
        /// entonces se devuelven todos como DTO.
        /// </summary>
        [Test]
        public async Task GetAll_HayExtras_DevuelveTodosComoDto() {
            // Arrange
            RepositorioMock
                .Setup(r => r.GetAll())
                .ReturnsAsync(new List<Extra> { NuevoExtra("Silla infantil"), NuevoExtra("Navegador GPS") });

            // Act
            var resultado = (await Servicio.GetAll()).ToList();

            // Assert
            resultado.Should().HaveCount(2);
            resultado.Select(e => e.Nombre).Should().Contain(new[] { "Silla infantil", "Navegador GPS" });
        }

        /// <summary>
        /// Dado un repositorio sin extras, cuando se piden todos,
        /// entonces se devuelve una lista vacía.
        /// </summary>
        [Test]
        public async Task GetAll_SinExtras_DevuelveListaVacia() {
            // Arrange
            RepositorioMock
                .Setup(r => r.GetAll())
                .ReturnsAsync(new List<Extra>());

            // Act
            var resultado = await Servicio.GetAll();

            // Assert
            resultado.Should().BeEmpty();
        }
    }

    [TestFixture]
    public class GetById : ExtraServiceTests {
        /// <summary>
        /// Dado un extra activo, cuando se busca por su identificador,
        /// entonces se devuelve su DTO.
        /// </summary>
        [Test]
        public async Task GetById_ExtraActivo_DevuelveElExtra() {
            // Arrange
            var extra = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(extra.Id)).ReturnsAsync(extra);

            // Act
            var resultado = await Servicio.GetById(extra.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Id.Should().Be(extra.Id);
            resultado.Value.Nombre.Should().Be("Silla infantil");
        }

        /// <summary>
        /// Dado un identificador que no existe, cuando se busca,
        /// entonces devuelve un error de no encontrado.
        /// </summary>
        [Test]
        public async Task GetById_NoExiste_DevuelveNotFound() {
            // Arrange
            RepositorioMock.Setup(r => r.GetById(It.IsAny<Guid>())).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.GetById(Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            resultado.Error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
        }

        /// <summary>
        /// Dado un extra dado de baja, cuando se busca por su identificador,
        /// entonces devuelve un conflicto de extra inactivo.
        /// </summary>
        [Test]
        public async Task GetById_ExtraDadoDeBaja_DevuelveConflict() {
            // Arrange
            var extra = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.GetById(extra.Id)).ReturnsAsync(extra);

            // Act
            var resultado = await Servicio.GetById(extra.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_YA_INACTIVO");
        }
    }

    [TestFixture]
    public class GetByNombre : ExtraServiceTests {
        /// <summary>
        /// Dado un extra activo, cuando se busca por su nombre,
        /// entonces se devuelve su DTO.
        /// </summary>
        [Test]
        public async Task GetByNombre_ExtraActivo_DevuelveElExtra() {
            // Arrange
            var extra = NuevoExtra("Navegador GPS");
            RepositorioMock.Setup(r => r.GetByNombre("Navegador GPS")).ReturnsAsync(extra);

            // Act
            var resultado = await Servicio.GetByNombre("Navegador GPS");

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Nombre.Should().Be("Navegador GPS");
        }

        /// <summary>
        /// Dado un nombre que no existe, cuando se busca,
        /// entonces devuelve un error de no encontrado.
        /// </summary>
        [Test]
        public async Task GetByNombre_NoExiste_DevuelveNotFound() {
            // Arrange
            RepositorioMock.Setup(r => r.GetByNombre(It.IsAny<string>())).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.GetByNombre("Remolque");

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            resultado.Error.Code.Should().Be("EXTRA_NO_ENCONTRADO");
        }

        /// <summary>
        /// Dado un extra dado de baja, cuando se busca por su nombre,
        /// entonces devuelve un conflicto de extra inactivo.
        /// </summary>
        [Test]
        public async Task GetByNombre_ExtraDadoDeBaja_DevuelveConflict() {
            // Arrange
            var extra = NuevoExtra("Navegador GPS", activo: false);
            RepositorioMock.Setup(r => r.GetByNombre("Navegador GPS")).ReturnsAsync(extra);

            // Act
            var resultado = await Servicio.GetByNombre("Navegador GPS");

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_YA_INACTIVO");
        }
    }

    [TestFixture]
    public class GetAllHistory : ExtraServiceTests {
        /// <summary>
        /// Dado un histórico con extras activos y dados de baja, cuando se pide,
        /// entonces se devuelven todos, también los de baja.
        /// </summary>
        [Test]
        public async Task GetAllHistory_ActivosYDeBaja_DevuelveTodos() {
            // Arrange
            RepositorioMock
                .Setup(r => r.GetHistorico())
                .ReturnsAsync(new List<Extra> { NuevoExtra("Silla infantil"), NuevoExtra("Remolque", activo: false) });

            // Act
            var resultado = await Servicio.GetAllHistory();

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Should().HaveCount(2);
            resultado.Value.Should().Contain(e => e.Nombre == "Remolque" && !e.IsActive);
        }
    }

    [TestFixture]
    public class Create : ExtraServiceTests {
        private static CreateExtraDto AltaValida() => new(
            "Portabicicletas",
            "Soporte trasero para dos bicicletas",
            9.90m);

        /// <summary>
        /// Dado un alta válida con un nombre libre, cuando se crea,
        /// entonces se guarda activa y se devuelve su DTO.
        /// </summary>
        [Test]
        public async Task Create_DatosValidos_GuardaYDevuelveElExtra() {
            // Arrange
            RepositorioMock
                .Setup(r => r.ExistsByNombre("Portabicicletas", null))
                .ReturnsAsync(false);
            RepositorioMock
                .Setup(r => r.Create(It.IsAny<Extra>()))
                .ReturnsAsync((Extra e) => e with { Id = Guid.NewGuid() });

            // Act
            var resultado = await Servicio.Create(AltaValida());

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Nombre.Should().Be("Portabicicletas");
            resultado.Value.IsActive.Should().BeTrue();
            RepositorioMock.Verify(
                r => r.Create(It.Is<Extra>(e => e.Nombre == "Portabicicletas" && e.PrecioBaseDia == 9.90m)),
                Times.Once);
        }

        /// <summary>
        /// Dado un alta con datos no válidos, cuando se crea,
        /// entonces devuelve un error de validación y no consulta ni guarda nada.
        /// </summary>
        [Test]
        public async Task Create_DatosNoValidos_DevuelveValidationErrorYNoToca() {
            // Arrange
            var dto = AltaValida() with { Nombre = "" };

            // Act
            var resultado = await Servicio.Create(dto);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ValidationError>();
            RepositorioMock.Verify(r => r.ExistsByNombre(It.IsAny<string>(), It.IsAny<Guid?>()), Times.Never);
            RepositorioMock.Verify(r => r.Create(It.IsAny<Extra>()), Times.Never);
        }

        /// <summary>
        /// Dado un alta con un nombre que ya existe, cuando se crea,
        /// entonces devuelve un conflicto y no guarda nada.
        /// </summary>
        [Test]
        public async Task Create_NombreYaExiste_DevuelveConflictYNoGuarda() {
            // Arrange
            RepositorioMock
                .Setup(r => r.ExistsByNombre("Portabicicletas", null))
                .ReturnsAsync(true);

            // Act
            var resultado = await Servicio.Create(AltaValida());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_NOMBRE_DUPLICADO");
            RepositorioMock.Verify(r => r.Create(It.IsAny<Extra>()), Times.Never);
        }
    }

    [TestFixture]
    public class Update : ExtraServiceTests {
        private static UpdateExtraDto ModificacionValida() => new(
            "Silla infantil isofix",
            "Asiento con anclaje isofix para niños de 9 a 18 kg",
            7.25m);

        /// <summary>
        /// Dado un extra activo y una modificación válida, cuando se actualiza,
        /// entonces se guardan los datos nuevos y se limpia su caché.
        /// </summary>
        [Test]
        public async Task Update_DatosValidos_ActualizaYLimpiaLaCache() {
            // Arrange
            var existente = NuevoExtra("Silla infantil");
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock
                .Setup(r => r.ExistsByNombre("Silla infantil isofix", existente.Id))
                .ReturnsAsync(false);
            RepositorioMock
                .Setup(r => r.Update(existente.Id, It.IsAny<Extra>()))
                .ReturnsAsync((Guid id, Extra e) => e);

            // Act
            var resultado = await Servicio.Update(ModificacionValida(), existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.Nombre.Should().Be("Silla infantil isofix");
            resultado.Value.PrecioBaseDia.Should().Be(7.25m);
            RepositorioMock.Verify(
                r => r.Update(existente.Id, It.Is<Extra>(e => e.Nombre == "Silla infantil isofix" && e.PrecioBaseDia == 7.25m)),
                Times.Once);
            CacheMock.Verify(c => c.RemoveAsync("extra:" + existente.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>
        /// Dada una modificación que solo cambia mayúsculas del nombre, cuando se actualiza,
        /// entonces no comprueba duplicados, porque es el mismo extra.
        /// </summary>
        [Test]
        public async Task Update_MismoNombreConOtrasMayusculas_NoCompruebaDuplicados() {
            // Arrange
            var existente = NuevoExtra("Silla infantil");
            var dto = ModificacionValida() with { Nombre = "SILLA INFANTIL" };
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock
                .Setup(r => r.Update(existente.Id, It.IsAny<Extra>()))
                .ReturnsAsync((Guid id, Extra e) => e);

            // Act
            var resultado = await Servicio.Update(dto, existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            RepositorioMock.Verify(r => r.ExistsByNombre(It.IsAny<string>(), It.IsAny<Guid?>()), Times.Never);
        }

        /// <summary>
        /// Dada una modificación con datos no válidos, cuando se actualiza,
        /// entonces devuelve un error de validación y no consulta ni guarda nada.
        /// </summary>
        [Test]
        public async Task Update_DatosNoValidos_DevuelveValidationErrorYNoToca() {
            // Arrange
            var dto = ModificacionValida() with { PrecioBaseDia = 0m };

            // Act
            var resultado = await Servicio.Update(dto, Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ValidationError>();
            RepositorioMock.Verify(r => r.GetById(It.IsAny<Guid>()), Times.Never);
            RepositorioMock.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Extra>()), Times.Never);
        }

        /// <summary>
        /// Dado un identificador que no existe, cuando se actualiza,
        /// entonces devuelve no encontrado y no guarda nada.
        /// </summary>
        [Test]
        public async Task Update_NoExiste_DevuelveNotFoundYNoGuarda() {
            // Arrange
            RepositorioMock.Setup(r => r.GetById(It.IsAny<Guid>())).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.Update(ModificacionValida(), Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            RepositorioMock.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Extra>()), Times.Never);
        }

        /// <summary>
        /// Dado un extra dado de baja, cuando se actualiza,
        /// entonces devuelve un conflicto de extra inactivo y no guarda nada.
        /// </summary>
        [Test]
        public async Task Update_ExtraDadoDeBaja_DevuelveConflictYNoGuarda() {
            // Arrange
            var existente = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);

            // Act
            var resultado = await Servicio.Update(ModificacionValida(), existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_YA_INACTIVO");
            RepositorioMock.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Extra>()), Times.Never);
        }

        /// <summary>
        /// Dada una modificación con el nombre de otro extra, cuando se actualiza,
        /// entonces devuelve un conflicto de nombre duplicado y no guarda nada.
        /// </summary>
        [Test]
        public async Task Update_NombreDeOtroExtra_DevuelveConflictYNoGuarda() {
            // Arrange
            var existente = NuevoExtra("Silla infantil");
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock
                .Setup(r => r.ExistsByNombre("Silla infantil isofix", existente.Id))
                .ReturnsAsync(true);

            // Act
            var resultado = await Servicio.Update(ModificacionValida(), existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_NOMBRE_DUPLICADO");
            RepositorioMock.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Extra>()), Times.Never);
        }

        /// <summary>
        /// Dado que el repositorio no consigue actualizar, cuando se actualiza,
        /// entonces devuelve no encontrado y no limpia la caché.
        /// </summary>
        [Test]
        public async Task Update_RepositorioNoActualiza_DevuelveNotFoundYNoLimpiaCache() {
            // Arrange
            var existente = NuevoExtra("Silla infantil");
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock
                .Setup(r => r.ExistsByNombre(It.IsAny<string>(), It.IsAny<Guid?>()))
                .ReturnsAsync(false);
            RepositorioMock
                .Setup(r => r.Update(existente.Id, It.IsAny<Extra>()))
                .ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.Update(ModificacionValida(), existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            CacheMock.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [TestFixture]
    public class SoftDelete : ExtraServiceTests {
        /// <summary>
        /// Dado un extra activo, cuando se da de baja,
        /// entonces se marca como baja lógica y se limpia su caché.
        /// </summary>
        [Test]
        public async Task SoftDelete_ExtraActivo_DaDeBajaYLimpiaLaCache() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.SoftDelete(existente.Id)).ReturnsAsync(true);

            // Act
            var resultado = await Servicio.SoftDelete(existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            RepositorioMock.Verify(r => r.SoftDelete(existente.Id), Times.Once);
            CacheMock.Verify(c => c.RemoveAsync("extra:" + existente.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>
        /// Dado un identificador que no existe, cuando se da de baja,
        /// entonces devuelve no encontrado y no borra nada.
        /// </summary>
        [Test]
        public async Task SoftDelete_NoExiste_DevuelveNotFoundYNoBorra() {
            // Arrange
            RepositorioMock.Setup(r => r.GetById(It.IsAny<Guid>())).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.SoftDelete(Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            RepositorioMock.Verify(r => r.SoftDelete(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado un extra que ya está de baja, cuando se da de baja otra vez,
        /// entonces devuelve un conflicto de extra inactivo y no borra nada.
        /// </summary>
        [Test]
        public async Task SoftDelete_YaDeBaja_DevuelveConflictYNoBorra() {
            // Arrange
            var existente = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);

            // Act
            var resultado = await Servicio.SoftDelete(existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_YA_INACTIVO");
            RepositorioMock.Verify(r => r.SoftDelete(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado que el repositorio no consigue dar de baja, cuando se da de baja,
        /// entonces devuelve un error de borrado y no limpia la caché.
        /// </summary>
        [Test]
        public async Task SoftDelete_RepositorioFalla_DevuelveErrorDeBorrado() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.SoftDelete(existente.Id)).ReturnsAsync(false);

            // Act
            var resultado = await Servicio.SoftDelete(existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<BusinessRuleError>();
            resultado.Error.Code.Should().Be("BORRADO_EXTRA");
            CacheMock.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [TestFixture]
    public class HardDelete : ExtraServiceTests {
        /// <summary>
        /// Dado un extra sin reservas, cuando se borra del todo,
        /// entonces se elimina de la base de datos y se limpia su caché.
        /// </summary>
        [Test]
        public async Task HardDelete_SinReservas_EliminaYLimpiaLaCache() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.ExtraTieneReservasReferenciadas(existente.Id)).ReturnsAsync(false);
            RepositorioMock.Setup(r => r.HardDelete(existente.Id)).ReturnsAsync(true);

            // Act
            var resultado = await Servicio.HardDelete(existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            RepositorioMock.Verify(r => r.HardDelete(existente.Id), Times.Once);
            CacheMock.Verify(c => c.RemoveAsync("extra:" + existente.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>
        /// Dado un extra activo que aparece en reservas, cuando se borra del todo,
        /// entonces no se elimina: se hace una baja lógica en su lugar.
        /// </summary>
        [Test]
        public async Task HardDelete_ActivoConReservas_HaceBajaLogicaEnSuLugar() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.ExtraTieneReservasReferenciadas(existente.Id)).ReturnsAsync(true);
            RepositorioMock.Setup(r => r.SoftDelete(existente.Id)).ReturnsAsync(true);

            // Act
            var resultado = await Servicio.HardDelete(existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            RepositorioMock.Verify(r => r.SoftDelete(existente.Id), Times.Once);
            RepositorioMock.Verify(r => r.HardDelete(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado un extra de baja que aparece en reservas, cuando se borra del todo,
        /// entonces devuelve un conflicto y no borra nada.
        /// </summary>
        [Test]
        public async Task HardDelete_DeBajaConReservas_DevuelveConflictYNoBorra() {
            // Arrange
            var existente = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.ExtraTieneReservasReferenciadas(existente.Id)).ReturnsAsync(true);

            // Act
            var resultado = await Servicio.HardDelete(existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_TIENE_RESERVAS_REFERENCIADAS");
            RepositorioMock.Verify(r => r.HardDelete(It.IsAny<Guid>()), Times.Never);
            RepositorioMock.Verify(r => r.SoftDelete(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado un identificador que no existe, cuando se borra del todo,
        /// entonces devuelve no encontrado y ni siquiera mira las reservas.
        /// </summary>
        [Test]
        public async Task HardDelete_NoExiste_DevuelveNotFoundYNoBorra() {
            // Arrange
            RepositorioMock.Setup(r => r.GetById(It.IsAny<Guid>())).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.HardDelete(Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            RepositorioMock.Verify(r => r.ExtraTieneReservasReferenciadas(It.IsAny<Guid>()), Times.Never);
            RepositorioMock.Verify(r => r.HardDelete(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado que el repositorio no consigue borrar, cuando se borra del todo,
        /// entonces devuelve un error de borrado y no limpia la caché.
        /// </summary>
        [Test]
        public async Task HardDelete_RepositorioFalla_DevuelveErrorDeBorrado() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.GetById(existente.Id)).ReturnsAsync(existente);
            RepositorioMock.Setup(r => r.ExtraTieneReservasReferenciadas(existente.Id)).ReturnsAsync(false);
            RepositorioMock.Setup(r => r.HardDelete(existente.Id)).ReturnsAsync(false);

            // Act
            var resultado = await Servicio.HardDelete(existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<BusinessRuleError>();
            resultado.Error.Code.Should().Be("BORRADO_EXTRA");
            CacheMock.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    [TestFixture]
    public class Restore : ExtraServiceTests {
        /// <summary>
        /// Dado un extra de baja, cuando se restaura,
        /// entonces vuelve a estar activo y se limpia su caché.
        /// </summary>
        [Test]
        public async Task Restore_ExtraDeBaja_LoReactivaYLimpiaLaCache() {
            // Arrange
            var existente = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.ExistById(existente.Id)).ReturnsAsync(true);
            RepositorioMock
                .Setup(r => r.Restore(existente.Id))
                .ReturnsAsync(existente with { IsActive = true, DeletedAt = null });

            // Act
            var resultado = await Servicio.Restore(existente.Id);

            // Assert
            resultado.IsSuccess.Should().BeTrue();
            resultado.Value.IsActive.Should().BeTrue();
            resultado.Value.DeletedAt.Should().BeNull();
            CacheMock.Verify(c => c.RemoveAsync("extra:" + existente.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>
        /// Dado un extra de baja, cuando se restaura,
        /// entonces no lo busca con GetById, que solo ve los extras activos.
        /// </summary>
        [Test]
        public async Task Restore_ExtraDeBaja_NoUsaLaBusquedaDeActivos() {
            // Arrange
            var existente = NuevoExtra(activo: false);
            RepositorioMock.Setup(r => r.ExistById(existente.Id)).ReturnsAsync(true);
            RepositorioMock
                .Setup(r => r.Restore(existente.Id))
                .ReturnsAsync(existente with { IsActive = true, DeletedAt = null });

            // Act
            await Servicio.Restore(existente.Id);

            // Assert
            RepositorioMock.Verify(r => r.GetById(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado un identificador que no existe, cuando se restaura,
        /// entonces devuelve no encontrado y no restaura nada.
        /// </summary>
        [Test]
        public async Task Restore_NoExiste_DevuelveNotFoundYNoRestaura() {
            // Arrange
            RepositorioMock.Setup(r => r.ExistById(It.IsAny<Guid>())).ReturnsAsync(false);

            // Act
            var resultado = await Servicio.Restore(Guid.NewGuid());

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<NotFoundError>();
            RepositorioMock.Verify(r => r.Restore(It.IsAny<Guid>()), Times.Never);
        }

        /// <summary>
        /// Dado un extra que ya está activo, cuando se restaura,
        /// entonces devuelve un conflicto de extra ya activo y no limpia la caché.
        /// </summary>
        [Test]
        public async Task Restore_YaActivo_DevuelveConflictYNoLimpiaCache() {
            // Arrange
            var existente = NuevoExtra();
            RepositorioMock.Setup(r => r.ExistById(existente.Id)).ReturnsAsync(true);
            RepositorioMock.Setup(r => r.Restore(existente.Id)).ReturnsAsync((Extra?)null);

            // Act
            var resultado = await Servicio.Restore(existente.Id);

            // Assert
            resultado.IsFailure.Should().BeTrue();
            resultado.Error.Should().BeOfType<ConflictError>();
            resultado.Error.Code.Should().Be("EXTRA_YA_ACTIVO");
            CacheMock.Verify(c => c.RemoveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
