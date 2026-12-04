using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Alquiler_Vehiculos.Data.Users;
using Alquiler_Vehiculos.Data.Vehiculo;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Dto.Usuarios;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Models.Email;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Reservas;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.PostgreSql;

namespace Alquiler_Vehiculos.Tests.Integration.Reservas;

/// <summary>
/// Pruebas de integración HTTP completas de Reservas y Pagos contra PostgreSQL 17 + MongoDB reales
/// (Testcontainers + WebApplicationFactory, RF-21 a RF-33, RF-46, CU-01 a CU-26).
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ReservasYPagosIntegrationTests {
    private const string PostgresImage = "postgres:17-alpine";
    private const string TarjetaValida = "4242424242424242";
    private const string TarjetaFondosInsuficientes = "4000000000020000"; // Luhn válido, termina en 0000

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Dictionary<string, string?> _envBackup = new();
    private readonly CatalogoContenedores _catalogo = new();
    private PostgreSqlContainer? _postgres;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        _postgres = new PostgreSqlBuilder(PostgresImage)
            .WithDatabase("alquiler_reservas_http_test")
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
            ["Pagos__EncryptionKey"] = "clave-cifrado-tarjetas-integracion-minimo-32-bytes!",
            ["Email__UseSmtp"] = "false",
            ["Seed__AdminEmail"] = "admin@test.local",
            ["Seed__AdminPassword"] = "Admin12345!",
            ["Seed__ClienteEmail"] = "cliente@test.local",
            ["Seed__ClientePassword"] = "Cliente12345!",
            ["Seed__TrabajadorEmail"] = "trabajador@test.local",
            ["Seed__TrabajadorPassword"] = "Trabajador12345!",
            ["Seed__MecanicoEmail"] = "mecanico@test.local",
            ["Seed__MecanicoPassword"] = "Mecanico12345!",
            ["Seed__ResponsableEmail"] = "responsable@test.local",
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
                        ["Pagos:EncryptionKey"] = "clave-cifrado-tarjetas-integracion-minimo-32-bytes!",
                        ["Email:UseSmtp"] = "false"
                    });
                });
            });

        _client = _factory.CreateClient();
        await SembrarFlotaPruebaAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        _client?.Dispose();
        if (_factory is not null) await _factory.DisposeAsync();
        if (_postgres is not null) await _postgres.DisposeAsync();
        await _catalogo.DisposeAsync();

        foreach (var (key, originalValue) in _envBackup) {
            Environment.SetEnvironmentVariable(key, originalValue);
        }
    }

    [Test]
    public async Task Disponibilidad_PublicaPorCategoriaYMatricula_Devuelve200() {
        var (inicio, fin) = RangoLaborableFuturo(offsetSemanas: 1);
        var vehiculo = await ObtenerVehiculoDisponibleAsync(0);

        var resCat = await _client!.GetAsync(
            $"/api/reservas/disponibilidad?fechaRecogida={inicio:O}&fechaDevolucion={fin:O}");
        resCat.StatusCode.Should().Be(HttpStatusCode.OK);
        var categorias = await resCat.Content.ReadFromJsonAsync<List<DisponibilidadCategoriaDto>>(JsonOptions);
        categorias.Should().NotBeNullOrEmpty();

        var resMat = await _client.GetAsync(
            $"/api/reservas/disponibilidad/{vehiculo.Matricula}?fechaRecogida={inicio:O}&fechaDevolucion={fin:O}");
        resMat.StatusCode.Should().Be(HttpStatusCode.OK);
        var detalle = await resMat.Content.ReadFromJsonAsync<DisponibilidadVehiculoDto>(JsonOptions);
        detalle.Should().NotBeNull();
        detalle!.Matricula.Should().Be(vehiculo.Matricula);
        detalle.Disponible.Should().BeTrue();
    }

    [Test]
    public async Task FlujoCompleto_CrearPagarRechazadoYAprobadoDobleCobroRecogerYDevolver() {
        var (inicio, fin) = RangoLaborableFuturo(offsetSemanas: 3);
        var vehiculo = await ObtenerVehiculoDisponibleAsync(0);
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");
        var trabajadorAuth = await LoginAsync("trabajador@test.local", "Trabajador12345!");

        // 1. Cliente crea reserva (201)
        var altaReq = new CreateReservaDto(Guid.Empty, vehiculo.Id, null, null, inicio, fin);
        var resCrear = await EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token, altaReq);
        resCrear.StatusCode.Should().Be(HttpStatusCode.Created);
        var reserva = (await resCrear.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!;
        reserva.Estado.Should().Be(EstadoReserva.Pendiente);
        reserva.PrecioTotal.Should().BeGreaterThan(0m);

        // 2. CU-11: Pago rechazado por pasarela (termina en 0000) -> 422 y reserva sigue Pendiente
        var pagoMal = new PagarReservaDto("Credito", TarjetaFondosInsuficientes, 12, 2028, "123");
        var resRechazo = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/pagos", clienteAuth.Token, pagoMal);
        resRechazo.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // 3. CU-02 / RF-22: Pago válido -> 201, sin CVC ni número completo, reserva Confirmada
        var pagoOk = new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "456");
        var resPago = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/pagos", clienteAuth.Token, pagoOk);
        resPago.StatusCode.Should().Be(HttpStatusCode.Created);
        var rawPago = await resPago.Content.ReadAsStringAsync();
        rawPago.Should().NotContain(TarjetaValida);
        rawPago.Should().NotContain("456");
        var pagoDto = JsonSerializer.Deserialize<PagoResponseDto>(rawPago, JsonOptions)!;
        pagoDto.Estado.Should().Be(EstadoPago.Aprobado);
        pagoDto.UltimosCuatroDigitos.Should().Be("4242");

        // 4. CU-20: Segundo intento de pago sobre la misma reserva -> 409 Conflict
        var resDoble = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/pagos", clienteAuth.Token, pagoOk);
        resDoble.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // 5. CU-03: Trabajador registra recogida -> 200 EnCurso
        var resRecoger = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/recoger", trabajadorAuth.Token);
        resRecoger.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resRecoger.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!.Estado.Should().Be(EstadoReserva.EnCurso);

        // 6. CU-04: Trabajador registra devolución -> 200 Finalizada
        var resDevolver = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/devolver", trabajadorAuth.Token,
            new DevolverReservaDto(fin, "Sin incidencias"));
        resDevolver.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resDevolver.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!.Estado.Should().Be(EstadoReserva.Finalizada);
    }

    [Test]
    public async Task Concurrencia_DosReservasSimultaneasMismoVehiculo_Una201YOtra409() {
        var (inicio, fin) = RangoLaborableFuturo(offsetSemanas: 5);
        var vehiculo = await ObtenerVehiculoDisponibleAsync(1);
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");

        var dto = new CreateReservaDto(Guid.Empty, vehiculo.Id, null, null, inicio, fin);
        var respuestas = await Task.WhenAll(
            EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token, dto),
            EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token, dto));

        var codigos = respuestas.Select(r => r.StatusCode).ToList();
        codigos.Should().ContainSingle(c => c == HttpStatusCode.Created);
        codigos.Should().ContainSingle(c => c == HttpStatusCode.Conflict);
    }

    [Test]
    public async Task CrearReserva_FueraHorarioOficina_Devuelve400BadRequest() {
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");
        var vehiculo = await ObtenerVehiculoDisponibleAsync(0);

        // Domingo a las 10:00 (oficina abre Lunes a Viernes 09:00-20:00)
        var domingo = ProximoDiaSemana(DateTime.UtcNow.AddDays(14), DayOfWeek.Sunday).Date.AddHours(10);
        var dto = new CreateReservaDto(Guid.Empty, vehiculo.Id, null, null, domingo, domingo.AddDays(2));

        var res = await EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token, dto);
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task CancelarReservaPagada_ReembolsaPagoYDejaEstadoCancelada_YCu19BloqueaBajaCliente() {
        var (inicio, fin) = RangoLaborableFuturo(offsetSemanas: 7);
        var vehiculo = await ObtenerVehiculoDisponibleAsync(2);
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");

        // Crear y pagar reserva
        var resCrear = await EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token,
            new CreateReservaDto(Guid.Empty, vehiculo.Id, null, null, inicio, fin));
        resCrear.StatusCode.Should().Be(HttpStatusCode.Created);
        var reserva = (await resCrear.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!;

        var resPago = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/pagos", clienteAuth.Token,
            new PagarReservaDto("Credito", TarjetaValida, 12, 2028, "123"));
        resPago.StatusCode.Should().Be(HttpStatusCode.Created);

        // CU-19: mientras la reserva está Confirmada (viva), dar de baja al cliente devuelve 409
        var resBajaBloqueada = await EnviarAsync(HttpMethod.Delete, $"/api/clientes/{reserva.ClienteId}", clienteAuth.Token);
        resBajaBloqueada.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // CU-09: cancelar reserva pagada -> 200 Cancelada + pago Reembolsado
        var resCancelar = await EnviarAsync(HttpMethod.Post, $"/api/reservas/{reserva.Id}/cancelar", clienteAuth.Token,
            new CancelarReservaDto("Anulación de prueba"));
        resCancelar.StatusCode.Should().Be(HttpStatusCode.OK);
        (await resCancelar.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!.Estado.Should().Be(EstadoReserva.Cancelada);

        var resPagos = await EnviarAsync(HttpMethod.Get, $"/api/reservas/{reserva.Id}/pagos", clienteAuth.Token);
        resPagos.StatusCode.Should().Be(HttpStatusCode.OK);
        var pagos = (await resPagos.Content.ReadFromJsonAsync<List<PagoResponseDto>>(JsonOptions))!;
        pagos.Should().ContainSingle(p => p.Estado == EstadoPago.Reembolsado && p.ImporteReembolsado == p.Importe);
    }

    [Test]
    public async Task MatrizPermisos_RF46_SinToken401_Mecanico403_ClienteEnRecoger403() {
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");
        var mecanicoAuth = await LoginAsync("mecanico@test.local", "Mecanico12345!");

        // Sin token -> 401
        (await _client!.GetAsync("/api/reservas")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Mecánico -> 403 en reservas y pagos
        (await EnviarAsync(HttpMethod.Get, "/api/reservas", mecanicoAuth.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await EnviarAsync(HttpMethod.Post, $"/api/reservas/{Guid.NewGuid()}/recoger", mecanicoAuth.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Cliente en acciones exclusivas de personal -> 403
        (await EnviarAsync(HttpMethod.Post, $"/api/reservas/{Guid.NewGuid()}/recoger", clienteAuth.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await EnviarAsync(HttpMethod.Post, $"/api/reservas/{Guid.NewGuid()}/devolver", clienteAuth.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await EnviarAsync(HttpMethod.Post, $"/api/reservas/{Guid.NewGuid()}/no-presentado", clienteAuth.Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
        [Test]
    public async Task CaducidadReservaSinPago_CU06_RF40_CaducaLiberaVehiculoYEncolaCorreo() {
        // Arrange
        var (inicio, fin) = RangoLaborableFuturo(offsetSemanas: 9);
        var vehiculo = await ObtenerVehiculoDisponibleAsync(0);
        var clienteAuth = await LoginAsync("cliente@test.local", "Cliente12345!");

        var resCrear = await EnviarAsync(HttpMethod.Post, "/api/reservas", clienteAuth.Token,
            new CreateReservaDto(Guid.Empty, vehiculo.Id, null, null, inicio, fin));
        resCrear.StatusCode.Should().Be(HttpStatusCode.Created);
        var reserva = (await resCrear.Content.ReadFromJsonAsync<ReservaResponseDto>(JsonOptions))!;

        using (var scope = _factory!.Services.CreateScope()) {
            var catalogoDb = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
            var vehiculoTrasAlta = await catalogoDb.Vehiculos
                .AsNoTracking()
                .SingleAsync(v => v.Id == vehiculo.Id);
            vehiculoTrasAlta.Estado.Should().Be(EstadoVehiculo.Reservado);

            // RF-40: simulamos que han pasado más de 30 minutos sin esperar al reloj real
            var db = scope.ServiceProvider.GetRequiredService<AppDbContextUsuarios>();
            var hace35Min = DateTime.UtcNow.AddMinutes(-35);
            await db.Reservas
                .Where(r => r.Id == reserva.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.CreatedAt, hace35Min.AddMinutes(-5))
                    .SetProperty(r => r.ExpiraEn, hace35Min));
        }

        // Act: lanzamos el worker manualmente sin esperar al intervalo periódico (RF-40)
        var worker = _factory.Services.GetServices<IHostedService>()
            .OfType<ReservaCaducidadWorker>()
            .Single();
        var procesadas = await worker.EjecutarPasadaAsync();

        // Assert
        procesadas.Should().Be(1);

        using (var scope = _factory.Services.CreateScope()) {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContextUsuarios>();
            var reservaBd = await db.Reservas
                .AsNoTracking()
                .Include(r => r.HistorialEstados)
                .SingleAsync(r => r.Id == reserva.Id);
            reservaBd.Estado.Should().Be(EstadoReserva.Caducada);
            reservaBd.HistorialEstados.Should().ContainSingle(h =>
                h.EstadoAnterior == EstadoReserva.Pendiente &&
                h.EstadoNuevo == EstadoReserva.Caducada);

            var catalogoDb = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
            var vehiculoBd = await catalogoDb.Vehiculos
                .AsNoTracking()
                .SingleAsync(v => v.Id == vehiculo.Id);
            vehiculoBd.Estado.Should().Be(EstadoVehiculo.Disponible);
        }

        var outbox = _factory.Services.GetRequiredService<IEmailOutboxStore>();
        var claveCorreo = $"{TipoNotificacion.ReservaCaducada}:{reserva.Codigo}";
        var enPendientes = (await outbox.ObtenerPendientesAsync(50))
            .Any(m => m.Tipo == TipoNotificacion.ReservaCaducada && m.ClaveIdempotencia == claveCorreo);
        var enEnviados = MemoryEmailService.Enviados
            .Any(m => m.Tipo == TipoNotificacion.ReservaCaducada && m.ClaveIdempotencia == claveCorreo);
        (enPendientes || enEnviados).Should().BeTrue();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<AuthResponseDto> LoginAsync(string email, string password) {
        var response = await _client!.PostAsJsonAsync("/api/auth/login", new LoginDto {
            Email = email,
            Password = password
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"el login de {email} debe funcionar");
        return (await response.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions))!;
    }

    private async Task<HttpResponseMessage> EnviarAsync(
        HttpMethod method, string url, string token, object? body = null) {
        using var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) {
            req.Content = JsonContent.Create(body);
        }
        return await _client!.SendAsync(req);
    }

    private async Task SembrarFlotaPruebaAsync() {
        using var scope = _factory!.Services.CreateScope();
        var catalogoDb = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
        if (await catalogoDb.Vehiculos.AnyAsync()) return;

        var concesionario = new ConcesionarioModel(
            0,
            "Concesionario Test Leganés",
            "Leganés",
            "916111222",
            "concesionario@test.local",
            false,
            DateTime.UtcNow,
            null,
            null);
        catalogoDb.Concesionarios.Add(concesionario);
        await catalogoDb.SaveChangesAsync();

        var specs = new[] {
            ("vehTest0001", "1111BBB", "Toyota", "Corolla", TipoCarroceria.Sedan, 50m),
            ("vehTest0002", "2222CCC", "Seat", "León", TipoCarroceria.Hatchback, 40m),
            ("vehTest0003", "3333DDD", "Nissan", "Qashqai", TipoCarroceria.Suv, 65m)
        };

        foreach (var (id, matricula, marca, modelo, carroceria, precio) in specs) {
            var fotoNombre = $"{id}.jpg";
            catalogoDb.Fotos.Add(new Foto {
                Nombre = fotoNombre,
                Ruta = $"vehiculos/{fotoNombre}",
                Extension = ".jpg",
                Tamano = 1024,
                Activo = true
            });
            catalogoDb.Vehiculos.Add(new VehiculoModel {
                Id = id,
                FotoFk = fotoNombre,
                Matrícula = matricula,
                Marca = marca,
                Modelo = modelo,
                Acriss = "CDMR",
                Carroceria = carroceria,
                Combustible = TipoCombustible.Gasolina,
                Transmision = TipoTransmision.Manual,
                Color = TipoColor.Blanco,
                PrecioBaseDia = precio,
                Plazas = 5,
                MaleteroLitros = 420,
                AutonomiaKm = 700,
                Kilometraje = 10000,
                FechaUltimaRevision = DateTime.UtcNow.AddMonths(-1),
                ConesionarioFk = concesionario.Id,
                Activo = true
            });
        }

        await catalogoDb.SaveChangesAsync();
    }

    private async Task<(string Id, string Matricula)> ObtenerVehiculoDisponibleAsync(int indice) {
        using var scope = _factory!.Services.CreateScope();
        var catalogoDb = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
        var vehiculos = await catalogoDb.Vehiculos
            .AsNoTracking()
            .Where(v => v.Activo && v.Estado != EstadoVehiculo.Mantenimiento && v.Estado != EstadoVehiculo.Retirado)
            .OrderBy(v => v.Id)
            .ToListAsync();

        vehiculos.Should().NotBeEmpty("el seeder del catálogo debe haber creado vehículos activos");
        var elegido = vehiculos[indice % vehiculos.Count];
        return (elegido.Id, elegido.Matrícula);
    }

    private static (DateTime Inicio, DateTime Fin) RangoLaborableFuturo(int offsetSemanas) {
        var lunes = ProximoDiaSemana(DateTime.UtcNow.AddDays(7 * offsetSemanas), DayOfWeek.Monday);
        var inicio = new DateTime(lunes.Year, lunes.Month, lunes.Day, 10, 0, 0, DateTimeKind.Utc);
        var fin = inicio.AddDays(2); // Miércoles 10:00 (dentro de L-V 09:00-20:00)
        return (inicio, fin);
    }

    private static DateTime ProximoDiaSemana(DateTime desde, DayOfWeek objetivo) {
        var dias = ((int)objetivo - (int)desde.DayOfWeek + 7) % 7;
        if (dias == 0) dias = 7;
        return desde.Date.AddDays(dias);
    }
}
