using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Poliza;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Services.Poliza;
using Alquiler_Vehiculos.Validators.Poliza;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Testcontainers.Redis;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Integration.Poliza;

[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class PolizaServiceIntegrationTests : PolizaIntegrationTestBase {
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private ConnectionMultiplexer? _connection;
    private ICacheService _cache = null!;

    [OneTimeSetUp]
    public async Task ArrancarRedis() {
        try {
            await _redis.StartAsync();
            _connection = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
            _cache = new LruCacheService(new RedisCacheStore(_connection), Options.Create(new CacheOptions()), TimeProvider.System, NullLogger<LruCacheService>.Instance);
        } catch {
            _connection?.Dispose();
            await _redis.DisposeAsync();
            throw;
        }
    }

    [SetUp]
    public async Task LimpiarCache() => await _cache.ClearAsync();

    [OneTimeTearDown]
    public async Task EliminarRedis() {
        try { _connection?.Dispose(); }
        finally { await _redis.DisposeAsync(); }
    }

    private PolizaService Servicio(Alquiler_Vehiculos.Data.Context.PostgreDbContext db) =>
        new(new PolizaRepository(db, NullLogger<PolizaRepository>.Instance), _cache, new CreatePolizaValidator(), new UpdatePolizaValidator(), NullLogger<PolizaService>.Instance);

    private async Task<PolizaDto> CrearPoliza() {
        await using var db = CrearContexto();
        var resultado = await Servicio(db).Create(new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.25m });
        resultado.IsSuccess.Should().BeTrue();
        return resultado.Value;
    }

    [Test]
    public async Task Create_DatosValidos_PersisteSinInventarUnaBasica() {
        // Arrange
        await using var db = CrearContexto();
        var service = Servicio(db);
        var dto = new CreatePolizaDto { Nombre = "Básica", Descripcion = "El nombre no determina la marca", IncrementoDiario = 0m };
        // Act
        var resultado = await service.Create(dto);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync();
        guardada.Id.Should().Be(resultado.Value.Id).And.NotBe(Guid.Empty);
        guardada.Nombre.Should().Be(dto.Nombre);
        guardada.IncrementoDiario.Should().Be(0m);
        guardada.EsBasica.Should().BeFalse();
        (await _cache.ExistsAsync("poliza:" + guardada.Id)).Should().BeFalse();
    }

    [Test]
    public async Task GetById_PrimeraLecturaLlenaRedis_SegundaUsaElDtoCacheado() {
        // Arrange
        var creada = await CrearPoliza();
        await using var db = CrearContexto();
        var primera = await Servicio(db).GetById(creada.Id);
        primera.IsSuccess.Should().BeTrue();
        await using (var escritura = CrearContexto()) {
            await escritura.Polizas.Where(p => p.Id == creada.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Nombre, "Cambio directo en BD"));
        }
        // Act
        var resultado = await Servicio(db).GetById(creada.Id);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeEquivalentTo(creada);
        (await _cache.GetAsync<PolizaDto>("poliza:" + creada.Id)).Should().BeEquivalentTo(creada);
        await using var comprobacion = CrearContexto();
        (await comprobacion.Polizas.SingleAsync()).Nombre.Should().Be("Cambio directo en BD");
    }

    [Test]
    public async Task Update_EntradaCacheada_InvalidaYRecargaDatosPersistidos() {
        // Arrange
        var creada = await CrearPoliza();
        await using var db = CrearContexto();
        var service = Servicio(db);
        await service.GetById(creada.Id);
        var dto = new UpdatePolizaDto { Nombre = "Premium", Descripcion = "Cobertura modificada", IncrementoDiario = 12.35m, Activo = false };
        // Act
        var resultado = await service.Update(dto, creada.Id);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        (await _cache.ExistsAsync("poliza:" + creada.Id)).Should().BeFalse();
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync();
        guardada.Nombre.Should().Be(dto.Nombre);
        guardada.Descripcion.Should().Be(dto.Descripcion);
        guardada.IncrementoDiario.Should().Be(dto.IncrementoDiario);
        guardada.Activo.Should().BeFalse();
        guardada.UpdatedAt.Should().NotBeNull();
        var recargada = await Servicio(comprobacion).GetById(creada.Id);
        recargada.IsSuccess.Should().BeTrue();
        recargada.Value.Should().BeEquivalentTo(resultado.Value);
        (await _cache.GetAsync<PolizaDto>("poliza:" + creada.Id)).Should().BeEquivalentTo(resultado.Value);
    }

    [Test]
    public async Task SoftDelete_EntradaCacheada_ConservaHistoricoEImpideNuevaConsulta() {
        // Arrange
        var creada = await CrearPoliza();
        await using var db = CrearContexto();
        var service = Servicio(db);
        await service.GetById(creada.Id);
        // Act
        var resultado = await service.SoftDelete(creada.Id);
        // Assert
        resultado.IsSuccess.Should().BeTrue();
        resultado.Value.Should().BeTrue();
        (await _cache.ExistsAsync("poliza:" + creada.Id)).Should().BeFalse();
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync();
        guardada.IsDeleted.Should().BeTrue();
        guardada.Activo.Should().BeFalse();
        guardada.Nombre.Should().Be(creada.Nombre);
        guardada.IncrementoDiario.Should().Be(creada.IncrementoDiario);
        guardada.DeletedAt.Should().NotBeNull();
        var consulta = await Servicio(comprobacion).GetById(creada.Id);
        consulta.IsFailure.Should().BeTrue();
        consulta.Error.Should().Be(PolizaError.NotFoundPoliza(creada.Id));
        (await Servicio(comprobacion).GetAll()).Should().BeEmpty();
        (await service.SoftDelete(creada.Id)).Error.Should().Be(PolizaError.NotFoundPoliza(creada.Id));
    }

    [TestCase("baja")]
    [TestCase("desactivar")]
    [TestCase("recargo")]
    public async Task Basica_OperacionProhibida_NoCambiaBaseNiCache(string operacion) {
        // Arrange
        var basica = new PolizaModel { Nombre = "Mínima renombrada", Descripcion = "Cobertura mínima", EsBasica = true, Activo = true };
        await using var db = CrearContexto();
        db.Polizas.Add(basica);
        await db.SaveChangesAsync();
        var service = Servicio(db);
        var previa = await service.GetById(basica.Id);
        var dto = new UpdatePolizaDto { Nombre = "Cambio prohibido", Descripcion = "No debe guardarse", Activo = operacion != "desactivar", IncrementoDiario = operacion == "recargo" ? 5m : 0m };
        // Act
        DomainError error = operacion == "baja" ? (await service.SoftDelete(basica.Id)).Error : (await service.Update(dto, basica.Id)).Error;
        // Assert
        error.Should().Be(PolizaError.PolizaBasicaProtegida());
        await using var comprobacion = CrearContexto();
        (await comprobacion.Polizas.SingleAsync()).Should().BeEquivalentTo(basica, o => o.Excluding(p => p.CreatedAt));
        (await _cache.GetAsync<PolizaDto>("poliza:" + basica.Id)).Should().BeEquivalentTo(previa.Value);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Guardar_DatosInvalidos_NoEscribeEnPostgreSql(bool actualizar) {
        // Arrange
        var creada = await CrearPoliza();
        await using var db = CrearContexto();
        var service = Servicio(db);
        await service.GetById(creada.Id);
        // Act
        var resultado = actualizar ? await service.Update(new UpdatePolizaDto(), creada.Id) : await service.Create(new CreatePolizaDto());
        // Assert
        resultado.IsFailure.Should().BeTrue();
        resultado.Error.Should().BeOfType<ValidationError>();
        await using var comprobacion = CrearContexto();
        (await comprobacion.Polizas.CountAsync()).Should().Be(1);
        (await comprobacion.Polizas.SingleAsync()).Nombre.Should().Be(creada.Nombre);
        (await _cache.GetAsync<PolizaDto>("poliza:" + creada.Id)).Should().BeEquivalentTo(creada);
    }
}
