using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alquiler_Vehiculos.Dto.Clientes;
using Alquiler_Vehiculos.Dto.Common;
using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Usuarios;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Validators.Documentos;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;

namespace Alquiler_Vehiculos.Tests.Integration.Clientes;

/// <summary>
/// Pruebas de integración de <c>/api/clientes</c>: permisos por rol (401, 403), un cliente solo
/// accede a lo suyo, baja lógica y CU-19, contra PostgreSQL real (Testcontainers + WebApplicationFactory).
/// Requisitos cubiertos: RF-13, RF-14, RF-46, CU-19.
/// </summary>
[TestFixture]
[Category("Integration")]
[Parallelizable(ParallelScope.None)]
public class ClientesIntegrationTests {
    private const string PostgresImage = "postgres:17-alpine";
    private const string EmailAdmin = "admin@clientes.test";
    private const string ClaveAdmin = "Admin12345!";
    private const string EmailTrabajador = "trabajador@clientes.test";
    private const string ClaveTrabajador = "Trabajador12345!";
    private const string EmailCliente = "cliente@clientes.test";
    private const string ClaveCliente = "Cliente12345!";

    private readonly Dictionary<string, string?> _envBackup = new();
    private PostgreSqlContainer? _postgres;
    private readonly CatalogoContenedores _catalogo = new();
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;
    private string _tokenAdmin = string.Empty;
    private string _tokenTrabajador = string.Empty;
    private string _tokenCliente = string.Empty;
    private int _contador = 10000000;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        _postgres = new PostgreSqlBuilder(PostgresImage)
            .WithDatabase("alquiler_clientes_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        await _postgres.StartAsync();

        var connectionString = _postgres.GetConnectionString();
        await _catalogo.StartAsync(connectionString);

        var overrides = new Dictionary<string, string?> {
            ["ConnectionStrings__DefaultConnection"] = connectionString,
            ["Jwt__Key"] = "clave-solo-para-tests-integracion-minimo-32-bytes!",
            ["Jwt__Issuer"] = "Alquiler-Vehiculos",
            ["Jwt__Audience"] = "Alquiler-Vehiculos-Users",
            ["Jwt__ExpirationMinutes"] = "30",
            ["Email__UseSmtp"] = "false",
            ["Seed__AdminEmail"] = EmailAdmin,
            ["Seed__AdminPassword"] = ClaveAdmin,
            ["Seed__ClienteEmail"] = EmailCliente,
            ["Seed__ClientePassword"] = ClaveCliente,
            ["Seed__TrabajadorEmail"] = EmailTrabajador,
            ["Seed__TrabajadorPassword"] = ClaveTrabajador,
            ["Seed__MecanicoEmail"] = "mecanico@clientes.test",
            ["Seed__MecanicoPassword"] = "Mecanico12345!",
            ["Seed__ResponsableEmail"] = "responsable@clientes.test",
            ["Seed__ResponsablePassword"] = "Responsable12345!"
        };

        foreach (var (key, value) in _catalogo.VariablesDeEntorno()) overrides[key] = value;

        foreach (var (key, value) in overrides) {
            _envBackup[key] = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) => {
                    config.AddInMemoryCollection(new Dictionary<string, string?> {
                        ["ConnectionStrings:DefaultConnection"] = connectionString,
                        ["Jwt:Key"] = "clave-solo-para-tests-integracion-minimo-32-bytes!",
                        ["Email:UseSmtp"] = "false"
                    });
                });
            });

        _client = _factory.CreateClient();

        _tokenAdmin = await LoginAsync(EmailAdmin, ClaveAdmin);
        _tokenTrabajador = await LoginAsync(EmailTrabajador, ClaveTrabajador);
        _tokenCliente = await LoginAsync(EmailCliente, ClaveCliente);
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        _client?.Dispose();

        if (_factory is not null) {
            await _factory.DisposeAsync();
        }

        if (_postgres is not null) {
            await _postgres.DisposeAsync();
        }

        await _catalogo.DisposeAsync();

        foreach (var (key, originalValue) in _envBackup) {
            Environment.SetEnvironmentVariable(key, originalValue);
        }
    }

    [TestFixture]
    public class Listado : ClientesIntegrationTests {
        [Test]
        public async Task GetAll_SinToken_Devuelve401() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, "/api/clientes", null);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Test]
        public async Task GetAll_ConTokenDeCliente_Devuelve403() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, "/api/clientes", _tokenCliente);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task GetAll_ConTokenDeTrabajador_Devuelve200ConPaginacion() {
            // Arrange
            await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, "/api/clientes?page=1&pageSize=5", _tokenTrabajador);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
            var pagina = await respuesta.Content.ReadFromJsonAsync<PagedResponse<ClienteResponseDto>>();
            pagina.Should().NotBeNull();
            pagina!.Pagination.PageSize.Should().Be(5);
            pagina.Pagination.TotalItems.Should().BeGreaterThanOrEqualTo(1);
        }

        [Test]
        public async Task GetAll_ConTokenDeAdmin_Devuelve200() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, "/api/clientes", _tokenAdmin);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [TestFixture]
    public class Alta : ClientesIntegrationTests {
        [Test]
        public async Task Create_SinToken_Devuelve401() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", null, NuevoCliente());

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Test]
        public async Task Create_ConTokenDeCliente_Devuelve403() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", _tokenCliente, NuevoCliente());

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task Create_DatosValidos_Devuelve201ConLocationYDatosNormalizados() {
            // Arrange
            var alta = NuevoCliente() with { Email = "  Normalizado.Alta@Clientes.TEST " };

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", _tokenTrabajador, alta);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Created);
            respuesta.Headers.Location.Should().NotBeNull();
            var creado = await respuesta.Content.ReadFromJsonAsync<ClienteResponseDto>();
            creado!.Email.Should().Be("normalizado.alta@clientes.test");
            creado.Activo.Should().BeTrue();
            creado.DadoDeBaja.Should().BeFalse();
        }

        [Test]
        public async Task Create_DatosNoValidos_Devuelve400ConLosCamposConError() {
            // Arrange
            var mala = new ClienteCreateDto {
                Nombre = "",
                Apellidos = "N",
                Email = "no-es-correo",
                Telefono = "abc",
                FechaNacimiento = new DateOnly(2999, 1, 1),
                Dni = "12345678A"
            };

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", _tokenTrabajador, mala);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var cuerpo = await respuesta.Content.ReadFromJsonAsync<JsonElement>();
            var campos = cuerpo.GetProperty("details").EnumerateObject().Select(p => p.Name).ToList();
            campos.Should().Contain("Nombre");
            campos.Should().Contain("Apellidos");
            campos.Should().Contain("Email");
            campos.Should().Contain("Telefono");
            campos.Should().Contain("FechaNacimiento");
            campos.Should().Contain("Dni");
        }

        [Test]
        public async Task Create_CorreoYaExiste_Devuelve409() {
            // Arrange
            var existente = await CrearClienteAsync();
            var repetido = NuevoCliente() with { Email = existente.Email };

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", _tokenTrabajador, repetido);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await respuesta.Content.ReadAsStringAsync()).Should().Contain("EMAIL_DUPLICADO");
        }
    }

    [TestFixture]
    public class Consulta : ClientesIntegrationTests {
        [Test]
        public async Task GetById_SinToken_Devuelve401() {
            // Arrange
            var cliente = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{cliente.Id}", null);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Test]
        public async Task GetById_ConTokenDeTrabajador_Devuelve200() {
            // Arrange
            var cliente = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{cliente.Id}", _tokenTrabajador);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Test]
        public async Task GetById_ClienteConsultaAOtro_Devuelve403() {
            // Arrange
            var otro = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{otro.Id}", _tokenCliente);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task GetById_ClienteConsultaLoSuyo_Devuelve200() {
            // Arrange
            var idPropio = await IdDelClienteSemillaAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{idPropio}", _tokenCliente);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
            var cliente = await respuesta.Content.ReadFromJsonAsync<ClienteResponseDto>();
            cliente!.Email.Should().Be(EmailCliente);
        }

        [Test]
        public async Task GetById_IdInexistente_Devuelve404() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{Guid.NewGuid()}", _tokenTrabajador);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }

    [TestFixture]
    public class Modificacion : ClientesIntegrationTests {
        [Test]
        public async Task Update_ClienteModificaLoSuyo_Devuelve200() {
            // Arrange
            var idPropio = await IdDelClienteSemillaAsync();

            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{idPropio}", _tokenCliente, NuevaModificacion());

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Test]
        public async Task Update_ClienteModificaAOtro_Devuelve403() {
            // Arrange
            var otro = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{otro.Id}", _tokenCliente, NuevaModificacion());

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task Update_Personal_Devuelve200YElCorreoNoCambia() {
            // Arrange
            var cliente = await CrearClienteAsync();
            var cambio = NuevaModificacion() with { Nombre = "Lucia Marina", Telefono = "699111222" };

            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{cliente.Id}", _tokenTrabajador, cambio);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
            var modificado = await respuesta.Content.ReadFromJsonAsync<ClienteResponseDto>();
            modificado!.Nombre.Should().Be("Lucia Marina");
            modificado.Telefono.Should().Be("699111222");
            modificado.Email.Should().Be(cliente.Email);
        }

        [Test]
        public async Task Update_DniDeOtroCliente_Devuelve409() {
            // Arrange
            var uno = await CrearClienteAsync();
            var otro = await CrearClienteAsync();
            var robado = NuevaModificacion() with { Dni = otro.Dni };

            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{uno.Id}", _tokenTrabajador, robado);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await respuesta.Content.ReadAsStringAsync()).Should().Contain("DOCUMENTO_DUPLICADO");
        }

        [Test]
        public async Task Update_DatosNoValidos_Devuelve400() {
            // Arrange
            var cliente = await CrearClienteAsync();
            var mala = NuevaModificacion() with { Telefono = "" };

            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{cliente.Id}", _tokenTrabajador, mala);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Test]
        public async Task Update_IdInexistente_Devuelve404() {
            // Act
            var respuesta = await EnviarAsync(
                HttpMethod.Put, $"/api/clientes/{Guid.NewGuid()}", _tokenTrabajador, NuevaModificacion());

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }

    [TestFixture]
    public class Baja : ClientesIntegrationTests {
        [Test]
        public async Task Delete_ConTokenDeTrabajador_Devuelve403() {
            // Arrange
            var cliente = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{cliente.Id}", _tokenTrabajador);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task Delete_ClienteIntentaDarDeBajaAOtro_Devuelve403() {
            // Arrange
            var otro = await CrearClienteAsync();

            // Act
            var respuesta = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{otro.Id}", _tokenCliente);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        [Test]
        public async Task Delete_Admin_Devuelve204YLaBajaEsLogica() {
            // Arrange
            var cliente = await CrearClienteAsync();

            // Act
            var baja = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{cliente.Id}", _tokenAdmin);
            var comoTrabajador = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{cliente.Id}", _tokenTrabajador);
            var comoAdmin = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{cliente.Id}", _tokenAdmin);

            // Assert
            baja.StatusCode.Should().Be(HttpStatusCode.NoContent);
            comoTrabajador.StatusCode.Should().Be(HttpStatusCode.NotFound);
            comoAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
            var conservado = await comoAdmin.Content.ReadFromJsonAsync<ClienteResponseDto>();
            conservado!.DadoDeBaja.Should().BeTrue();
            conservado.Activo.Should().BeFalse();
            conservado.FechaBaja.Should().NotBeNull();
        }

        [Test]
        public async Task GetAll_ClienteDeBaja_SoloLoVeElAdminQueLoPide() {
            // Arrange
            var cliente = await CrearClienteAsync();
            await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{cliente.Id}", _tokenAdmin);
            var url = $"/api/clientes?texto={cliente.Email}";

            // Act
            var trabajador = await EnviarAsync(HttpMethod.Get, url, _tokenTrabajador);
            var trabajadorPideBajas = await EnviarAsync(HttpMethod.Get, url + "&incluirBajas=true", _tokenTrabajador);
            var adminConBajas = await EnviarAsync(HttpMethod.Get, url + "&incluirBajas=true", _tokenAdmin);

            // Assert
            (await LeerPaginaAsync(trabajador)).Pagination.TotalItems.Should().Be(0);
            (await LeerPaginaAsync(trabajadorPideBajas)).Pagination.TotalItems.Should().Be(0);
            (await LeerPaginaAsync(adminConBajas)).Pagination.TotalItems.Should().Be(1);
        }

        [Test]
        public async Task Delete_IdInexistente_Devuelve404() {
            // Act
            var respuesta = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{Guid.NewGuid()}", _tokenAdmin);

            // Assert
            respuesta.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Test]
        public async Task Delete_ClienteConReservaViva_Devuelve409YNoLoDaDeBaja() {
            // Arrange
            var cliente = await CrearClienteAsync();
            await CrearReservaVivaAsync(cliente.Id);

            // Act
            var baja = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{cliente.Id}", _tokenAdmin);
            var consulta = await EnviarAsync(HttpMethod.Get, $"/api/clientes/{cliente.Id}", _tokenTrabajador);

            // Assert
            baja.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await baja.Content.ReadAsStringAsync()).Should().Contain("CLIENTE_CON_RESERVAS_VIVAS");
            consulta.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        [Test]
        public async Task Delete_ClientePideSuPropiaBaja_QuedaDeBajaYNoPuedeEntrar() {
            // Arrange
            var numero = _contador++;
            var email = $"propia{numero}@clientes.test";
            var registro = await _client!.PostAsJsonAsync("/api/auth/signup", new SignupDto {
                Email = email,
                Password = "Prueba#Cli2026",
                Nombre = "Ana",
                Apellidos = "Baja Propia",
                Telefono = "622333444",
                FechaNacimiento = new DateOnly(1990, 5, 5),
                Dni = numero.ToString("D8") + DniValidator.CalcularLetra(numero)
            });
            registro.StatusCode.Should().Be(HttpStatusCode.Created);
            var token = (await registro.Content.ReadFromJsonAsync<AuthResponseDto>())!.Token;
            var busqueda = await EnviarAsync(HttpMethod.Get, $"/api/clientes?texto={email}", _tokenAdmin);
            var idPropio = (await LeerPaginaAsync(busqueda)).Data.First().Id;

            // Act
            var baja = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{idPropio}", token);
            var intento = await _client!.PostAsJsonAsync("/api/auth/login", new LoginDto {
                Email = email,
                Password = "Prueba#Cli2026"
            });

            // Assert
            baja.StatusCode.Should().Be(HttpStatusCode.NoContent);
            intento.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await intento.Content.ReadAsStringAsync()).Should().Contain("CUENTA_INACTIVA");
        }
    }

    private async Task<string> LoginAsync(string email, string password) {
        var respuesta = await _client!.PostAsJsonAsync("/api/auth/login", new LoginDto {
            Email = email,
            Password = password
        });
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK, $"Login fallido para {email}");
        var auth = await respuesta.Content.ReadFromJsonAsync<AuthResponseDto>();
        return auth!.Token;
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod metodo, string url, string? token, object? cuerpo = null) {
        var peticion = new HttpRequestMessage(metodo, url);
        if (token is not null) {
            peticion.Headers.Add("Authorization", $"Bearer {token}");
        }

        if (cuerpo is not null) {
            peticion.Content = JsonContent.Create(cuerpo, cuerpo.GetType());
        }

        return await _client!.SendAsync(peticion);
    }

    private ClienteCreateDto NuevoCliente() {
        var numero = _contador++;
        return new ClienteCreateDto {
            Nombre = "Lucia",
            Apellidos = "Navarro Prieto",
            Email = $"cliente{numero}@clientes.test",
            Telefono = "611222333",
            FechaNacimiento = new DateOnly(1995, 3, 21),
            Dni = numero.ToString("D8") + DniValidator.CalcularLetra(numero)
        };
    }

    private ClienteUpdateDto NuevaModificacion() {
        var numero = _contador++;
        return new ClienteUpdateDto {
            Nombre = "Lucia",
            Apellidos = "Navarro Prieto",
            Telefono = "611222333",
            FechaNacimiento = new DateOnly(1995, 3, 21),
            Dni = numero.ToString("D8") + DniValidator.CalcularLetra(numero)
        };
    }

    private async Task<ClienteResponseDto> CrearClienteAsync() {
        var respuesta = await EnviarAsync(HttpMethod.Post, "/api/clientes", _tokenTrabajador, NuevoCliente());
        respuesta.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await respuesta.Content.ReadFromJsonAsync<ClienteResponseDto>())!;
    }

    private async Task CrearReservaVivaAsync(Guid clienteId) {
        var opciones = new DbContextOptionsBuilder<AppDbContextUsuarios>()
            .UseNpgsql(_postgres!.GetConnectionString())
            .Options;
        await using var db = new AppDbContextUsuarios(opciones);
        db.Reservas.Add(new Reserva {
            Codigo = $"RES-409-{_contador++}",
            ClienteId = clienteId,
            VehiculoId = "VEH00000409",
            FechaRecogida = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            FechaDevolucion = new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc),
            Estado = EstadoReserva.Confirmada,
            PrecioBaseDiaCongelado = 40m,
            NombrePolizaCongelada = "Básica",
            IncrementoPolizaDiaCongelado = 10m,
            PrecioTotal = 150m
        });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> IdDelClienteSemillaAsync() {
        var respuesta = await EnviarAsync(HttpMethod.Get, $"/api/clientes?texto={EmailCliente}", _tokenAdmin);
        return (await LeerPaginaAsync(respuesta)).Data.First().Id;
    }

    private static async Task<PagedResponse<ClienteResponseDto>> LeerPaginaAsync(HttpResponseMessage respuesta) {
        respuesta.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await respuesta.Content.ReadFromJsonAsync<PagedResponse<ClienteResponseDto>>())!;
    }
}
