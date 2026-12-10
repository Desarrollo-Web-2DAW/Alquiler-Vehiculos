using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Data.Seed;
using Alquiler_Vehiculos.Data.Seed.Vehiculo;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Models.Usuarios.Trabajadores;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Services.Pagos;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Integration.Data.Seed;

[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class OperativaSeederTests {
    private PostgreSqlContainer? _postgres;
    private ServiceProvider _services = null!;
    private DbContextOptions<AppDbContextUsuarios> _usuarios = null!;
    private DbContextOptions<PostgreDbContext> _catalogo = null!;
    private readonly ITarjetaService _tarjetas = new TarjetaCryptoService(new string('t', 32));
    private static readonly DateTime Fecha = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    [OneTimeSetUp]
    public async Task ArrancarPostgreSql() {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("operativa_usuarios").Build();
        await _postgres.StartAsync();
        var catalogoCs = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = "operativa_catalogo" }.ConnectionString;
        _usuarios = new DbContextOptionsBuilder<AppDbContextUsuarios>().UseNpgsql(_postgres.GetConnectionString()).Options;
        _catalogo = new DbContextOptionsBuilder<PostgreDbContext>().UseNpgsql(catalogoCs).Options;
        _services = new ServiceCollection()
            .AddScoped(_ => new AppDbContextUsuarios(_usuarios))
            .AddScoped(_ => new PostgreDbContext(_catalogo))
            .AddSingleton(_tarjetas)
            .BuildServiceProvider();
    }

    [SetUp]
    public async Task PrepararBasesAisladas() {
        await using var usuarios = new AppDbContextUsuarios(_usuarios);
        await using var catalogo = new PostgreDbContext(_catalogo);
        await usuarios.Database.EnsureDeletedAsync();
        await catalogo.Database.EnsureDeletedAsync();
        await usuarios.Database.MigrateAsync();
        await catalogo.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task LiberarRecursos() {
        try {
            if (_services is not null) await _services.DisposeAsync();
        } finally {
            if (_postgres is not null) await _postgres.DisposeAsync();
        }
    }

    private async Task PrepararPersonas(bool activas = true) {
        await using var db = new AppDbContextUsuarios(_usuarios);
        db.Clientes.Add(new Cliente {
            Nombre = "Cliente", Apellidos = "Semilla", Email = "cliente@example.com", Telefono = "600111222",
            FechaNacimiento = new DateOnly(1990, 1, 1), Dni = "12345678Z", Activo = activas
        });
        db.Trabajadores.Add(new Trabajador {
            Nombre = "Mecánico", Apellidos = "Semilla", Email = "mecanico@example.com", Telefono = "600333444",
            Dni = "87654321X", FechaNacimiento = new DateOnly(1980, 1, 1), FechaIngreso = new DateOnly(2020, 1, 1),
            Tipo = TipoTrabajador.Mecanico, Activo = activas
        });
        await db.SaveChangesAsync();
    }

    private async Task PrepararFlota(bool conPoliza) {
        await using var db = new PostgreDbContext(_catalogo);
        var concesionario = new ConcesionarioModel(0, "Motor de pruebas", "Madrid", "910111222", "motor@example.com", false, Fecha, null, null);
        db.Concesionarios.Add(concesionario);
        await db.SaveChangesAsync();
        foreach (var vehiculo in VehiculoSeeder.BuildVehiculos(Fecha)) {
            var foto = new Foto {
                Nombre = vehiculo.Matrícula + ".jpg", Ruta = "/uploads/" + vehiculo.Matrícula + ".jpg",
                Extension = ".jpg", Tamano = 100, Activo = true
            };
            db.Vehiculos.Add(vehiculo with { Foto = foto, FotoFk = foto.Nombre, ConesionarioFk = concesionario.Id });
        }
        if (conPoliza) db.Polizas.Add(new PolizaModel { Nombre = "Cobertura inicial", Descripcion = "Básica", Activo = true, EsBasica = true });
        await db.SaveChangesAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SeedAsync_FlotaYPersonasValidas_PersisteReservasPagosHistorialYEventos(bool conPoliza) {
        // Arrange
        await PrepararPersonas();
        await PrepararFlota(conPoliza);
        // Act
        await OperativaSeeder.SeedAsync(_services);
        // Assert: contextos nuevos para comprobar la persistencia, no el tracking.
        await using var usuarios = new AppDbContextUsuarios(_usuarios);
        await using var catalogo = new PostgreDbContext(_catalogo);
        var reservas = await usuarios.Reservas.Include(r => r.Lineas).Include(r => r.Pagos).Include(r => r.HistorialEstados).ToArrayAsync();
        reservas.Should().HaveCount(4);
        reservas.Select(r => r.Codigo).Should().BeEquivalentTo(["RES-SEED-0001", "RES-SEED-0002", "RES-SEED-0003", "RES-SEED-0004"]);
        reservas.Count(r => r.Estado == EstadoReserva.Confirmada).Should().Be(2);
        reservas.Count(r => r.Estado == EstadoReserva.EnCurso).Should().Be(1);
        reservas.Count(r => r.Estado == EstadoReserva.Finalizada).Should().Be(1);
        var poliza = await catalogo.Polizas.SingleOrDefaultAsync();
        foreach (var reserva in reservas) {
            reserva.Lineas.Should().HaveCount(2);
            reserva.Lineas.Sum(l => l.Subtotal).Should().Be(reserva.PrecioTotal);
            reserva.Lineas.Single(l => l.Tipo == TipoLineaReserva.Poliza).PolizaId.Should().Be(poliza?.Id);
            reserva.NombrePolizaCongelada.Should().Be(conPoliza ? "Cobertura inicial" : "Básica");
            var pago = reserva.Pagos.Should().ContainSingle().Subject;
            pago.Estado.Should().Be(EstadoPago.Aprobado);
            pago.Importe.Should().Be(reserva.PrecioTotal);
            pago.NumeroTarjeta.Should().NotBe("4242424242424242");
            _tarjetas.DescifrarNumero(pago.NumeroTarjeta).Should().Be("4242424242424242");
            pago.UltimosCuatroDigitos.Should().Be("4242");
            reserva.HistorialEstados.Should().HaveCount(reserva.Estado == EstadoReserva.Finalizada ? 4 : reserva.Estado == EstadoReserva.EnCurso ? 3 : 2);
            reserva.FechaDevolucionReal.Should().Be(reserva.Estado == EstadoReserva.Finalizada ? reserva.FechaDevolucion : null);
        }
        var partes = await catalogo.PartesTaller.ToArrayAsync();
        partes.Should().HaveCount(2);
        partes.Select(p => p.Estado).Should().BeEquivalentTo([EstadoParte.Abierto, EstadoParte.Cerrado]);
        var eventos = await usuarios.Eventos.ToArrayAsync();
        eventos.Should().HaveCount(17);
        eventos.Count(e => e.Tipo == TipoEvento.EntradaTaller).Should().Be(1);
        eventos.Count(e => e.Tipo == TipoEvento.SalidaTaller).Should().Be(1);
        eventos.Where(e => e.ReservaId != null).Select(e => e.ReservaId).Should().OnlyContain(id => reservas.Select(r => (Guid?)r.Id).Contains(id));
    }

    [Test]
    public async Task SeedAsync_SegundaEjecucion_NoDuplicaNiModificaDatosExistentes() {
        // Arrange
        await PrepararPersonas();
        await PrepararFlota(true);
        await OperativaSeeder.SeedAsync(_services);
        await using var antes = new AppDbContextUsuarios(_usuarios);
        await using var catalogoAntes = new PostgreDbContext(_catalogo);
        var reservas = await antes.Reservas.AsNoTracking().ToArrayAsync();
        // Comparar columnas persistidas, no navegaciones reconstruidas por EF.
        var pagos = await antes.Pagos.AsNoTracking().Select(p => new {
            p.Id, p.ReservaId, p.Importe, p.ImporteReembolsado, p.Divisa, p.Estado, p.Fecha,
            p.MarcaTarjeta, p.UltimosCuatroDigitos, p.NumeroTarjeta, p.ReferenciaPasarela, p.MotivoRechazo
        }).ToArrayAsync();
        var eventos = await antes.Eventos.AsNoTracking().ToArrayAsync();
        var partes = await catalogoAntes.PartesTaller.AsNoTracking().ToArrayAsync();
        // Act
        await OperativaSeeder.SeedAsync(_services);
        // Assert
        await using var despues = new AppDbContextUsuarios(_usuarios);
        await using var catalogoDespues = new PostgreDbContext(_catalogo);
        (await despues.Reservas.AsNoTracking().ToArrayAsync()).Should().BeEquivalentTo(reservas);
        (await despues.Pagos.AsNoTracking().Select(p => new {
            p.Id, p.ReservaId, p.Importe, p.ImporteReembolsado, p.Divisa, p.Estado, p.Fecha,
            p.MarcaTarjeta, p.UltimosCuatroDigitos, p.NumeroTarjeta, p.ReferenciaPasarela, p.MotivoRechazo
        }).ToArrayAsync()).Should().BeEquivalentTo(pagos);
        (await despues.Eventos.AsNoTracking().ToArrayAsync()).Should().BeEquivalentTo(eventos);
        (await catalogoDespues.PartesTaller.AsNoTracking().ToArrayAsync()).Should().BeEquivalentTo(partes);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SeedAsync_SinPersonasActivas_NoInsertaOperativa(bool personasInactivas) {
        // Arrange
        await PrepararFlota(true);
        if (personasInactivas) await PrepararPersonas(false);
        // Act
        await OperativaSeeder.SeedAsync(_services);
        // Assert
        await using var usuarios = new AppDbContextUsuarios(_usuarios);
        await using var catalogo = new PostgreDbContext(_catalogo);
        (await usuarios.Reservas.CountAsync()).Should().Be(0);
        (await usuarios.Pagos.CountAsync()).Should().Be(0);
        (await usuarios.Eventos.CountAsync()).Should().Be(0);
        (await catalogo.PartesTaller.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task SeedAsync_SinFlota_NoInsertaReservasNiPartes() {
        // Arrange
        await PrepararPersonas();
        // Act
        await OperativaSeeder.SeedAsync(_services);
        // Assert
        await using var usuarios = new AppDbContextUsuarios(_usuarios);
        await using var catalogo = new PostgreDbContext(_catalogo);
        (await usuarios.Reservas.CountAsync()).Should().Be(0);
        (await usuarios.Eventos.CountAsync()).Should().Be(0);
        (await catalogo.PartesTaller.CountAsync()).Should().Be(0);
    }
}
