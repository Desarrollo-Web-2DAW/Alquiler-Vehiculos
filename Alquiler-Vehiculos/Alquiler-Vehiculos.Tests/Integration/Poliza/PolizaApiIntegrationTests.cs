using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Poliza;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Alquiler_Vehiculos.Tests.Integration.Poliza;

/// <summary>HTTP, Identity, servicios, PostgreSQL, MongoDB y Redis reales. No son E2E de Bruno.</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class PolizaApiIntegrationTests {
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("polizas_api_test").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private readonly CatalogoContenedores _catalogo = new();
    private readonly Dictionary<string, string?> _entornoAnterior = new();
    private readonly string _password = "Test!9aA" + Guid.NewGuid().ToString("N");
    private WebApplicationFactory<Program>? _factory;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public async Task ArrancarApi() {
        try {
            await _postgres.StartAsync();
            await _redis.StartAsync();
            await _catalogo.StartAsync(_postgres.GetConnectionString());
            var variables = _catalogo.VariablesDeEntorno();
            variables["ConnectionStrings__DefaultConnection"] = _postgres.GetConnectionString();
            variables["Redis__ConnectionString"] = _redis.GetConnectionString();
            variables["Jwt__Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            variables["Pagos__EncryptionKey"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            variables["Email__UseSmtp"] = "false";
            foreach (var perfil in new[] { "Admin", "Cliente", "Trabajador", "Mecanico", "Responsable" }) {
                variables[$"Seed__{perfil}Email"] = perfil.ToLowerInvariant() + "@polizas.test";
                variables[$"Seed__{perfil}Password"] = _password;
            }
            foreach (var (key, value) in variables) {
                _entornoAnterior[key] = Environment.GetEnvironmentVariable(key);
                Environment.SetEnvironmentVariable(key, value);
            }
            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Testing"));
            _client = _factory.CreateClient();
        } catch {
            await EliminarRecursos();
            throw;
        }
    }

    [SetUp]
    public async Task LimpiarDatos() {
        _client.DefaultRequestHeaders.Authorization = null;
        using var scope = _factory!.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.ExecuteDeleteAsync();
        await scope.ServiceProvider.GetRequiredService<ICacheService>().ClearAsync();
    }

    [OneTimeTearDown]
    public async Task EliminarRecursos() {
        try {
            _client?.Dispose();
            if (_factory is not null) await _factory.DisposeAsync();
        } finally {
            try { await _catalogo.DisposeAsync(); }
            finally {
                try { await _redis.DisposeAsync(); }
                finally {
                    try { await _postgres.DisposeAsync(); }
                    finally {
                        foreach (var (key, value) in _entornoAnterior) Environment.SetEnvironmentVariable(key, value);
                    }
                }
            }
        }
    }

    private async Task Autenticar(string perfil) {
        using var login = await _client.PostAsJsonAsync("/api/auth/login", new { Email = perfil + "@polizas.test", Password = _password });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
    }

    private async Task<PolizaDto> CrearPoliza() {
        using var respuesta = await _client.PostAsJsonAsync("/api/Poliza", new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.25m });
        respuesta.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await respuesta.Content.ReadFromJsonAsync<PolizaDto>())!;
    }

    [TestCase("anonimo", "GET")]
    [TestCase("anonimo", "GET_ID")]
    [TestCase("anonimo", "POST")]
    [TestCase("anonimo", "PUT")]
    [TestCase("anonimo", "DELETE")]
    [TestCase("cliente", "GET")]
    [TestCase("cliente", "GET_ID")]
    [TestCase("cliente", "POST")]
    [TestCase("cliente", "PUT")]
    [TestCase("cliente", "DELETE")]
    [TestCase("trabajador", "GET")]
    [TestCase("trabajador", "GET_ID")]
    [TestCase("trabajador", "POST")]
    [TestCase("trabajador", "PUT")]
    [TestCase("trabajador", "DELETE")]
    [TestCase("mecanico", "GET")]
    [TestCase("mecanico", "GET_ID")]
    [TestCase("mecanico", "POST")]
    [TestCase("mecanico", "PUT")]
    [TestCase("mecanico", "DELETE")]
    [TestCase("responsable", "GET")]
    [TestCase("responsable", "GET_ID")]
    [TestCase("responsable", "POST")]
    [TestCase("responsable", "PUT")]
    [TestCase("responsable", "DELETE")]
    public async Task Endpoint_SinPermisoAdmin_RechazaSinModificarDatos(string perfil, string accion) {
        // Arrange
        if (perfil != "anonimo") await Autenticar(perfil);
        var ruta = "/api/Poliza" + (accion is "GET_ID" or "PUT" or "DELETE" ? "/" + Guid.NewGuid() : "");
        using var request = new HttpRequestMessage(accion == "GET_ID" ? HttpMethod.Get : new HttpMethod(accion), ruta);
        if (accion is "POST" or "PUT") request.Content = JsonContent.Create(new { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 5, Activo = true });
        // Act
        using var respuesta = await _client.SendAsync(request);
        // Assert
        respuesta.StatusCode.Should().Be(perfil == "anonimo" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden);
        if (perfil == "anonimo") respuesta.Headers.WwwAuthenticate.Should().Contain(h => h.Scheme == "Bearer");
        using var scope = _factory!.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_Admin_Devuelve201UbicacionYDatosPersistidos() {
        // Arrange
        await Autenticar("admin");
        var dto = new CreatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.25m };
        // Act
        using var respuesta = await _client.PostAsJsonAsync("/api/Poliza", dto);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.Created);
        var creada = (await respuesta.Content.ReadFromJsonAsync<PolizaDto>())!;
        creada.Id.Should().NotBe(Guid.Empty);
        creada.Nombre.Should().Be(dto.Nombre);
        creada.IncrementoDiario.Should().Be(dto.IncrementoDiario);
        respuesta.Headers.Location.Should().NotBeNull();
        respuesta.Headers.Location!.ToString().Should().EndWith("/api/Poliza/" + creada.Id);
        using var consulta = await _client.GetAsync(respuesta.Headers.Location);
        consulta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await consulta.Content.ReadFromJsonAsync<PolizaDto>()).Should().BeEquivalentTo(creada);
        using var scope = _factory!.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.SingleAsync()).Id.Should().Be(creada.Id);
    }

    [Test]
    public async Task Update_Admin_InvalidaCacheYListaTambienInactivas() {
        // Arrange
        await Autenticar("admin");
        var creada = await CrearPoliza();
        using var previa = await _client.GetAsync("/api/Poliza/" + creada.Id);
        previa.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = new UpdatePolizaDto { Nombre = "Premium", Descripcion = "Nueva cobertura", IncrementoDiario = 10.35m, Activo = false };
        // Act
        using var respuesta = await _client.PutAsJsonAsync("/api/Poliza/" + creada.Id, dto);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        var actualizada = (await respuesta.Content.ReadFromJsonAsync<PolizaDto>())!;
        actualizada.Nombre.Should().Be(dto.Nombre);
        actualizada.IncrementoDiario.Should().Be(dto.IncrementoDiario);
        actualizada.IsActivo.Should().BeFalse();
        (await _client.GetFromJsonAsync<PolizaDto>("/api/Poliza/" + creada.Id)).Should().BeEquivalentTo(actualizada);
        (await _client.GetFromJsonAsync<List<PolizaDto>>("/api/Poliza")).Should().ContainSingle().Which.Should().BeEquivalentTo(actualizada);
    }

    [Test]
    public async Task Delete_Admin_Devuelve200ConservaHistoricoYConsultasDevuelven404() {
        // Arrange
        await Autenticar("admin");
        var creada = await CrearPoliza();
        using var previa = await _client.GetAsync("/api/Poliza/" + creada.Id);
        previa.StatusCode.Should().Be(HttpStatusCode.OK);
        // Act
        using var respuesta = await _client.DeleteAsync("/api/Poliza/" + creada.Id);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        (await respuesta.Content.ReadFromJsonAsync<bool>()).Should().BeTrue();
        using var consulta = await _client.GetAsync("/api/Poliza/" + creada.Id);
        consulta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var error = await consulta.Content.ReadFromJsonAsync<JsonElement>();
        error.GetProperty("code").GetString().Should().Be("POLIZA_NO_ENCONTRADA");
        (await _client.GetFromJsonAsync<List<PolizaDto>>("/api/Poliza")).Should().BeEmpty();
        using var scope = _factory!.Services.CreateScope();
        var guardada = await scope.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.SingleAsync();
        guardada.IsDeleted.Should().BeTrue();
        guardada.Activo.Should().BeFalse();
        guardada.Nombre.Should().Be(creada.Nombre);
        guardada.DeletedAt.Should().NotBeNull();
    }

    [TestCase("GET")]
    [TestCase("PUT")]
    [TestCase("DELETE")]
    public async Task Endpoint_IdAusente_Devuelve404ConErrorDominio(string metodo) {
        // Arrange
        await Autenticar("admin");
        using var request = new HttpRequestMessage(new HttpMethod(metodo), "/api/Poliza/" + Guid.NewGuid());
        if (metodo == "PUT") request.Content = JsonContent.Create(new UpdatePolizaDto { Nombre = "Ampliada", Descripcion = "Cobertura adicional", Activo = true });
        // Act
        using var respuesta = await _client.SendAsync(request);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("POLIZA_NO_ENCONTRADA");
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Guardar_DatosInvalidos_Devuelve400ConDetallesSinPersistir(bool actualizar) {
        // Arrange
        await Autenticar("admin");
        using var request = new HttpRequestMessage(actualizar ? HttpMethod.Put : HttpMethod.Post, "/api/Poliza" + (actualizar ? "/" + Guid.NewGuid() : "")) {
            Content = JsonContent.Create(new { Nombre = "", Descripcion = "", IncrementoDiario = -1 })
        };
        // Act
        using var respuesta = await _client.SendAsync(request);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("VALIDACION");
        var detalles = body.GetProperty("details");
        detalles.GetProperty("Nombre").GetArrayLength().Should().BeGreaterThan(0);
        detalles.GetProperty("Descripcion").GetArrayLength().Should().BeGreaterThan(0);
        detalles.GetProperty("IncrementoDiario").GetArrayLength().Should().BeGreaterThan(0);
        using var scope = _factory!.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.CountAsync()).Should().Be(0);
    }

    [TestCase("baja")]
    [TestCase("desactivar")]
    [TestCase("recargo")]
    public async Task Basica_CambioProhibido_Devuelve422YConservaDatos(string operacion) {
        // Arrange
        await Autenticar("admin");
        var basica = new Alquiler_Vehiculos.Models.Poliza.Poliza { Nombre = "Mínima renombrada", Descripcion = "Cobertura mínima", EsBasica = true, Activo = true };
        using (var scope = _factory!.Services.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
            db.Polizas.Add(basica);
            await db.SaveChangesAsync();
        }
        using var request = new HttpRequestMessage(operacion == "baja" ? HttpMethod.Delete : HttpMethod.Put, "/api/Poliza/" + basica.Id);
        if (operacion != "baja") request.Content = JsonContent.Create(new UpdatePolizaDto { Nombre = "No guardar", Descripcion = "Cambio prohibido", Activo = operacion != "desactivar", IncrementoDiario = operacion == "recargo" ? 5m : 0m });
        // Act
        using var respuesta = await _client.SendAsync(request);
        // Assert
        respuesta.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("POLIZA_BASICA_PROTEGIDA");
        using var comprobacion = _factory!.Services.CreateScope();
        var guardada = await comprobacion.ServiceProvider.GetRequiredService<PostgreDbContext>().Polizas.SingleAsync();
        guardada.Nombre.Should().Be(basica.Nombre);
        guardada.Activo.Should().BeTrue();
        guardada.IsDeleted.Should().BeFalse();
        guardada.IncrementoDiario.Should().Be(0m);
        guardada.UpdatedAt.Should().BeNull();
    }
}
