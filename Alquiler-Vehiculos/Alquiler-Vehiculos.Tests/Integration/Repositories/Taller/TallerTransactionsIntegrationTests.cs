using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Errors.Taller;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Taller;
using Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;
using Alquiler_Vehiculos.Services.Taller.Transactions;
using Alquiler_Vehiculos.Services.Vehiculo.Transactions.Common;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Integration.Repositories.Taller;

/// <summary>
/// Tests de integración de <see cref="TallerTransactionsService"/> con <see cref="EfTransactionManager"/>
/// y PostgreSQL real. Demuestran que el parte y el estado del vehículo cambian juntos o no
/// cambia ninguno (RF-05, RF-08): un fallo después de escribir revierte también lo ya escrito.
/// Las reservas viven en otra base y se simulan.
/// </summary>
[Category("Integration")]
public class TallerTransactionsIntegrationTests : RepositoryTestBase {
    private Mock<IReservaRepository> _reservas = null!;

    [SetUp]
    public void CrearReservas() {
        _reservas = new Mock<IReservaRepository>();
    }

    /// <summary>Servicio como en una petición real: repositorios y transacción comparten un contexto.</summary>
    private TallerTransactionsService CrearServicio(PostgreDbContext db) => new(
        new ParteTallerRepository(db, NullLogger<ParteTallerRepository>.Instance),
        new VehiculoRepository(db, NullLogger<VehiculoRepository>.Instance),
        _reservas.Object,
        new EfTransactionManager(db, NullLogger<EfTransactionManager>.Instance),
        NullLogger<TallerTransactionsService>.Instance);

    private static ParteTaller Parte(string vehiculoId) => new() {
        VehiculoId = vehiculoId, Descripcion = "Cambio de frenos", QuienLoTramita = Guid.NewGuid()
    };

    private async Task<(EstadoVehiculo Estado, List<ParteTaller> Partes)> LeerEnBaseDeDatos(string vehiculoId) {
        await using var db = CrearContexto();
        var estado = await db.Vehiculos.Where(v => v.Id == vehiculoId).Select(v => v.Estado).SingleAsync();
        var partes = await db.PartesTaller.AsNoTracking().Where(p => p.VehiculoId == vehiculoId).ToListAsync();
        return (estado, partes);
    }

    [Test]
    public async Task AbrirParte_ConfirmaElParteYElPasoAMantenimientoJuntos() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        var parte = Parte(vehiculo.Id);

        // Act
        await using (var db = CrearContexto()) {
            var resultado = await CrearServicio(db).AbrirParteAsync(parte);
            resultado.IsSuccess.Should().BeTrue();
        }

        // Assert
        var (estado, partes) = await LeerEnBaseDeDatos(vehiculo.Id);
        estado.Should().Be(EstadoVehiculo.Mantenimiento);
        partes.Should().ContainSingle().Which.Estado.Should().Be(EstadoParte.Abierto);
    }

    [Test]
    public async Task AbrirParte_FallaAlGuardarElParte_RevierteTambienElPasoAMantenimiento() {
        // Arrange: dato incoherente, vehículo Disponible con un parte abierto. El compare-and-set
        // lo pasa a Mantenimiento y después el índice único rechaza el segundo parte.
        var vehiculo = await GuardarVehiculo();
        await using (var db = CrearContexto()) {
            db.PartesTaller.Add(Parte(vehiculo.Id));
            await db.SaveChangesAsync();
        }

        // Act
        await using (var db = CrearContexto()) {
            var resultado = await CrearServicio(db).AbrirParteAsync(Parte(vehiculo.Id));
            resultado.Error.Should().Be(ParteTallerError.ParteAbiertaExistente(vehiculo.Id));
        }

        // Assert: el cambio de estado ya escrito se ha revertido.
        var (estado, partes) = await LeerEnBaseDeDatos(vehiculo.Id);
        estado.Should().Be(EstadoVehiculo.Disponible);
        partes.Should().ContainSingle();
    }

    [Test]
    public async Task AbrirParte_AparecenReservasAntesDelCommit_NoQuedaNiParteNiMantenimiento() {
        // Arrange: sin reservas al validar; una reserva aparece después de escribir.
        var vehiculo = await GuardarVehiculo();
        _reservas.SetupSequence(r => r.VehiculoTieneReservasVivasAsync(vehiculo.Id, null))
            .ReturnsAsync(false)
            .ReturnsAsync(true);

        // Act
        await using (var db = CrearContexto()) {
            var resultado = await CrearServicio(db).AbrirParteAsync(Parte(vehiculo.Id));
            resultado.Error.Should().Be(ParteTallerError.VehiculoConReservasVivas(vehiculo.Id));
        }

        // Assert
        var (estado, partes) = await LeerEnBaseDeDatos(vehiculo.Id);
        estado.Should().Be(EstadoVehiculo.Disponible);
        partes.Should().BeEmpty();
    }

    [Test]
    public async Task CerrarParte_ConfirmaElCierreYLaVueltaADisponibleJuntos() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        var parte = Parte(vehiculo.Id);
        await using (var db = CrearContexto()) await CrearServicio(db).AbrirParteAsync(parte);

        // Act: otra petición, otro contexto.
        await using (var db = CrearContexto()) {
            var resultado = await CrearServicio(db).CerrarParteAsync(parte.Id);
            resultado.IsSuccess.Should().BeTrue();
        }

        // Assert
        var (estado, partes) = await LeerEnBaseDeDatos(vehiculo.Id);
        estado.Should().Be(EstadoVehiculo.Disponible);
        partes.Single().Estado.Should().Be(EstadoParte.Cerrado);
    }

    [Test]
    public async Task AbrirParte_TrasCerrarElAnterior_VuelveAEntrarAlTaller() {
        // Arrange
        var vehiculo = await GuardarVehiculo();
        var primero = Parte(vehiculo.Id);
        await using (var db = CrearContexto()) await CrearServicio(db).AbrirParteAsync(primero);
        await using (var db = CrearContexto()) await CrearServicio(db).CerrarParteAsync(primero.Id);

        // Act
        await using (var db = CrearContexto()) {
            var resultado = await CrearServicio(db).AbrirParteAsync(Parte(vehiculo.Id));
            resultado.IsSuccess.Should().BeTrue();
        }

        // Assert
        var (estado, partes) = await LeerEnBaseDeDatos(vehiculo.Id);
        estado.Should().Be(EstadoVehiculo.Mantenimiento);
        partes.Should().HaveCount(2);
    }
}
