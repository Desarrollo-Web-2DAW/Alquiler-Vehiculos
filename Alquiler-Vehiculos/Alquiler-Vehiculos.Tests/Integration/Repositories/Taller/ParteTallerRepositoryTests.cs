using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Repositories.Taller;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories.Taller;

/// <summary>
/// Tests de integración de <see cref="ParteTallerRepository"/> contra PostgreSQL real.
/// Requisitos cubiertos: RF-08 (un solo parte abierto por vehículo, garantizado por el índice
/// único parcial incluso con peticiones simultáneas), RF-05 (los partes viven en el contexto
/// del vehículo, con clave foránea) y CU-08 (abiertos e historial ordenados por fecha).
/// </summary>
[Category("Integration")]
public class ParteTallerRepositoryTests : RepositoryTestBase {
    private static readonly DateTime Entrada = new(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);

    private ParteTallerRepository CrearRepositorio(PostgreDbContext db) =>
        new(db, NullLogger<ParteTallerRepository>.Instance);

    private static ParteTaller Parte(string vehiculoId, EstadoParte estado = EstadoParte.Abierto,
        DateTime? fecha = null) => new() {
            VehiculoId = vehiculoId,
            Descripcion = "Revisión de frenos",
            QuienLoTramita = Guid.NewGuid(),
            Estado = estado,
            Fecha = fecha ?? Entrada
        };

    private async Task<List<ParteTaller>> LeerPartesEnBaseDeDatos() {
        await using var db = CrearContexto();
        return await db.PartesTaller.AsNoTracking().ToListAsync();
    }

    #region Alta y regla «un solo parte abierto» (RF-08)

    [Test]
    public async Task Agregar_ParteNuevo_LoPersisteConTodosSusDatos() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        var parte = Parte(vehiculo.Id);

        // Act
        await using var db = CrearContexto();
        var añadido = await CrearRepositorio(db).AgregarAsync(parte);

        // Assert: se lee con otro contexto, así que viene de la base de datos y no de la caché de EF.
        añadido.Should().BeTrue();
        var guardados = await LeerPartesEnBaseDeDatos();
        guardados.Should().ContainSingle().Which.Should().BeEquivalentTo(parte);
    }

    [Test]
    public async Task Agregar_SegundoParteAbiertoDelMismoVehiculo_DevuelveFalseYDejaElContextoUsable() {
        // Arrange
        var vehiculo = await GuardarVehiculo("1234BCD");
        var otro = await GuardarVehiculo("5678FGH");
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        await repositorio.AgregarAsync(Parte(vehiculo.Id));

        // Act
        var duplicado = await repositorio.AgregarAsync(Parte(vehiculo.Id));
        // El parte rechazado no debe reintentarse en el siguiente guardado del mismo contexto.
        var deOtroVehiculo = await repositorio.AgregarAsync(Parte(otro.Id));

        // Assert
        duplicado.Should().BeFalse();
        deOtroVehiculo.Should().BeTrue();
        var guardados = await LeerPartesEnBaseDeDatos();
        guardados.Should().HaveCount(2);
        guardados.Count(p => p.VehiculoId == vehiculo.Id).Should().Be(1);
    }

    [Test]
    public async Task Agregar_DosPeticionesSimultaneas_SoloUnaAbreElParte() {
        // Arrange: dos contextos independientes, como dos peticiones HTTP a la vez.
        var vehiculo = await GuardarVehiculo();
        await using var db1 = CrearContexto();
        await using var db2 = CrearContexto();

        // Act
        var resultados = await Task.WhenAll(
            CrearRepositorio(db1).AgregarAsync(Parte(vehiculo.Id)),
            CrearRepositorio(db2).AgregarAsync(Parte(vehiculo.Id)));

        // Assert: el índice único parcial decide, sin consultar antes.
        resultados.Should().ContainSingle(r => r);
        (await LeerPartesEnBaseDeDatos()).Should().ContainSingle();
    }

    [Test]
    public async Task Agregar_TrasCerrarElAnterior_PermiteAbrirOtroYConservaElHistorial() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        var primero = Parte(vehiculo.Id);
        await repositorio.AgregarAsync(primero);
        primero.Estado = EstadoParte.Cerrado;
        await repositorio.ActualizarAsync(primero);

        // Act
        var segundo = await repositorio.AgregarAsync(Parte(vehiculo.Id, fecha: Entrada.AddDays(3)));

        // Assert: el índice solo cuenta los partes abiertos.
        segundo.Should().BeTrue();
        (await repositorio.ObtenerPorVehiculoAsync(vehiculo.Id)).Should().HaveCount(2);
    }

    [Test]
    public async Task Agregar_VehiculoInexistente_LoRechazaLaClaveForanea() {
        // Arrange
        await using var db = CrearContexto();

        // Act
        var accion = () => CrearRepositorio(db).AgregarAsync(Parte("NOEXISTE001"));

        // Assert
        await accion.Should().ThrowAsync<DbUpdateException>();
        (await LeerPartesEnBaseDeDatos()).Should().BeEmpty();
    }

    [Test]
    public async Task BorrarVehiculo_ConPartes_LoImpideParaConservarElHistorial() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        await using (var db = CrearContexto()) await CrearRepositorio(db).AgregarAsync(Parte(vehiculo.Id));

        // Act: borrado físico (la aplicación solo hace bajas lógicas).
        await using var borrado = CrearContexto();
        var accion = () => borrado.Vehiculos.Where(v => v.Id == vehiculo.Id).ExecuteDeleteAsync();

        // Assert
        await accion.Should().ThrowAsync<Npgsql.PostgresException>();
    }

    #endregion

    #region Consultas (CU-08)

    [Test]
    public async Task ObtenerPorId_DevuelveElParteONullSiNoExiste() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        var parte = Parte(vehiculo.Id);
        await using (var db = CrearContexto()) await CrearRepositorio(db).AgregarAsync(parte);

        // Act
        await using var lectura = CrearContexto();
        var repositorio = CrearRepositorio(lectura);
        var encontrado = await repositorio.ObtenerPorIdAsync(parte.Id);
        var inexistente = await repositorio.ObtenerPorIdAsync(Guid.NewGuid());

        // Assert
        encontrado.Should().BeEquivalentTo(parte);
        inexistente.Should().BeNull();
    }

    [Test]
    public async Task ObtenerAbiertoPorVehiculo_DevuelveSoloElAbierto() {
        // Arrange
        var vehiculo = await GuardarVehiculo("1234BCD");
        var sinTaller = await GuardarVehiculo("5678FGH");
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        await repositorio.AgregarAsync(Parte(vehiculo.Id, EstadoParte.Cerrado, Entrada));
        var abierto = Parte(vehiculo.Id, fecha: Entrada.AddDays(1));
        await repositorio.AgregarAsync(abierto);
        await repositorio.AgregarAsync(Parte(sinTaller.Id, EstadoParte.Cerrado));

        // Act
        var delVehiculo = await repositorio.ObtenerAbiertoPorVehiculoAsync(vehiculo.Id);
        var soloCerrados = await repositorio.ObtenerAbiertoPorVehiculoAsync(sinTaller.Id);

        // Assert
        delVehiculo!.Id.Should().Be(abierto.Id);
        soloCerrados.Should().BeNull();
    }

    [Test]
    public async Task ObtenerAbiertos_DevuelveSoloAbiertosOrdenadosPorFechaDeEntrada() {
        // Arrange
        var v1 = await GuardarVehiculo("1111BCD");
        var v2 = await GuardarVehiculo("2222BCD");
        var v3 = await GuardarVehiculo("3333BCD");
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        var reciente = Parte(v1.Id, fecha: Entrada.AddDays(2));
        var antiguo = Parte(v2.Id, fecha: Entrada);
        await repositorio.AgregarAsync(reciente);
        await repositorio.AgregarAsync(antiguo);
        await repositorio.AgregarAsync(Parte(v3.Id, EstadoParte.Cerrado, Entrada.AddDays(1)));

        // Act
        var abiertos = await repositorio.ObtenerAbiertosAsync();

        // Assert
        abiertos.Select(p => p.Id).Should().Equal(antiguo.Id, reciente.Id);
    }

    [Test]
    public async Task ObtenerPorVehiculo_DevuelveSuHistorialOrdenadoYSinMezclarVehiculos() {
        // Arrange
        var vehiculo = await GuardarVehiculo("1234BCD");
        var otro = await GuardarVehiculo("5678FGH");
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        var segundo = Parte(vehiculo.Id, fecha: Entrada.AddDays(5));
        var primero = Parte(vehiculo.Id, EstadoParte.Cerrado, Entrada);
        await repositorio.AgregarAsync(segundo);
        await repositorio.AgregarAsync(primero);
        await repositorio.AgregarAsync(Parte(otro.Id));

        // Act
        var historial = await repositorio.ObtenerPorVehiculoAsync(vehiculo.Id);

        // Assert
        historial.Select(p => p.Id).Should().Equal(primero.Id, segundo.Id);
    }

    #endregion

    #region Actualización

    [Test]
    public async Task Actualizar_ParteLeidoEnLaMismaPeticion_GuardaElCierreSinConflictoDeSeguimiento() {
        // Arrange: el servicio lee el parte y después lo cierra con el mismo contexto.
        var vehiculo = await GuardarVehiculo();
        var parte = Parte(vehiculo.Id);
        await using (var alta = CrearContexto()) await CrearRepositorio(alta).AgregarAsync(parte);
        await using var db = CrearContexto();
        var repositorio = CrearRepositorio(db);
        var leido = (await repositorio.ObtenerPorIdAsync(parte.Id))!;

        // Act
        leido.Estado = EstadoParte.Cerrado;
        await repositorio.ActualizarAsync(leido);

        // Assert
        (await LeerPartesEnBaseDeDatos()).Single().Estado.Should().Be(EstadoParte.Cerrado);
        (await repositorio.ObtenerAbiertoPorVehiculoAsync(vehiculo.Id)).Should().BeNull();
    }

    [Test]
    public async Task Actualizar_ParteInexistente_LanzaExcepcion() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        await using var db = CrearContexto();

        // Act
        var accion = () => CrearRepositorio(db).ActualizarAsync(Parte(vehiculo.Id));

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    #endregion
}
