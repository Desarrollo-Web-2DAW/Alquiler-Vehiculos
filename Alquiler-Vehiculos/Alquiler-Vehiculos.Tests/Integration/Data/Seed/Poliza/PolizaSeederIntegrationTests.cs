using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Data.Seed.Poliza;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Services.Reservas;
using Microsoft.Extensions.Logging.Abstractions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Testcontainers.PostgreSql;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Integration.Data.Seed.Poliza;

/// <summary>Comprueba las migraciones y la inicialización de pólizas con PostgreSQL aislado (RF-23, RI-03).</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class PolizaSeederIntegrationTests {
    private static readonly DateTime FechaCreacion = new(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("polizas_inicializacion_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    private DbContextOptions<PostgreDbContext> _opciones = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        try {
            await _postgres.StartAsync();
            _opciones = new DbContextOptionsBuilder<PostgreDbContext>()
                .UseNpgsql(_postgres.GetConnectionString())
                .Options;

            await using var context = NuevoContexto();
            await context.Database.MigrateAsync();
        } catch {
            await _postgres.DisposeAsync();
            throw;
        }
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        await _postgres.DisposeAsync();
    }

    [SetUp]
    public async Task SetUp() {
        await using var context = NuevoContexto();
        await context.Polizas.ExecuteDeleteAsync();
    }

    [Test]
    public async Task EnsureBasicaAsync_TablaVacia_CreaSoloLaBasica() {
        // Arrange
        await using var context = NuevoContexto();

        // Act
        await PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await using var comprobacion = NuevoContexto();
        var polizas = await comprobacion.Polizas.AsNoTracking().ToListAsync();
        polizas.Should().ContainSingle();
        polizas[0].EsBasica.Should().BeTrue();
        polizas[0].Id.Should().NotBe(Guid.Empty);
        polizas[0].Activo.Should().BeTrue();
        polizas[0].IsDeleted.Should().BeFalse();
        polizas[0].IncrementoDiario.Should().Be(0m);
        (await comprobacion.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task EnsureBasicaAsync_BasicaExistente_ConservaDatosSinDuplicar() {
        // Arrange
        var fecha = new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc);
        var basica = new PolizaModel {
            Nombre = "Seguro mínimo renombrado",
            Descripcion = "Descripción editada por el administrador.",
            EsBasica = true,
            Activo = true,
            IncrementoDiario = 0m,
            CreatedAt = fecha,
            UpdatedAt = fecha
        };
        var otra = new PolizaModel {
            Nombre = "Cobertura adicional",
            Descripcion = "Datos reales que deben conservarse.",
            Activo = true,
            IncrementoDiario = 7m,
            CreatedAt = fecha
        };
        await using var context = NuevoContexto();
        context.Polizas.AddRange(basica, otra);
        await context.SaveChangesAsync();

        // Act
        await PolizaSeeder.EnsureBasicaAsync(context);
        await PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await using var comprobacion = NuevoContexto();
        (await comprobacion.Polizas.CountAsync()).Should().Be(2);
        var guardada = await comprobacion.Polizas.AsNoTracking().SingleAsync(p => p.EsBasica);
        guardada.Should().BeEquivalentTo(basica);
        var otraGuardada = await comprobacion.Polizas.AsNoTracking().SingleAsync(p => p.Id == otra.Id);
        otraGuardada.Should().BeEquivalentTo(otra);
    }

    [Test]
    public async Task EnsureBasicaAsync_DatosAnterioresSinMarca_NoLosReinterpreta() {
        // Arrange
        var anterior = new PolizaModel {
            Nombre = "Póliza base",
            Descripcion = "Nombre y precio no bastan para marcar una póliza antigua.",
            Activo = true,
            IncrementoDiario = 0m,
            CreatedAt = FechaCreacion
        };
        await using var context = NuevoContexto();
        context.Polizas.Add(anterior);
        await context.SaveChangesAsync();

        // Act
        Func<Task> inicializar = () => PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await inicializar.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*ninguna está marcada como básica*");
        await using var comprobacion = NuevoContexto();
        var guardadas = await comprobacion.Polizas.AsNoTracking().ToListAsync();
        guardadas.Should().ContainSingle().Which.Should().BeEquivalentTo(anterior);
    }

    [Test]
    public async Task EnsureBasicaAsync_VariasBasicas_DetieneLaInicializacionSinCorregirlas() {
        // Arrange
        var basicas = new[] {
            new PolizaModel { Nombre = "Básica A", EsBasica = true, Activo = true, CreatedAt = FechaCreacion },
            new PolizaModel { Nombre = "Básica B", EsBasica = true, Activo = true, CreatedAt = FechaCreacion }
        };
        await using var context = NuevoContexto();
        context.Polizas.AddRange(basicas);
        await context.SaveChangesAsync();

        // Act
        Func<Task> inicializar = () => PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await inicializar.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*varias pólizas marcadas como básicas*");
        await using var comprobacion = NuevoContexto();
        (await comprobacion.Polizas.AsNoTracking().ToListAsync()).Should().BeEquivalentTo(basicas);
    }

    [TestCase(false, false, 0)]
    [TestCase(true, true, 0)]
    [TestCase(true, false, 5)]
    public async Task EnsureBasicaAsync_BasicaIncoherente_NoLaReparaAutomaticamente(bool activa, bool eliminada, int incremento) {
        // Arrange
        var basica = new PolizaModel {
            Nombre = "Básica con datos incoherentes",
            EsBasica = true,
            Activo = activa,
            IsDeleted = eliminada,
            IncrementoDiario = incremento,
            CreatedAt = FechaCreacion
        };
        await using var context = NuevoContexto();
        context.Polizas.Add(basica);
        await context.SaveChangesAsync();

        // Act
        Func<Task> inicializar = () => PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await inicializar.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*debe estar activa, no eliminada y con incremento diario cero*");
        await using var comprobacion = NuevoContexto();
        var guardada = await comprobacion.Polizas.AsNoTracking().SingleAsync();
        guardada.Should().BeEquivalentTo(basica);
    }

    [Test]
    public async Task SeedAsync_Development_CargaBasicaYTresEjemplos() {
        // Arrange
        await using var context = NuevoContexto();

        // Act
        await PolizaSeeder.SeedAsync(context);
        await PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await using var comprobacion = NuevoContexto();
        var polizas = await comprobacion.Polizas.AsNoTracking().ToListAsync();
        polizas.Should().HaveCount(4);
        polizas.Should().OnlyContain(p => p.Activo && !p.IsDeleted && p.Id != Guid.Empty);
        polizas.Select(p => p.Id).Should().OnlyHaveUniqueItems();
        polizas.Where(p => p.EsBasica).Should().ContainSingle().Which.IncrementoDiario.Should().Be(0m);
        polizas.Count(p => !p.EsBasica).Should().Be(3);
    }

    [Test]
    public async Task SeedAsync_Repetida_NoDuplicaNiSustituyeLasPolizas() {
        // Arrange
        await using var context = NuevoContexto();
        await PolizaSeeder.SeedAsync(context);
        var anteriores = await context.Polizas.AsNoTracking().ToListAsync();

        // Act
        await PolizaSeeder.SeedAsync(context);
        await PolizaSeeder.EnsureBasicaAsync(context);

        // Assert
        await using var comprobacion = NuevoContexto();
        var actuales = await comprobacion.Polizas.AsNoTracking().ToListAsync();
        actuales.Should().BeEquivalentTo(anteriores);
    }

    [Test]
    public async Task FindPolizaAsync_SinSeleccion_DevuelveLaBasicaRealAunqueSeRenombre() {
        // Arrange
        await using var context = NuevoContexto();
        var basica = new PolizaModel {
            Nombre = "Seguro mínimo renombrado", EsBasica = true, Activo = true
        };
        context.Polizas.Add(basica);
        await context.SaveChangesAsync();
        var provider = CrearProvider(context);

        // Act
        var resultado = await provider.FindPolizaAsync(null);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Id.Should().Be(basica.Id);
        resultado.Nombre.Should().Be(basica.Nombre);
        resultado.IncrementoDiario.Should().Be(0m);
    }

    [Test]
    public async Task FindPolizaAsync_AmpliadaSeleccionada_DevuelveSuTarifaReal() {
        // Arrange
        await using var context = NuevoContexto();
        await PolizaSeeder.SeedAsync(context);
        var ampliada = await context.Polizas.AsNoTracking().SingleAsync(p => p.IncrementoDiario == 10m);
        var provider = CrearProvider(context);

        // Act
        var resultado = await provider.FindPolizaAsync(ampliada.Id);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Id.Should().Be(ampliada.Id);
        resultado.Nombre.Should().Be(ampliada.Nombre);
        resultado.IncrementoDiario.Should().Be(10m);
    }

    [TestCase(false, false)]
    [TestCase(true, true)]
    public async Task FindPolizaAsync_PolizaNoDisponible_NoLaSustituyePorLaBasica(bool activa, bool eliminada) {
        // Arrange
        await using var context = NuevoContexto();
        await PolizaSeeder.SeedAsync(context);
        var poliza = new PolizaModel {
            Nombre = "No disponible", Activo = activa, IsDeleted = eliminada, IncrementoDiario = 7m
        };
        context.Polizas.Add(poliza);
        await context.SaveChangesAsync();
        var provider = CrearProvider(context);

        // Act
        var resultado = await provider.FindPolizaAsync(poliza.Id);

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task FindPolizaAsync_IdInexistente_NoInventaUnaPolizaGratuita() {
        // Arrange
        await using var context = NuevoContexto();
        await PolizaSeeder.SeedAsync(context);
        var provider = CrearProvider(context);

        // Act
        var resultado = await provider.FindPolizaAsync(Guid.NewGuid());

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task FindPolizaAsync_SinBasica_NoInventaUnaPoliza() {
        // Arrange
        await using var context = NuevoContexto();
        var provider = CrearProvider(context);

        // Act
        var resultado = await provider.FindPolizaAsync(null);

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task SoftDelete_PolizaCatalogo_ConservaDatosYDejaDeOfrecerseEnReservas() {
        // Arrange
        await using var context = NuevoContexto();
        var repository = new PolizaRepository(context, NullLogger<PolizaRepository>.Instance);
        var poliza = await repository.Create(new PolizaModel {
            Nombre = "Cobertura adicional", Descripcion = "Cobertura mínima incluida", Activo = true, IncrementoDiario = 7m
        });

        // Act
        var eliminada = await repository.SoftDelete(poliza.Id);

        // Assert
        eliminada.Should().BeTrue();
        await using var comprobacion = NuevoContexto();
        var guardada = await comprobacion.Polizas.AsNoTracking().SingleAsync(p => p.Id == poliza.Id);
        guardada.Activo.Should().BeFalse();
        guardada.IsDeleted.Should().BeTrue();
        guardada.IncrementoDiario.Should().Be(7m);
        guardada.DeletedAt.Should().NotBeNull();
        var provider = CrearProvider(comprobacion);
        (await provider.FindPolizaAsync(poliza.Id)).Should().BeNull();
    }

    private static CatalogoReservaProvider CrearProvider(PostgreDbContext context) =>
        new(
            context,
            new PolizaRepository(context, NullLogger<PolizaRepository>.Instance),
            new Mock<IExtraRepository>().Object,
            NullLogger<CatalogoReservaProvider>.Instance);

    private PostgreDbContext NuevoContexto() {
        return new PostgreDbContext(_opciones);
    }
}
