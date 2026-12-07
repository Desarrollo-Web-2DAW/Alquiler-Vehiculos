using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Analytics;
using Alquiler_Vehiculos.Services.Analytics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Analytics;

[Category("Unit")]
public class EstadisticasServiceTests {
    private PostgreDbContext catalogoContext = null!;
    private AppDbContextUsuarios context = null!;
    private Mock<IEstadisticasRepository> repository = null!;
    private EstadisticasService service = null!;
    private FallarSaveChangesInterceptor interceptor = null!;

    [SetUp]
    public void SetUp() {
        interceptor = new FallarSaveChangesInterceptor();

        var opcionesUsuarios = new DbContextOptionsBuilder<AppDbContextUsuarios>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        var opcionesCatalogo = new DbContextOptionsBuilder<PostgreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        context = new AppDbContextUsuarios(opcionesUsuarios);
        catalogoContext = new PostgreDbContext(opcionesCatalogo);

        repository = new Mock<IEstadisticasRepository>();

        ConfigurarRepositorio();

        service = new EstadisticasService(
            context,
            catalogoContext,
            repository.Object,
            NullLogger<EstadisticasService>.Instance
        );
    }

    [TearDown]
    public void TearDown() {
        context.Dispose();
        catalogoContext.Dispose();
    }

    private void ConfigurarRepositorio() {
        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarModelosMasReservadosAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<ModeloMasReservadoDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarPolizasMasContratadasAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<PolizaMasContratadaDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarCategoriasPorMesAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<CategoriaMasAlquiladaDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarOcupacionFlotaAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<OcupacionFlotaEstadoDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    /// <summary>
    ///     Dado que existen eventos pendientes, cuando se procesa la exportación,
    ///     entonces se envían a Cassandra y quedan marcados como exportados.
    /// </summary>
    [Test]
    public async Task ProcesarEstadisticasAsync_ConEventosPendientes_LosExportaCorrectamente() {
        // Arrange
        var fecha = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var evento = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = Guid.NewGuid(),
            VehiculoId = "vehiculo-01",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = fecha,
            Importe = 150m,
            Marca = "Toyota",
            Modelo = "Corolla",
            TipoCategoria = "Compacto",
            EstadoExportacion = EstadoEventoExportacion.Pendiente
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Exportado);
        evento.FechaExportacion.Should().NotBeNull();
        evento.UltimoError.Should().BeNull();

        repository.Verify(r => r.GuardarEventosAsync(
            It.Is<IEnumerable<EventoEstadisticaDto>>(eventos =>
                eventos.Count() == 1 &&
                eventos.First().Id == evento.Id &&
                eventos.First().VehiculoId == "vehiculo-01" &&
                eventos.First().Tipo == TipoEvento.ReservaCreada &&
                eventos.First().Importe == 150m
            ),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    /// <summary>
    ///     Dado que Cassandra falla al guardar los eventos, cuando se procesa
    ///     la exportación, entonces quedan marcados como fallidos y se registra
    ///     el intento y el error producido.
    /// </summary>
    [Test]
    public async Task ProcesarEstadisticasAsync_SiFallaLaExportacion_MarcaEventoComoFallido() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "vehiculo-02",
            Tipo = TipoEvento.EntradaTaller,
            Fecha = DateTime.UtcNow,
            Marca = "Seat",
            Modelo = "León",
            TipoCategoria = "Compacto"
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Error de conexión con Cassandra"));

        // Act
        var accion = async () => await service.ProcesarEstadisticasAsync();

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Fallido);
        evento.IntentosExportacion.Should().Be(1);
        evento.UltimoError.Should().Contain("Error de conexión con Cassandra");
        evento.FechaExportacion.Should().BeNull();
    }

    /// <summary>
    ///     Dado que existen eventos de diferentes hitos de negocio y vehículos
    ///     en el catálogo, cuando se recalculan las estadísticas, entonces se
    ///     agrupan por modelo, póliza y categoría y se incluye toda la ocupación.
    /// </summary>
    [Test]
    public async Task ProcesarEstadisticasAsync_RecalculaEstadisticasConLosCriteriosCorrectos() {
        // Arrange
        var fecha = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

        context.Eventos.AddRange(
            CrearEvento(TipoEvento.ReservaCreada, fecha, "Toyota", "Corolla"),
            CrearEvento(TipoEvento.ReservaCreada, fecha.AddHours(1), "Toyota", "Corolla"),
            CrearEvento(TipoEvento.ReservaConfirmada, fecha, nombrePoliza: "Premium"),
            CrearEvento(TipoEvento.Recogida, fecha, tipoCategoria: "SUV")
        );

        await context.SaveChangesAsync();

        var vehiculoDisponible = new VehiculoModel {
            Id = "vehiculo-03",
            Marca = "Toyota",
            Modelo = "Corolla",
            Matrícula = "1234567"
        };

        var vehiculoEnTaller = new VehiculoModel {
            Id = "vehiculo-04",
            Marca = "Seat",
            Modelo = "León",
            Matrícula = "7654321"
        };

        vehiculoEnTaller.CambiarEstadoMapper(EstadoVehiculo.Mantenimiento);

        catalogoContext.Vehiculos.AddRange(
            vehiculoDisponible,
            vehiculoEnTaller
        );

        await catalogoContext.SaveChangesAsync();

        List<ModeloMasReservadoDto>? modelos = null;
        List<PolizaMasContratadaDto>? polizas = null;
        List<CategoriaMasAlquiladaDto>? categorias = null;
        List<OcupacionFlotaEstadoDto>? ocupacion = null;

        repository
            .Setup(r => r.ReemplazarModelosMasReservadosAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<ModeloMasReservadoDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, IEnumerable<ModeloMasReservadoDto>, CancellationToken>((_, datos, _) =>
                modelos = datos.ToList())
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarPolizasMasContratadasAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<PolizaMasContratadaDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, IEnumerable<PolizaMasContratadaDto>, CancellationToken>((_, datos, _) =>
                polizas = datos.ToList())
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarCategoriasPorMesAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<CategoriaMasAlquiladaDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, IEnumerable<CategoriaMasAlquiladaDto>, CancellationToken>((_, datos, _) =>
                categorias = datos.ToList())
            .Returns(Task.CompletedTask);

        repository
            .Setup(r => r.ReemplazarOcupacionFlotaAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<OcupacionFlotaEstadoDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<string, IEnumerable<OcupacionFlotaEstadoDto>, CancellationToken>((_, datos, _) =>
                ocupacion = datos.ToList())
            .Returns(Task.CompletedTask);

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        modelos.Should().ContainSingle()
            .Which.TotalReservas.Should().Be(2);

        modelos!.First().Marca.Should().Be("Toyota");
        modelos.First().Modelo.Should().Be("Corolla");
        modelos.First().Periodo.Should().Be("2026-12");

        polizas.Should().ContainSingle()
            .Which.TotalContrataciones.Should().Be(1);

        polizas!.First().NombrePoliza.Should().Be("Premium");
        polizas.First().Periodo.Should().Be("2026-12");

        categorias.Should().ContainSingle()
            .Which.TotalAlquiladas.Should().Be(1);

        categorias!.First().TipoCategoria.Should().Be("SUV");
        categorias.First().Mes.Should().Be("2026-12");

        ocupacion.Should().NotBeNull();
        ocupacion.Should().Contain(e =>
            e.Estado == EstadoVehiculo.Disponible.ToString() &&
            e.Total == 1);

        ocupacion.Should().Contain(e =>
            e.Estado == EstadoVehiculo.Mantenimiento.ToString() &&
            e.Total == 1);

        ocupacion.Should().Contain(e =>
            e.Estado == EstadoVehiculo.Retirado.ToString() &&
            e.Total == 0);

        ocupacion.Should().HaveCount(Enum.GetValues<EstadoVehiculo>().Length);
    }

    private static Evento CrearEvento(
        TipoEvento tipo,
        DateTime fecha,
        string marca = "",
        string modelo = "",
        string tipoCategoria = "",
        string? nombrePoliza = null
    ) {
        return new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "vehiculo-prueba",
            Tipo = tipo,
            Fecha = fecha,
            Marca = marca,
            Modelo = modelo,
            TipoCategoria = tipoCategoria,
            NombrePoliza = nombrePoliza
        };
    }


    [Test]
    public async Task ProcesarEstadisticasAsync_ConEventoFallido_ReintentaExportacionYLoMarcaComoExportado() {
        // Arrange
        var fecha = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

        var evento = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = Guid.NewGuid(),
            VehiculoId = "vehiculo-reintento",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = fecha,
            Importe = 200m,
            Marca = "Toyota",
            Modelo = "Corolla",
            TipoCategoria = "Compacto",
            EstadoExportacion = EstadoEventoExportacion.Fallido,
            IntentosExportacion = 1,
            UltimoError = "Error de conexión anterior"
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Exportado);
        evento.FechaExportacion.Should().NotBeNull();
        evento.IntentosExportacion.Should().Be(1);

        repository.Verify(r => r.GuardarEventosAsync(
            It.Is<IEnumerable<EventoEstadisticaDto>>(eventos =>
                eventos.Count() == 1 &&
                eventos.First().Id == evento.Id &&
                eventos.First().VehiculoId == "vehiculo-reintento" &&
                eventos.First().Tipo == TipoEvento.ReservaCreada
            ),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_ConVariosEventosPendientes_LosExportaTodos() {
        // Arrange
        var eventos = new[] {
            new Evento {
                Id = Guid.NewGuid(),
                VehiculoId = "VEH-001",
                Tipo = TipoEvento.ReservaCreada,
                Fecha = DateTime.UtcNow,
                Marca = "Toyota",
                Modelo = "Corolla"
            },
            new Evento {
                Id = Guid.NewGuid(),
                VehiculoId = "VEH-002",
                Tipo = TipoEvento.Recogida,
                Fecha = DateTime.UtcNow,
                Marca = "Seat",
                Modelo = "Leon"
            },
            new Evento {
                Id = Guid.NewGuid(),
                VehiculoId = "VEH-003",
                Tipo = TipoEvento.EntradaTaller,
                Fecha = DateTime.UtcNow,
                Marca = "Kia",
                Modelo = "Sportage"
            }
        };

        context.Eventos.AddRange(eventos);
        await context.SaveChangesAsync();

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        eventos.Should().OnlyContain(
            e => e.EstadoExportacion == EstadoEventoExportacion.Exportado);

        repository.Verify(r => r.GuardarEventosAsync(
            It.Is<IEnumerable<EventoEstadisticaDto>>(lista =>
                lista.Count() == 3 &&
                eventos.All(original => lista.Any(dto => dto.Id == original.Id))
            ),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiFallaUnEventoFallido_IncrementaIntentosDeExportacion() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "VEH-REINTENTO",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = DateTime.UtcNow,
            EstadoExportacion = EstadoEventoExportacion.Fallido,
            IntentosExportacion = 1,
            UltimoError = "Error anterior"
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Nuevo error"));

        // Act
        var accion = async () => await service.ProcesarEstadisticasAsync();

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Fallido);
        evento.IntentosExportacion.Should().Be(2);
        evento.UltimoError.Should().Contain("Nuevo error");
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiSeCancelaLaExportacion_NoMarcaEventoComoFallido() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "VEH-CANCELACION",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = DateTime.UtcNow,
            EstadoExportacion = EstadoEventoExportacion.Pendiente
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        using var cts = new CancellationTokenSource();

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns<IEnumerable<EventoEstadisticaDto>, CancellationToken>(
                (_, _) => {
                    cts.Cancel();
                    throw new OperationCanceledException(cts.Token);
                });

        // Act
        var accion = async () => await service.ProcesarEstadisticasAsync(cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Pendiente);
        evento.IntentosExportacion.Should().Be(0);
        evento.FechaExportacion.Should().BeNull();
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_DosEjecucionesSimultaneas_NoDuplicaLaExportacion() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "VEH-CONCURRENCIA",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = DateTime.UtcNow,
            EstadoExportacion = EstadoEventoExportacion.Pendiente
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        var exportacionIniciada = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var continuarExportacion = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async () => {
                exportacionIniciada.SetResult();
                await continuarExportacion.Task;
            });

        // Act
        var primera = service.ProcesarEstadisticasAsync();

        await exportacionIniciada.Task;

        var segunda = service.ProcesarEstadisticasAsync();

        continuarExportacion.SetResult();

        await Task.WhenAll(primera, segunda);

        // Assert
        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Exportado);

        repository.Verify(r => r.GuardarEventosAsync(
            It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiElErrorEsMuyLargo_LimitaUltimoErrorA2000Caracteres() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            VehiculoId = "VEH-ERROR-LARGO",
            Tipo = TipoEvento.ReservaCreada,
            Fecha = DateTime.UtcNow
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        var mensajeError = new string('X', 2500);

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException(mensajeError));

        // Act
        var accion = async () => await service.ProcesarEstadisticasAsync();

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Fallido);
        evento.UltimoError.Should().NotBeNull();
        evento.UltimoError!.Length.Should().Be(2000);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_AlExportarEvento_ConservaTodosSusDatos() {
        // Arrange
        var reservaId = Guid.NewGuid();
        var polizaId = Guid.NewGuid();
        var fecha = new DateTime(2026, 12, 5, 15, 30, 0, DateTimeKind.Utc);

        var evento = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = reservaId,
            VehiculoId = "VEH-MAPEO",
            Tipo = TipoEvento.ReservaConfirmada,
            Fecha = fecha,
            Importe = 350.75m,
            Marca = "Toyota",
            Modelo = "Corolla",
            TipoCategoria = "Sedan",
            PolizaId = polizaId,
            NombrePoliza = "Todo Riesgo",
            EstadoExportacion = EstadoEventoExportacion.Pendiente
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        EventoEstadisticaDto? exportado = null;

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<EventoEstadisticaDto>, CancellationToken>(
                (datos, _) => exportado = datos.Single())
            .Returns(Task.CompletedTask);

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        exportado.Should().NotBeNull();
        exportado!.Id.Should().Be(evento.Id);
        exportado.ReservaId.Should().Be(reservaId);
        exportado.VehiculoId.Should().Be("VEH-MAPEO");
        exportado.Tipo.Should().Be(TipoEvento.ReservaConfirmada);
        exportado.Fecha.Should().Be(fecha);
        exportado.Importe.Should().Be(350.75m);
        exportado.Marca.Should().Be("Toyota");
        exportado.Modelo.Should().Be("Corolla");
        exportado.TipoCategoria.Should().Be("Sedan");
        exportado.PolizaId.Should().Be(polizaId);
        exportado.NombrePoliza.Should().Be("Todo Riesgo");
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_ConReservaIdNulo_ConservaElEvento() {
        // Arrange
        var evento = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = null,
            VehiculoId = "VEH-TALLER-TEST",
            Tipo = TipoEvento.EntradaTaller,
            Fecha = DateTime.UtcNow,
            Marca = "Seat",
            Modelo = "Leon",
            TipoCategoria = "Compacto",
            EstadoExportacion = EstadoEventoExportacion.Pendiente
        };

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        EventoEstadisticaDto? exportado = null;

        repository
            .Setup(r => r.GuardarEventosAsync(
                It.IsAny<IEnumerable<EventoEstadisticaDto>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<EventoEstadisticaDto>, CancellationToken>(
                (datos, _) => exportado = datos.Single())
            .Returns(Task.CompletedTask);

        // Act
        await service.ProcesarEstadisticasAsync();

        // Assert
        exportado.Should().NotBeNull();
        exportado!.ReservaId.Should().BeNull();
        exportado.VehiculoId.Should().Be("VEH-TALLER-TEST");
        exportado.Tipo.Should().Be(TipoEvento.EntradaTaller);

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Exportado);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiSeCancelaAntesDeEmpezar_NoExporta() {
        // Arrange
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var accion = () => service.ProcesarEstadisticasAsync(cts.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();

        repository.VerifyNoOtherCalls();
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiFallaElRecalculo_PropagaLaExcepcion() {
        // Arrange
        var evento = CrearEvento(
            TipoEvento.ReservaCreada,
            new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc),
            "Toyota",
            "Corolla"
        );
        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        repository
            .Setup(r => r.ReemplazarModelosMasReservadosAsync(
                It.IsAny<string>(),
                It.IsAny<IEnumerable<ModeloMasReservadoDto>>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Error recalculando modelos"));

        // Act
        var accion = () => service.ProcesarEstadisticasAsync();

        // Assert
        await accion.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("Error recalculando modelos");

        (await context.Eventos.FindAsync(evento.Id))!
            .EstadoExportacion.Should().Be(EstadoEventoExportacion.Exportado);
    }
    
    [Test]
    public async Task ProcesarEstadisticasAsync_SiFallaElGuardadoTrasExportar_NoMarcaComoExportado() {
        // Arrange
        var evento = CrearEvento(
            TipoEvento.ReservaCreada,
            new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc),
            "Toyota",
            "Corolla"
        );

        context.Eventos.Add(evento);
        await context.SaveChangesAsync();

        // Hacemos que falle el siguiente SaveChangesAsync.
        interceptor.FallarSiguienteGuardado = true;

        // Act
        var accion = () => service.ProcesarEstadisticasAsync();

        // Assert
        await accion.Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("Error simulado al guardar");

        repository.Verify(
            r => r.GuardarEventosAsync(
                It.Is<IEnumerable<EventoEstadisticaDto>>(e => e.Count() == 1),
                It.IsAny<CancellationToken>()),
            Times.Once);

        evento.EstadoExportacion.Should().Be(EstadoEventoExportacion.Fallido);
        evento.IntentosExportacion.Should().Be(1);
        evento.UltimoError.Should().Contain("Error simulado al guardar");
    }
}

public class FallarSaveChangesInterceptor : SaveChangesInterceptor {
    public bool FallarSiguienteGuardado { get; set; }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default) {

        if (FallarSiguienteGuardado) {
            FallarSiguienteGuardado = false;

            throw new InvalidOperationException("Error simulado al guardar");
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}