using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Models.Usuarios.Trabajadores;
using Alquiler_Vehiculos.Models.Valoraciones;
using Alquiler_Vehiculos.Repositories.Valoraciones;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories.Valoraciones;

/// <summary>
/// Pruebas de integración de <see cref="ValoracionesRepository"/> contra PostgreSQL real
/// (Testcontainers + MigrateAsync). Cubren todas las ramas de cada operación: existe / no existe,
/// creación correcta y violaciones de restricciones (reserva única, claves foráneas),
/// actualización de una valoración existente o inexistente, borrado con y sin filas afectadas,
/// y las consultas por id, reserva y vehículo.
/// </summary>
[TestFixture]
[Category("Integration")]
public class ValoracionesRepositoryTests {
    private const string VehiculoA = "VEH-VAL-001";
    private const string VehiculoB = "VEH-VAL-002";
    private static readonly DateTime FechaBase = new(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("test_valoraciones_db")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    private DbContextOptions<AppDbContextUsuarios> _opciones = null!;
    private Guid _clienteId;
    private Guid _trabajadorId;
    private int _secuenciaReservas;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() {
        await _postgres.StartAsync();

        _opciones = new DbContextOptionsBuilder<AppDbContextUsuarios>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

        await using var db = NuevoContexto();
        await db.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown() {
        await _postgres.DisposeAsync();
    }

    [SetUp]
    public async Task SetUp() {
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString())) {
            await connection.OpenAsync();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                TRUNCATE TABLE "valoraciones", "pagos", "cambios_estado_reserva", "lineas_reserva",
                               "reservas", "clientes", "trabajadores"
                RESTART IDENTITY CASCADE;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        _secuenciaReservas = 0;

        await using var db = NuevoContexto();
        var cliente = new Cliente {
            Id = Guid.NewGuid(),
            Nombre = "Ana",
            Apellidos = "García",
            Email = "ana.valoraciones@test.com",
            Telefono = "600111222",
            FechaNacimiento = new DateOnly(1995, 5, 10),
            Dni = "12345678Z"
        };
        var trabajador = new Trabajador {
            Id = Guid.NewGuid(),
            Nombre = "Carlos",
            Apellidos = "López",
            Email = "carlos.valoraciones@test.com",
            Telefono = "600333444",
            FechaNacimiento = new DateOnly(1990, 3, 15),
            Dni = "87654321X",
            FechaIngreso = new DateOnly(2025, 1, 10),
            Tipo = TipoTrabajador.Operaciones
        };
        db.Clientes.Add(cliente);
        db.Trabajadores.Add(trabajador);
        await db.SaveChangesAsync();

        _clienteId = cliente.Id;
        _trabajadorId = trabajador.Id;
    }

    // ---------------------------------------------------------------- ExistsByReservaId

    [Test]
    public async Task ExistsByReservaId_ConValoracion_DevuelveTrue() {
        // Arrange
        var valoracion = await PersistirValoracionAsync(VehiculoA);

        // Act
        await using var db = NuevoContexto();
        var existe = await CrearRepo(db).ExistsByReservaId(valoracion.ReservaId);

        // Assert
        existe.Should().BeTrue();
    }

    [Test]
    public async Task ExistsByReservaId_ReservaSinValoracion_DevuelveFalse() {
        // Arrange
        await PersistirValoracionAsync(VehiculoA);
        var reservaSinValorar = await PersistirReservaAsync(VehiculoB);

        // Act
        await using var db = NuevoContexto();
        var existe = await CrearRepo(db).ExistsByReservaId(reservaSinValorar);

        // Assert
        existe.Should().BeFalse();
    }

    [Test]
    public async Task ExistsByReservaId_ReservaInexistente_DevuelveFalse() {
        // Act
        await using var db = NuevoContexto();
        var existe = await CrearRepo(db).ExistsByReservaId(Guid.NewGuid());

        // Assert
        existe.Should().BeFalse();
    }

    // ---------------------------------------------------------------- Create

    [Test]
    public async Task Create_ConDatosValidos_GuardaYDevuelveLaValoracion() {
        // Arrange
        var reservaId = await PersistirReservaAsync(VehiculoA);
        var valoracion = NuevaValoracion(reservaId, VehiculoA, 5, "Excelente", FechaBase);

        // Act
        Valoracion creada;
        await using (var db = NuevoContexto()) {
            creada = await CrearRepo(db).Create(valoracion);
        }

        // Assert
        creada.Should().BeSameAs(valoracion);

        await using var dbRead = NuevoContexto();
        var guardada = await dbRead.Valoraciones.AsNoTracking().SingleAsync();
        guardada.Should().BeEquivalentTo(new {
            valoracion.Id,
            ReservaId = reservaId,
            VehiculoId = VehiculoA,
            ClienteId = _clienteId,
            Puntuacion = 5,
            Texto = "Excelente",
            Fecha = FechaBase,
            CreatedAt = FechaBase,
            UpdatedAt = (DateTime?)null
        });
    }

    [Test]
    public async Task Create_SegundaValoracionDeLaMismaReserva_LanzaExcepcionPorIndiceUnico() {
        // Arrange
        var existente = await PersistirValoracionAsync(VehiculoA);
        var duplicada = NuevaValoracion(existente.ReservaId, VehiculoA, 1, "Duplicada", FechaBase);

        // Act
        await using var db = NuevoContexto();
        var act = () => CrearRepo(db).Create(duplicada);

        // Assert
        var ex = await act.Should().ThrowAsync<DbUpdateException>();
        ex.Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be("UX_valoraciones_reserva");
        (await ContarValoracionesAsync()).Should().Be(1);
    }

    [Test]
    public async Task Create_ConReservaInexistente_LanzaExcepcionPorClaveForanea() {
        // Arrange
        var valoracion = NuevaValoracion(Guid.NewGuid(), VehiculoA, 4, "Sin reserva", FechaBase);

        // Act
        await using var db = NuevoContexto();
        var act = () => CrearRepo(db).Create(valoracion);

        // Assert
        var ex = await act.Should().ThrowAsync<DbUpdateException>();
        ex.Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        (await ContarValoracionesAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ConClienteInexistente_LanzaExcepcionPorClaveForanea() {
        // Arrange
        var reservaId = await PersistirReservaAsync(VehiculoA);
        var valoracion = NuevaValoracion(reservaId, VehiculoA, 4, "Sin cliente", FechaBase) with {
            ClienteId = Guid.NewGuid()
        };

        // Act
        await using var db = NuevoContexto();
        var act = () => CrearRepo(db).Create(valoracion);

        // Assert
        var ex = await act.Should().ThrowAsync<DbUpdateException>();
        ex.Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        (await ContarValoracionesAsync()).Should().Be(0);
    }

    // ---------------------------------------------------------------- Update

    [Test]
    public async Task Update_ValoracionExistente_ActualizaPuntuacionTextoFechaYFechaDeModificacion() {
        // Arrange
        var original = await PersistirValoracionAsync(VehiculoA, puntuacion: 2, texto: "Regular");
        var nuevaFecha = FechaBase.AddDays(7);
        var cambios = original with { Puntuacion = 5, Texto = "Al final, genial", Fecha = nuevaFecha };
        var antes = DateTime.UtcNow;

        // Act
        Valoracion? actualizada;
        await using (var db = NuevoContexto()) {
            actualizada = await CrearRepo(db).Update(original.Id, cambios);
        }

        // Assert
        actualizada.Should().NotBeNull();
        actualizada!.Puntuacion.Should().Be(5);
        actualizada.Texto.Should().Be("Al final, genial");
        actualizada.Fecha.Should().Be(nuevaFecha);
        actualizada.UpdatedAt.Should().NotBeNull()
            .And.BeOnOrAfter(antes.AddSeconds(-1))
            .And.BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        await using var dbRead = NuevoContexto();
        var guardada = await dbRead.Valoraciones.AsNoTracking().SingleAsync(v => v.Id == original.Id);
        guardada.Puntuacion.Should().Be(5);
        guardada.Texto.Should().Be("Al final, genial");
        guardada.Fecha.Should().Be(nuevaFecha);
        guardada.UpdatedAt.Should().BeCloseTo(actualizada.UpdatedAt!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Test]
    public async Task Update_ValoracionExistente_ConservaLosDatosNoEditables() {
        // Arrange
        var original = await PersistirValoracionAsync(VehiculoA);
        var cambios = original with {
            Puntuacion = 1,
            Texto = "Intento cambiar todo",
            ReservaId = Guid.NewGuid(),
            ClienteId = Guid.NewGuid(),
            VehiculoId = VehiculoB,
            CreatedAt = FechaBase.AddYears(-1)
        };

        // Act
        await using (var db = NuevoContexto()) {
            await CrearRepo(db).Update(original.Id, cambios);
        }

        // Assert
        await using var dbRead = NuevoContexto();
        var guardada = await dbRead.Valoraciones.AsNoTracking().SingleAsync(v => v.Id == original.Id);
        guardada.Should().BeEquivalentTo(new {
            original.Id,
            original.ReservaId,
            original.ClienteId,
            original.VehiculoId,
            original.CreatedAt
        });
    }

    [Test]
    public async Task Update_ValoracionInexistente_DevuelveNullYNoModificaNada() {
        // Arrange
        var existente = await PersistirValoracionAsync(VehiculoA, puntuacion: 3, texto: "Sin cambios");
        var cambios = existente with { Puntuacion = 5, Texto = "No debería aplicarse" };

        // Act
        Valoracion? resultado;
        await using (var db = NuevoContexto()) {
            resultado = await CrearRepo(db).Update(Guid.NewGuid(), cambios);
        }

        // Assert
        resultado.Should().BeNull();

        await using var dbRead = NuevoContexto();
        var guardada = await dbRead.Valoraciones.AsNoTracking().SingleAsync();
        guardada.Puntuacion.Should().Be(3);
        guardada.Texto.Should().Be("Sin cambios");
        guardada.UpdatedAt.Should().BeNull();
    }

    // ---------------------------------------------------------------- Delete

    [Test]
    public async Task Delete_ValoracionExistente_DevuelveTrueYSoloBorraEsa() {
        // Arrange
        var aBorrar = await PersistirValoracionAsync(VehiculoA);
        var aConservar = await PersistirValoracionAsync(VehiculoB);

        // Act
        bool borrada;
        await using (var db = NuevoContexto()) {
            borrada = await CrearRepo(db).Delete(aBorrar.Id);
        }

        // Assert
        borrada.Should().BeTrue();

        await using var dbRead = NuevoContexto();
        var restantes = await dbRead.Valoraciones.AsNoTracking().Select(v => v.Id).ToListAsync();
        restantes.Should().ContainSingle().Which.Should().Be(aConservar.Id);
    }

    [Test]
    public async Task Delete_ValoracionInexistente_DevuelveFalseYNoBorraNada() {
        // Arrange
        await PersistirValoracionAsync(VehiculoA);

        // Act
        bool borrada;
        await using (var db = NuevoContexto()) {
            borrada = await CrearRepo(db).Delete(Guid.NewGuid());
        }

        // Assert
        borrada.Should().BeFalse();
        (await ContarValoracionesAsync()).Should().Be(1);
    }

    [Test]
    public async Task Delete_DosVecesLaMismaValoracion_LaSegundaDevuelveFalse() {
        // Arrange
        var valoracion = await PersistirValoracionAsync(VehiculoA);
        await using var db = NuevoContexto();
        var repo = CrearRepo(db);

        // Act
        var primera = await repo.Delete(valoracion.Id);
        var segunda = await repo.Delete(valoracion.Id);

        // Assert
        primera.Should().BeTrue();
        segunda.Should().BeFalse();
    }

    // ---------------------------------------------------------------- GetById

    [Test]
    public async Task GetById_ValoracionExistente_LaDevuelveSinSeguimiento() {
        // Arrange
        var valoracion = await PersistirValoracionAsync(VehiculoA, puntuacion: 4, texto: "Bien");

        // Act
        await using var db = NuevoContexto();
        var encontrada = await CrearRepo(db).GetById(valoracion.Id);

        // Assert
        encontrada.Should().NotBeNull();
        encontrada!.Should().BeEquivalentTo(new {
            valoracion.Id, valoracion.ReservaId, valoracion.ClienteId,
            VehiculoId = VehiculoA, Puntuacion = 4, Texto = "Bien"
        });
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Test]
    public async Task GetById_ValoracionInexistente_DevuelveNull() {
        // Arrange
        await PersistirValoracionAsync(VehiculoA);

        // Act
        await using var db = NuevoContexto();
        var encontrada = await CrearRepo(db).GetById(Guid.NewGuid());

        // Assert
        encontrada.Should().BeNull();
    }

    // ---------------------------------------------------------------- GetByReservaId

    [Test]
    public async Task GetByReservaId_ReservaConValoracion_DevuelveSuValoracionSinSeguimiento() {
        // Arrange
        var buscada = await PersistirValoracionAsync(VehiculoA);
        await PersistirValoracionAsync(VehiculoB);

        // Act
        await using var db = NuevoContexto();
        var encontrada = await CrearRepo(db).GetByReservaId(buscada.ReservaId);

        // Assert
        encontrada.Should().NotBeNull();
        encontrada!.Id.Should().Be(buscada.Id);
        encontrada.ReservaId.Should().Be(buscada.ReservaId);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Test]
    public async Task GetByReservaId_ReservaSinValoracion_DevuelveNull() {
        // Arrange
        await PersistirValoracionAsync(VehiculoA);
        var reservaSinValorar = await PersistirReservaAsync(VehiculoB);

        // Act
        await using var db = NuevoContexto();
        var encontrada = await CrearRepo(db).GetByReservaId(reservaSinValorar);

        // Assert
        encontrada.Should().BeNull();
    }

    // ---------------------------------------------------------------- GetByVehiculoId

    [Test]
    public async Task GetByVehiculoId_ConVariasValoraciones_DevuelveSoloLasDelVehiculoOrdenadasPorFechaDescendente() {
        // Arrange
        var antigua = await PersistirValoracionAsync(VehiculoA, fecha: FechaBase);
        var reciente = await PersistirValoracionAsync(VehiculoA, fecha: FechaBase.AddDays(10));
        var intermedia = await PersistirValoracionAsync(VehiculoA, fecha: FechaBase.AddDays(5));
        await PersistirValoracionAsync(VehiculoB, fecha: FechaBase.AddDays(20));

        // Act
        await using var db = NuevoContexto();
        var resultado = (await CrearRepo(db).GetByVehiculoId(VehiculoA)).ToList();

        // Assert
        resultado.Select(v => v.Id).Should().Equal(reciente.Id, intermedia.Id, antigua.Id);
        resultado.Should().OnlyContain(v => v.VehiculoId == VehiculoA);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Test]
    public async Task GetByVehiculoId_VehiculoSinValoraciones_DevuelveListaVacia() {
        // Arrange
        await PersistirValoracionAsync(VehiculoA);

        // Act
        await using var db = NuevoContexto();
        var resultado = await CrearRepo(db).GetByVehiculoId(VehiculoB);

        // Assert
        resultado.Should().NotBeNull().And.BeEmpty();
    }

    [Test]
    public async Task GetByVehiculoId_SinNingunaValoracion_DevuelveListaVacia() {
        // Act
        await using var db = NuevoContexto();
        var resultado = await CrearRepo(db).GetByVehiculoId(VehiculoA);

        // Assert
        resultado.Should().NotBeNull().And.BeEmpty();
    }

    // ---------------------------------------------------------------- Helpers

    private AppDbContextUsuarios NuevoContexto() => new(_opciones);

    private static ValoracionesRepository CrearRepo(AppDbContextUsuarios db) =>
        new(db, NullLogger<ValoracionesRepository>.Instance);

    private Valoracion NuevaValoracion(Guid reservaId, string vehiculoId, int puntuacion, string texto, DateTime fecha) => new() {
        Id = Guid.NewGuid(),
        ReservaId = reservaId,
        VehiculoId = vehiculoId,
        ClienteId = _clienteId,
        Puntuacion = puntuacion,
        Texto = texto,
        Fecha = fecha,
        CreatedAt = fecha,
        UpdatedAt = null
    };

    /// <summary>Guarda directamente (sin pasar por el repositorio) una reserva y su valoración.</summary>
    private async Task<Valoracion> PersistirValoracionAsync(
        string vehiculoId, int puntuacion = 4, string texto = "Buen coche", DateTime? fecha = null) {
        var reservaId = await PersistirReservaAsync(vehiculoId);
        var valoracion = NuevaValoracion(reservaId, vehiculoId, puntuacion, texto, fecha ?? FechaBase);

        await using var db = NuevoContexto();
        db.Valoraciones.Add(valoracion);
        await db.SaveChangesAsync();
        return valoracion;
    }

    /// <summary>
    /// Guarda una reserva del cliente de prueba. Cada reserva usa un intervalo distinto para no
    /// chocar con la restricción de solape de reservas sobre el mismo vehículo.
    /// </summary>
    private async Task<Guid> PersistirReservaAsync(string vehiculoId) {
        var n = ++_secuenciaReservas;
        var inicio = FechaBase.AddDays(n * 10);
        var reserva = new Reserva {
            Id = Guid.NewGuid(),
            Codigo = $"RES-VAL-{n:D4}",
            ClienteId = _clienteId,
            TrabajadorId = _trabajadorId,
            VehiculoId = vehiculoId,
            FechaRecogida = inicio,
            FechaDevolucion = inicio.AddDays(3),
            ExpiraEn = DateTime.UtcNow.AddMinutes(30),
            Estado = EstadoReserva.Finalizada,
            PrecioBaseDiaCongelado = 40m,
            NombrePolizaCongelada = "Básica",
            IncrementoPolizaDiaCongelado = 10m,
            PrecioTotal = 150m
        };

        await using var db = NuevoContexto();
        db.Reservas.Add(reserva);
        await db.SaveChangesAsync();
        return reserva.Id;
    }

    private async Task<int> ContarValoracionesAsync() {
        await using var db = NuevoContexto();
        return await db.Valoraciones.CountAsync();
    }
}
