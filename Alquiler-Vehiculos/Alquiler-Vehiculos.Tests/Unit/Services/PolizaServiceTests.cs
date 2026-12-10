using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Poliza;
using Alquiler_Vehiculos.Mappers.Poliza;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Services.Poliza;
using Alquiler_Vehiculos.Validators.Poliza;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Unit.Services;

[TestFixture]
[Category("Unit")]
public class PolizaServiceTests {
    private Mock<IPolizaRepository> _repository = null!;
    private Mock<ICacheService> _cache = null!;
    private PolizaService _service = null!;
    private static readonly Guid Id = Guid.Parse("c5ad71bb-745a-45b2-bfd1-99580d435d26");
    private static string Key => "poliza:" + Id;
    private static PolizaModel Poliza() => new() { Id = Id, Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.5m, Activo = true };
    private static UpdatePolizaDto Cambio() => new() { Nombre = "Nueva cobertura", Descripcion = "Descripción nueva", IncrementoDiario = 9m, Activo = true };

    [SetUp]
    public void SetUp() {
        _repository = new Mock<IPolizaRepository>();
        _cache = new Mock<ICacheService>();
        _service = new PolizaService(_repository.Object, _cache.Object, new CreatePolizaValidator(), new UpdatePolizaValidator(), NullLogger<PolizaService>.Instance);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetAll_ConYSinDatos_MapeaLaColeccion(bool vacia) {
        // Arrange
        PolizaModel[] datos = vacia ? [] : [Poliza(), Poliza() with { Id = Guid.NewGuid(), Activo = false }];
        _repository.Setup(r => r.GetAll()).ReturnsAsync(datos);
        // Act
        var resultado = await _service.GetAll();
        // Assert
        resultado.Should().BeEquivalentTo(datos.Select(p => p.ToDto()));
        _repository.Verify(r => r.GetAll(), Times.Once);
        _cache.Verify(c => c.GetAsync<PolizaDto>(It.IsAny<string>(), default), Times.Never);
    }

    [Test]
    public async Task GetById_EnCache_NoConsultaRepositorio() {
        // Arrange
        var dto = Poliza().ToDto();
        _cache.Setup(c => c.GetAsync<PolizaDto>(Key, default)).ReturnsAsync(dto);
        // Act
        var resultado = await _service.GetById(Id);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeSameAs(dto);
        _cache.Verify(c => c.GetAsync<PolizaDto>(Key, default), Times.Once);
        _cache.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<PolizaDto>(), null, null, default), Times.Never);
        _repository.Verify(r => r.GetById(Id), Times.Never);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task GetById_SinCache_DevuelveDtoOErrorConcreto(bool existe) {
        // Arrange
        _repository.Setup(r => r.GetById(Id)).ReturnsAsync(existe ? Poliza() : null);
        // Act
        var resultado = await _service.GetById(Id);
        // Assert
        resultado.IsSuccess.Should().Be(existe);
        if (existe) resultado.Value.Should().BeEquivalentTo(Poliza().ToDto());
        else resultado.Error.Should().Be(PolizaError.NotFoundPoliza(Id));
        _repository.Verify(r => r.GetById(Id), Times.Once);
        _cache.Verify(c => c.GetAsync<PolizaDto>(Key, default), Times.Once);
        _cache.Verify(c => c.SetAsync(Key, It.Is<PolizaDto>(p => p.Id == Id && p.IncrementoDiario == 7.5m), null, null, default), existe ? Times.Once() : Times.Never());
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Create_DatosValidos_GuardaModeloYDevuelveDto(bool activa) {
        // Arrange
        var dto = new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.5m, Activo = activa };
        _repository.Setup(r => r.Create(It.IsAny<PolizaModel>())).ReturnsAsync((PolizaModel p) => p);
        // Act
        var resultado = await _service.Create(dto);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Id.Should().NotBe(Guid.Empty);
        resultado.Value.Should().BeEquivalentTo(new PolizaDto { Id = resultado.Value.Id, Nombre = dto.Nombre, Descripcion = dto.Descripcion, IncrementoDiario = dto.IncrementoDiario, IsActivo = activa });
        _repository.Verify(r => r.Create(It.Is<PolizaModel>(p => p.Nombre == dto.Nombre && p.Descripcion == dto.Descripcion && p.IncrementoDiario == 7.5m && p.Activo == activa && !p.EsBasica && !p.IsDeleted)), Times.Once);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), default), Times.Never);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Guardar_DatosInvalidos_NoConsultaNiPersiste(bool actualizar) {
        // Arrange
        var alta = new CreatePolizaDto { IncrementoDiario = -1m };
        var cambio = new UpdatePolizaDto { IncrementoDiario = -1m };
        // Act
        var resultado = actualizar ? await _service.Update(cambio, Id) : await _service.Create(alta);
        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().BeOfType<ValidationError>().Which.ValidationErrors.Keys.Should().BeEquivalentTo("Nombre", "Descripcion", "IncrementoDiario");
        _repository.Verify(r => r.GetById(It.IsAny<Guid>()), Times.Never);
        _repository.Verify(r => r.Create(It.IsAny<PolizaModel>()), Times.Never);
        _repository.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<PolizaModel>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(It.IsAny<string>(), default), Times.Never);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Update_NoExisteAntesOAlGuardar_NoInvalidaCache(bool desaparece) {
        // Arrange
        _repository.Setup(r => r.GetById(Id)).ReturnsAsync(desaparece ? Poliza() : null);
        _repository.Setup(r => r.Update(Id, It.IsAny<PolizaModel>())).ReturnsAsync((PolizaModel?)null);
        // Act
        var resultado = await _service.Update(Cambio(), Id);
        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().Be(PolizaError.NotFoundPoliza(Id));
        _repository.Verify(r => r.GetById(Id), Times.Once);
        _repository.Verify(r => r.Update(Id, It.IsAny<PolizaModel>()), desaparece ? Times.Once() : Times.Never());
        _cache.Verify(c => c.RemoveAsync(Key, default), Times.Never);
    }

    [TestCase(false, 0)]
    [TestCase(true, 1)]
    [TestCase(false, 1)]
    public async Task Update_BasicaConCambioProhibido_NoGuarda(bool activa, int incremento) {
        // Arrange
        _repository.Setup(r => r.GetById(Id)).ReturnsAsync(Poliza() with { EsBasica = true, IncrementoDiario = 0m });
        var dto = Cambio() with { Activo = activa, IncrementoDiario = incremento };
        // Act
        var resultado = await _service.Update(dto, Id);
        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().Be(PolizaError.PolizaBasicaProtegida());
        _repository.Verify(r => r.GetById(Id), Times.Once);
        _repository.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<PolizaModel>()), Times.Never);
        _cache.Verify(c => c.RemoveAsync(Key, default), Times.Never);
    }

    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public async Task Update_CambioPermitido_ConservaMetadatosEInvalidaCache(bool basica, bool activa) {
        // Arrange
        var existente = Poliza() with { EsBasica = basica, IncrementoDiario = 0m };
        var dto = Cambio() with { Activo = activa, IncrementoDiario = basica ? 0m : 9m };
        _repository.Setup(r => r.GetById(Id)).ReturnsAsync(existente);
        _repository.Setup(r => r.Update(Id, It.IsAny<PolizaModel>())).ReturnsAsync((Guid _, PolizaModel p) => p);
        // Act
        var resultado = await _service.Update(dto, Id);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeEquivalentTo(new PolizaDto { Id = Id, Nombre = dto.Nombre, Descripcion = dto.Descripcion, IncrementoDiario = dto.IncrementoDiario, IsActivo = activa });
        _repository.Verify(r => r.GetById(Id), Times.Once);
        _repository.Verify(r => r.Update(Id, It.Is<PolizaModel>(p => p.Id == Id && p.EsBasica == basica && p.CreatedAt == existente.CreatedAt && p.IsDeleted == existente.IsDeleted && p.Nombre == dto.Nombre && p.Descripcion == dto.Descripcion && p.IncrementoDiario == dto.IncrementoDiario && p.Activo == activa)), Times.Once);
        _cache.Verify(c => c.RemoveAsync(Key, default), Times.Once);
    }

    [TestCase("ausente")]
    [TestCase("eliminada")]
    [TestCase("basica")]
    [TestCase("fallo")]
    [TestCase("correcta")]
    public async Task SoftDelete_DistintosEstados_RespetaProteccionYCache(string estado) {
        // Arrange
        var poliza = Poliza() with { IsDeleted = estado == "eliminada", EsBasica = estado == "basica" };
        _repository.Setup(r => r.GetById(Id)).ReturnsAsync(estado == "ausente" ? null : poliza);
        _repository.Setup(r => r.SoftDelete(Id)).ReturnsAsync(estado == "correcta");
        // Act
        var resultado = await _service.SoftDelete(Id);
        // Assert
        resultado.IsSuccess.Should().Be(estado == "correcta");
        if (resultado.IsSuccess) resultado.Value.Should().BeTrue();
        else resultado.Error.Should().Be(estado switch { "basica" => PolizaError.PolizaBasicaProtegida(), "fallo" => PolizaError.BorradoError(), _ => (DomainError)PolizaError.NotFoundPoliza(Id) });
        _repository.Verify(r => r.GetById(Id), Times.Once);
        _repository.Verify(r => r.SoftDelete(Id), estado is "fallo" or "correcta" ? Times.Once() : Times.Never());
        _cache.Verify(c => c.RemoveAsync(Key, default), estado == "correcta" ? Times.Once() : Times.Never());
    }
}
