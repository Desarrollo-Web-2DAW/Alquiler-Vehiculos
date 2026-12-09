using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Repositories.Analytics;
using Cassandra;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using FluentAssertions;
using ISession = Cassandra.ISession;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories.Analytics;

[TestFixture]
[NUnit.Framework.Category("Integration")]
public class EstadisticasRepositoryTest {
    private const string Keyspace = "test_alquiler_vehiculos";
    private static readonly string[] Tablas = [
        "eventos_por_dia",
        "eventos_por_reserva",
        "eventos_por_vehiculo",
        "modelos_mas_reservados",
        "poliza_mas_contratada",
        "categoria_mas_alquilada_por_mes",
        "ocupacion_flota"
    ];
    private IContainer? _container;
    private Cluster? _cluster;
    private ISession _session = null!;
    private EstadisticasRepository _repository = null!;
    [OneTimeSetUp]
    public async Task ArrancarCassandraAsync() {
        _container = new ContainerBuilder("cassandra:5.0")
            .WithPortBinding(9042, true)
            .WithEnvironment("CASSANDRA_CLUSTER_NAME", "test-alquiler-vehiculos")
            .WithEnvironment("CASSANDRA_DC", "datacenter1")
            .WithEnvironment("CASSANDRA_ENDPOINT_SNITCH", "GossipingPropertyFileSnitch")
            .WithEnvironment("MAX_HEAP_SIZE", "512M")
            .WithEnvironment("HEAP_NEWSIZE", "128M")
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilCommandIsCompleted("cqlsh", "-e", "SELECT release_version FROM system.local"))
            .Build();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await _container.StartAsync(timeout.Token);
        _cluster = Cluster.Builder()
            .AddContactPoints(_container.Hostname)
            .WithPort(_container.GetMappedPublicPort(9042))
            .Build();
        using (var systemSession = _cluster.Connect()) {
            systemSession.Execute($@"
                CREATE KEYSPACE IF NOT EXISTS {Keyspace}
                WITH replication = {{
                    'class': 'SimpleStrategy',
                    'replication_factor': 1
                }};");
        }
        _session = _cluster.Connect(Keyspace);
        await CassandraSchemaExtensions.CreateSchema(_session);
        _repository = new EstadisticasRepository(_session);
    }
    [SetUp]
    public async Task LimpiarTablasAsync() {
        foreach (var tabla in Tablas) {
            await _session.ExecuteAsync(new SimpleStatement($"TRUNCATE {tabla}"));
        }
    }
    [OneTimeTearDown]
    public async Task DetenerCassandraAsync() {
        try {
            _session?.Dispose();
            _cluster?.Dispose();
        } finally {
            if (_container is not null) {
                await _container.DisposeAsync();
            }
        }
    }
    // ---------------------------------------------------------------- Eventos (RF-39, RI-02, RI-05, CU-16)
    [Test]
    public async Task GuardarEventosAsync_EventoConReservaYVehiculo_SeConsultaPorDiaReservaYVehiculoConservandoReferencias() {
        // Arrange
        var reservaId = Guid.NewGuid();
        var polizaId = Guid.NewGuid();
        var fechaUtc = new DateTime(2026, 12, 6, 14, 30, 0, DateTimeKind.Utc);
        var evento = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: reservaId,
            VehiculoId: "VEH-001",
            Tipo: TipoEvento.PagoAprobado,
            Fecha: fechaUtc,
            Importe: 245.50m,
            Marca: "Toyota",
            Modelo: "Corolla",
            PolizaId: polizaId,
            NombrePoliza: "Todo Riesgo",
            TipoCategoria: "Sedan");
        // Act
        await _repository.GuardarEventosAsync([evento]);
        var porDia = await _repository.ObtenerEventosPorDiaAsync(new DateOnly(2026, 12, 6));
        var porReserva = await _repository.ObtenerEventosPorReservaAsync(reservaId);
        var porVehiculo = await _repository.ObtenerEventosPorVehiculoAsync("VEH-001");
        // Assert
        porDia.Should().ContainSingle().Which.Should().BeEquivalentTo(evento);
        porReserva.Should().ContainSingle().Which.Should().BeEquivalentTo(evento);
        porVehiculo.Should().ContainSingle().Which.Should().BeEquivalentTo(evento);
        porDia[0].Fecha.Kind.Should().Be(DateTimeKind.Utc);
    }
    [Test]
    public async Task GuardarEventosAsync_EventoDeTallerSinReserva_SeGuardaEnDiaYVehiculoPeroNoEnReserva() {
        // Arrange
        var fechaUtc = new DateTime(2026, 12, 6, 9, 15, 0, DateTimeKind.Utc);
        var eventoTaller = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: null,
            VehiculoId: "VEH-TALLER-1",
            Tipo: TipoEvento.EntradaTaller,
            Fecha: fechaUtc,
            Importe: null,
            Marca: "Seat",
            Modelo: "Leon",
            PolizaId: null,
            NombrePoliza: null,
            TipoCategoria: "Hatchback");
        // Act
        await _repository.GuardarEventosAsync([eventoTaller]);
        var porDia = await _repository.ObtenerEventosPorDiaAsync(new DateOnly(2026, 12, 6));
        var porVehiculo = await _repository.ObtenerEventosPorVehiculoAsync("VEH-TALLER-1");
        // Assert
        porDia.Should().ContainSingle().Which.Should().BeEquivalentTo(eventoTaller);
        porVehiculo.Should().ContainSingle().Which.Should().BeEquivalentTo(eventoTaller);
        porDia[0].ReservaId.Should().BeNull();
        porDia[0].Importe.Should().BeNull();
        porDia[0].PolizaId.Should().BeNull();
    }
    [Test]
    public async Task GuardarEventosAsync_EjecutadoDosVecesConMismosEventos_EsIdempotenteSinDuplicados() {
        // Arrange
        var reservaId = Guid.NewGuid();
        var evento = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: reservaId,
            VehiculoId: "VEH-IDEM-1",
            Tipo: TipoEvento.ReservaCreada,
            Fecha: new DateTime(2026, 12, 6, 11, 0, 0, DateTimeKind.Utc),
            Importe: 120m,
            Marca: "Kia",
            Modelo: "Sportage",
            TipoCategoria: "Suv");
        // Act
        await _repository.GuardarEventosAsync([evento]);
        await _repository.GuardarEventosAsync([evento]);
        var porDia = await _repository.ObtenerEventosPorDiaAsync(new DateOnly(2026, 12, 6));
        var porReserva = await _repository.ObtenerEventosPorReservaAsync(reservaId);
        var porVehiculo = await _repository.ObtenerEventosPorVehiculoAsync("VEH-IDEM-1");
        // Assert
        porDia.Should().ContainSingle();
        porReserva.Should().ContainSingle();
        porVehiculo.Should().ContainSingle();
    }
    [Test]
    public async Task ObtenerEventosPorDiaAsync_VariosEventos_DevuelveSoloLosDelDiaOrdenadosPorFechaDescendente() {
        // Arrange
        var temprano = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: Guid.NewGuid(),
            VehiculoId: "VEH-001",
            Tipo: TipoEvento.ReservaCreada,
            Fecha: new DateTime(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc));
        var tarde = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: Guid.NewGuid(),
            VehiculoId: "VEH-002",
            Tipo: TipoEvento.Recogida,
            Fecha: new DateTime(2026, 12, 6, 18, 0, 0, DateTimeKind.Utc));
        var otroDia = new EventoEstadisticaDto(
            Id: Guid.NewGuid(),
            ReservaId: Guid.NewGuid(),
            VehiculoId: "VEH-003",
            Tipo: TipoEvento.Devolucion,
            Fecha: new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc));
        await _repository.GuardarEventosAsync([temprano, tarde, otroDia]);
        // Act
        var resultado = await _repository.ObtenerEventosPorDiaAsync(new DateOnly(2026, 12, 6));
        // Assert
        resultado.Select(e => e.Id).Should().Equal(tarde.Id, temprano.Id);
    }
    [Test]
    public async Task ObtenerEventos_SinDatosOIdDeVehiculoVacio_DevuelveListasVacias() {
        // Arrange
        var diaVacio = new DateOnly(2026, 1, 1);
        var reservaInexistente = Guid.NewGuid();
        // Act
        var porDia = await _repository.ObtenerEventosPorDiaAsync(diaVacio);
        var porReserva = await _repository.ObtenerEventosPorReservaAsync(reservaInexistente);
        var porVehiculoInexistente = await _repository.ObtenerEventosPorVehiculoAsync("NO-EXISTE");
        var porVehiculoVacio = await _repository.ObtenerEventosPorVehiculoAsync("   ");
        // Assert
        porDia.Should().BeEmpty();
        porReserva.Should().BeEmpty();
        porVehiculoInexistente.Should().BeEmpty();
        porVehiculoVacio.Should().BeEmpty();
    }
    // ---------------------------------------------------------------- Modelos más reservados (RF-43, RF-45, CU-16)
    [Test]
    public async Task ReemplazarModelosMasReservadosAsync_VariosModelos_DevuelveOrdenadosPorReservasDescYRespetaLimite() {
        // Arrange
        const string periodo = "2026-12";
        var modelos = new[] {
            new ModeloMasReservadoDto(periodo, "Seat", "Ibiza", 4),
            new ModeloMasReservadoDto(periodo, "Toyota", "Corolla", 12),
            new ModeloMasReservadoDto(periodo, "Audi", "A3", 8),
            new ModeloMasReservadoDto(periodo, "Kia", "Sportage", 8)
        };
        // Act
        await _repository.ReemplazarModelosMasReservadosAsync(periodo, modelos);
        var top3 = await _repository.ObtenerModelosMasReservadosAsync(periodo, limite: 3);
        var sinLimite = await _repository.ObtenerModelosMasReservadosAsync(periodo, limite: 0);
        // Assert
        top3.Should().Equal(
            new ModeloMasReservadoDto(periodo, "Toyota", "Corolla", 12),
            new ModeloMasReservadoDto(periodo, "Audi", "A3", 8),
            new ModeloMasReservadoDto(periodo, "Kia", "Sportage", 8));
        sinLimite.Should().BeEmpty();
    }
    [Test]
    public async Task ReemplazarModelosMasReservadosAsync_SegundaEjecucionConDatosActualizados_ReemplazaParticionSinDuplicadosNiAfectarOtrosPeriodos() {
        // Arrange
        const string periodoActual = "2026-12";
        const string otroPeriodo = "2026-11";
        await _repository.ReemplazarModelosMasReservadosAsync(periodoActual, [
            new ModeloMasReservadoDto(periodoActual, "Toyota", "Corolla", 5),
            new ModeloMasReservadoDto(periodoActual, "Seat", "Ibiza", 3)
        ]);
        await _repository.ReemplazarModelosMasReservadosAsync(otroPeriodo, [
            new ModeloMasReservadoDto(otroPeriodo, "BMW", "Serie 1", 9)
        ]);
        // Act (Toyota sube de 5 a 8 y Seat desaparece)
        await _repository.ReemplazarModelosMasReservadosAsync(periodoActual, [
            new ModeloMasReservadoDto(periodoActual, "Toyota", "Corolla", 8)
        ]);
        var actual = await _repository.ObtenerModelosMasReservadosAsync(periodoActual);
        var intacto = await _repository.ObtenerModelosMasReservadosAsync(otroPeriodo);
        // Assert
        actual.Should().Equal(new ModeloMasReservadoDto(periodoActual, "Toyota", "Corolla", 8));
        intacto.Should().Equal(new ModeloMasReservadoDto(otroPeriodo, "BMW", "Serie 1", 9));
    }
    // ---------------------------------------------------------------- Pólizas más contratadas (RF-43, RF-45, CU-16)
    [Test]
    public async Task ReemplazarPolizasMasContratadasAsync_VariasPolizas_DevuelveOrdenadasYReemplazaIdempotentemente() {
        // Arrange
        const string periodo = "2026-12";
        await _repository.ReemplazarPolizasMasContratadasAsync(periodo, [
            new PolizaMasContratadaDto(periodo, "Básica", 10),
            new PolizaMasContratadaDto(periodo, "Antigua", 7)
        ]);
        // Act
        await _repository.ReemplazarPolizasMasContratadasAsync(periodo, [
            new PolizaMasContratadaDto(periodo, "Básica", 11),
            new PolizaMasContratadaDto(periodo, "Todo Riesgo", 15),
            new PolizaMasContratadaDto(periodo, "Premium", 4)
        ]);
        var top2 = await _repository.ObtenerPolizasMasContratadasAsync(periodo, limite: 2);
        var limiteCero = await _repository.ObtenerPolizasMasContratadasAsync(periodo, limite: 0);
        // Assert
        top2.Should().Equal(
            new PolizaMasContratadaDto(periodo, "Todo Riesgo", 15),
            new PolizaMasContratadaDto(periodo, "Básica", 11));
        limiteCero.Should().BeEmpty();
    }
    // ---------------------------------------------------------------- Categorías más alquiladas por mes (RF-43, RF-45, CU-16)
    [Test]
    public async Task ReemplazarCategoriasPorMesAsync_VariasCategorias_DevuelveOrdenadasYReemplazaIdempotentemente() {
        // Arrange
        const string mes = "2026-12";
        await _repository.ReemplazarCategoriasPorMesAsync(mes, [
            new CategoriaMasAlquiladaDto(mes, "Suv", 6),
            new CategoriaMasAlquiladaDto(mes, "Coupe", 2)
        ]);
        // Act
        await _repository.ReemplazarCategoriasPorMesAsync(mes, [
            new CategoriaMasAlquiladaDto(mes, "Suv", 9),
            new CategoriaMasAlquiladaDto(mes, "Sedan", 14),
            new CategoriaMasAlquiladaDto(mes, "Familiar", 3)
        ]);
        var top2 = await _repository.ObtenerCategoriasMasAlquiladasPorMesAsync(mes, limite: 2);
        var limiteNegativo = await _repository.ObtenerCategoriasMasAlquiladasPorMesAsync(mes, limite: -1);
        // Assert
        top2.Should().Equal(
            new CategoriaMasAlquiladaDto(mes, "Sedan", 14),
            new CategoriaMasAlquiladaDto(mes, "Suv", 9));
        limiteNegativo.Should().BeEmpty();
    }
    // ---------------------------------------------------------------- Ocupación de flota (RF-43, RF-45, CU-16)
    [Test]
    public async Task ReemplazarOcupacionFlotaAsync_VariosEstados_DevuelveOrdenadosAlfabeticamenteYReemplazaIdempotentemente() {
        // Arrange
        const string fecha = "2026-12-06";
        await _repository.ReemplazarOcupacionFlotaAsync(fecha, [
            new OcupacionFlotaEstadoDto(fecha, "Mantenimiento", 2),
            new OcupacionFlotaEstadoDto(fecha, "Disponible", 10)
        ]);
        // Act (Mantenimiento pasa a 0 y deja de venir; entra EnAlquiler)
        await _repository.ReemplazarOcupacionFlotaAsync(fecha, [
            new OcupacionFlotaEstadoDto(fecha, "EnAlquiler", 4),
            new OcupacionFlotaEstadoDto(fecha, "Disponible", 8)
        ]);
        var ocupacion = await _repository.ObtenerOcupacionFlotaAsync(fecha);
        var sinDatos = await _repository.ObtenerOcupacionFlotaAsync("2025-01-01");
        // Assert
        ocupacion.Should().Equal(
            new OcupacionFlotaEstadoDto(fecha, "Disponible", 8),
            new OcupacionFlotaEstadoDto(fecha, "EnAlquiler", 4));
        sinDatos.Should().BeEmpty();
    }
}
