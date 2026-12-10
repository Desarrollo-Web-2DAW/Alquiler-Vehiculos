using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Testcontainers.PostgreSql;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories.Reservas;

/// <summary>
/// Tests de integración del repositorio de extras contra PostgreSQL real (Testcontainers).
/// Requisitos cubiertos: RF-24.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class ExtraRepositoryTests {
    private PostgreSqlContainer? _container;
    private DbContextOptions<AppDbContextUsuarios> _options = null!;

    [OneTimeSetUp]
    public async Task ArrancarPostgreSql() {
        _container = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("extras_tests").Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await _container.StartAsync(timeout.Token);
        _options = new DbContextOptionsBuilder<AppDbContextUsuarios>().UseNpgsql(_container.GetConnectionString()).Options;
        await using var db = new AppDbContextUsuarios(_options);
        await db.Database.EnsureCreatedAsync();
    }

    [SetUp]
    public async Task LimpiarDatos() {
        await using var db = new AppDbContextUsuarios(_options);
        await db.Extras.ExecuteDeleteAsync();
    }

    [OneTimeTearDown]
    public async Task EliminarPostgreSql() {
        if (_container is not null) await _container.DisposeAsync();
    }

    private static Extra NuevoExtra(string nombre = "Silla infantil", bool activo = true) => new(
        Guid.NewGuid(),
        nombre,
        "Asiento homologado para niños de 9 a 18 kg",
        6.50m,
        activo,
        new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
        null,
        activo ? null : new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc));

    private async Task Insertar(params Extra[] extras) {
        await using var preparacion = new AppDbContextUsuarios(_options);
        preparacion.Extras.AddRange(extras);
        await preparacion.SaveChangesAsync();
    }

    private static ExtraRepository NuevoRepositorio(AppDbContextUsuarios db) =>
        new(db, new Mock<ILogger<ExtraRepository>>().Object);

    [Test]
    public async Task Create_ExtraNuevo_LoGuardaEnLaBaseDeDatos() {
        // Arrange
        var extra = NuevoExtra();
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            await repository.Create(extra);
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        var guardado = await comprobacion.Extras.SingleAsync();
        guardado.Id.Should().Be(extra.Id);
        guardado.Nombre.Should().Be("Silla infantil");
        guardado.PrecioBaseDia.Should().Be(6.50m);
        guardado.IsActive.Should().BeTrue();
    }

    [Test]
    public async Task GetById_ExtraActivo_LoDevuelve() {
        // Arrange
        var extra = NuevoExtra();
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetById(extra.Id);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Nombre.Should().Be("Silla infantil");
    }

    [Test]
    public async Task GetById_ExtraInactivo_DevuelveNull() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetById(extra.Id);

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task GetById_IdInexistente_DevuelveNull() {
        // Arrange
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetById(Guid.NewGuid());

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task GetByNombre_ExtraActivo_LoDevuelve() {
        // Arrange
        var extra = NuevoExtra("GPS");
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetByNombre("GPS");

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Id.Should().Be(extra.Id);
    }

    [Test]
    public async Task GetByNombre_ExtraInactivo_DevuelveNull() {
        // Arrange
        await Insertar(NuevoExtra("GPS", activo: false));
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetByNombre("GPS");

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task GetAll_ConActivosEInactivos_DevuelveSoloActivosOrdenadosPorNombre() {
        // Arrange
        await Insertar(NuevoExtra("Silla infantil"), NuevoExtra("GPS"), NuevoExtra("Cadenas para nieve", activo: false));
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetAll();

        // Assert
        resultado.Select(e => e.Nombre).Should().Equal("GPS", "Silla infantil");
    }

    [Test]
    public async Task GetHistorico_ConActivosEInactivos_DevuelveTodos() {
        // Arrange
        await Insertar(NuevoExtra("Silla infantil"), NuevoExtra("GPS"), NuevoExtra("Cadenas para nieve", activo: false));
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.GetHistorico();

        // Assert
        resultado.Should().HaveCount(3);
    }

    [Test]
    public async Task ExistById_ExtraInactivo_DevuelveTrue() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExistById(extra.Id);

        // Assert
        resultado.Should().BeTrue();
    }

    [Test]
    public async Task ExistById_IdInexistente_DevuelveFalse() {
        // Arrange
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExistById(Guid.NewGuid());

        // Assert
        resultado.Should().BeFalse();
    }

    [Test]
    public async Task ExistsByNombre_NombreDeOtroExtra_DevuelveTrue() {
        // Arrange
        await Insertar(NuevoExtra("GPS"));
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExistsByNombre("GPS", Guid.NewGuid());

        // Assert
        resultado.Should().BeTrue();
    }

    [Test]
    public async Task ExistsByNombre_NombreDelPropioExtra_DevuelveFalse() {
        // Arrange
        var extra = NuevoExtra("GPS");
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExistsByNombre("GPS", extra.Id);

        // Assert
        resultado.Should().BeFalse();
    }

    [Test]
    public async Task ExistsByNombre_ExtraInactivo_ConservaElNombreOcupado() {
        // Arrange
        await Insertar(NuevoExtra("GPS", activo: false));
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExistsByNombre("GPS");

        // Assert
        resultado.Should().BeTrue();
    }

    [Test]
    public async Task Update_ExtraActivo_GuardaLosCambios() {
        // Arrange
        var extra = NuevoExtra();
        await Insertar(extra);
        var cambios = extra with { Nombre = "Silla elevadora", Descripción = "Elevador para niños de 15 a 36 kg", PrecioBaseDia = 4.25m };
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            var resultado = await repository.Update(extra.Id, cambios);
            resultado.Should().NotBeNull();
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        var guardado = await comprobacion.Extras.SingleAsync();
        guardado.Nombre.Should().Be("Silla elevadora");
        guardado.Descripción.Should().Be("Elevador para niños de 15 a 36 kg");
        guardado.PrecioBaseDia.Should().Be(4.25m);
        guardado.UpdatedAt.Should().NotBeNull();
    }

    [Test]
    public async Task Update_ExtraInactivo_DevuelveNull() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.Update(extra.Id, extra with { Nombre = "Silla elevadora" });

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task SoftDelete_ExtraActivo_LoDaDeBaja() {
        // Arrange
        var extra = NuevoExtra();
        await Insertar(extra);
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            var resultado = await repository.SoftDelete(extra.Id);
            resultado.Should().BeTrue();
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        var guardado = await comprobacion.Extras.SingleAsync();
        guardado.IsActive.Should().BeFalse();
        guardado.DeletedAt.Should().NotBeNull();
    }

    [Test]
    public async Task SoftDelete_ExtraYaDadoDeBaja_DevuelveFalse() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.SoftDelete(extra.Id);

        // Assert
        resultado.Should().BeFalse();
    }

    [Test]
    public async Task Restore_ExtraInactivo_QuitaLaFechaDeBaja() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            var resultado = await repository.Restore(extra.Id);
            resultado.Should().NotBeNull();
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        var guardado = await comprobacion.Extras.SingleAsync();
        guardado.DeletedAt.Should().BeNull();
        guardado.UpdatedAt.Should().NotBeNull();
    }

    [Test]
    public async Task Restore_ExtraInactivo_LoVuelveAActivar() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            await repository.Restore(extra.Id);
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        var guardado = await comprobacion.Extras.SingleAsync();
        guardado.IsActive.Should().BeTrue();
    }

    [Test]
    public async Task Restore_ExtraActivo_DevuelveNull() {
        // Arrange
        var extra = NuevoExtra();
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.Restore(extra.Id);

        // Assert
        resultado.Should().BeNull();
    }

    [Test]
    public async Task HardDelete_ExtraExistente_LoBorraDeLaTabla() {
        // Arrange
        var extra = NuevoExtra(activo: false);
        await Insertar(extra);
        await using (var db = new AppDbContextUsuarios(_options)) {
            var repository = NuevoRepositorio(db);

            // Act
            var resultado = await repository.HardDelete(extra.Id);
            resultado.Should().BeTrue();
        }

        // Assert
        await using var comprobacion = new AppDbContextUsuarios(_options);
        (await comprobacion.Extras.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task HardDelete_IdInexistente_DevuelveFalse() {
        // Arrange
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.HardDelete(Guid.NewGuid());

        // Assert
        resultado.Should().BeFalse();
    }

    [Test]
    public async Task ExtraTieneReservasReferenciadas_SinLineasDeReserva_DevuelveFalse() {
        // Arrange
        var extra = NuevoExtra();
        await Insertar(extra);
        await using var db = new AppDbContextUsuarios(_options);
        var repository = NuevoRepositorio(db);

        // Act
        var resultado = await repository.ExtraTieneReservasReferenciadas(extra.Id);

        // Assert
        resultado.Should().BeFalse();
    }
}
