using Alquiler_Vehiculos.Repositories.Poliza;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Tests.Integration.Poliza;

[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class PolizaRepositoryTests : PolizaIntegrationTestBase {
    private static readonly DateTime Fecha = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static PolizaModel Poliza() => new() { Nombre = "Ampliada", Descripcion = "Cobertura adicional", IncrementoDiario = 7.25m, Activo = true, CreatedAt = Fecha };
    private async Task Guardar(params PolizaModel[] polizas) {
        await using var db = CrearContexto();
        db.Polizas.AddRange(polizas);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task Create_DatosConAuditoriaPrevia_ReiniciaAuditoriaYPersiste() {
        // Arrange
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        var entrada = Poliza() with { IsDeleted = true, UpdatedAt = Fecha, DeletedAt = Fecha };
        var antes = DateTime.UtcNow;
        // Act
        var resultado = await repository.Create(entrada);
        // Assert
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync(p => p.Id == resultado.Id);
        guardada.Id.Should().Be(entrada.Id);
        guardada.Nombre.Should().Be(entrada.Nombre);
        guardada.Descripcion.Should().Be(entrada.Descripcion);
        guardada.IncrementoDiario.Should().Be(7.25m);
        guardada.Activo.Should().BeTrue();
        guardada.IsDeleted.Should().BeFalse();
        guardada.UpdatedAt.Should().BeNull();
        guardada.DeletedAt.Should().BeNull();
        guardada.CreatedAt.Should().BeOnOrAfter(antes.AddMilliseconds(-1)).And.BeOnOrBefore(DateTime.UtcNow);
    }

    [Test]
    public async Task GetAll_DatosMixtos_OrdenaEIncluyeInactivasSinEliminadas() {
        // Arrange
        var zeta = Poliza() with { Nombre = "Zeta" };
        var alfa = Poliza() with { Nombre = "Alfa", Activo = false };
        await Guardar(zeta, alfa, Poliza() with { Nombre = "Borrada", IsDeleted = true });
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = (await repository.GetAll()).ToList();
        // Assert
        resultado.Select(p => p.Id).Should().Equal(alfa.Id, zeta.Id);
        resultado[0].Activo.Should().BeFalse();
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Test]
    public async Task GetAll_TablaVacia_DevuelveColeccionVacia() {
        // Arrange
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.GetAll();
        // Assert
        resultado.Should().BeEmpty();
    }

    [TestCase("activa")]
    [TestCase("inactiva")]
    [TestCase("eliminada")]
    [TestCase("ausente")]
    public async Task GetById_DistintosEstados_RespetaBajaLogica(string estado) {
        // Arrange
        var poliza = Poliza() with { Activo = estado != "inactiva", IsDeleted = estado == "eliminada" };
        if (estado != "ausente") await Guardar(poliza);
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.GetById(poliza.Id);
        // Assert
        if (estado is "ausente" or "eliminada") resultado.Should().BeNull();
        else resultado.Should().BeEquivalentTo(poliza);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [TestCase("correcta")]
    [TestCase("inactiva")]
    [TestCase("eliminada")]
    [TestCase("conRecargo")]
    [TestCase("sinMarca")]
    [TestCase("ausente")]
    public async Task GetBasica_DistintosEstados_ExigeMarcaDisponibilidadYGratuidad(string estado) {
        // Arrange
        var basica = Poliza() with { EsBasica = estado != "sinMarca", Activo = estado != "inactiva", IsDeleted = estado == "eliminada", IncrementoDiario = estado == "conRecargo" ? 5m : 0m };
        if (estado != "ausente") await Guardar(basica);
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.GetBasica();
        // Assert
        if (estado == "correcta") resultado.Should().BeEquivalentTo(basica);
        else resultado.Should().BeNull();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Update_Existente_ConservaIdentidadMarcaYCreacion(bool basica) {
        // Arrange
        var original = Poliza() with { EsBasica = basica };
        await Guardar(original);
        var entrada = Poliza() with { Nombre = "Nueva", Descripcion = "Nueva descripción", IncrementoDiario = 12.35m, Activo = false, IsDeleted = true, EsBasica = !basica, CreatedAt = DateTime.UtcNow, DeletedAt = Fecha };
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.Update(original.Id, entrada);
        // Assert
        resultado.Should().NotBeNull();
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync();
        guardada.Id.Should().Be(original.Id);
        guardada.EsBasica.Should().Be(basica);
        guardada.CreatedAt.Should().Be(Fecha);
        guardada.IsDeleted.Should().BeFalse();
        guardada.DeletedAt.Should().BeNull();
        guardada.UpdatedAt.Should().NotBeNull();
        guardada.Nombre.Should().Be(entrada.Nombre);
        guardada.Descripcion.Should().Be(entrada.Descripcion);
        guardada.IncrementoDiario.Should().Be(12.35m);
        guardada.Activo.Should().BeFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Update_AusenteOEliminada_NoModificaDatos(bool eliminada) {
        // Arrange
        var original = Poliza() with { IsDeleted = true, DeletedAt = Fecha };
        if (eliminada) await Guardar(original);
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.Update(original.Id, Poliza() with { Nombre = "No guardar" });
        // Assert
        resultado.Should().BeNull();
        await using var comprobacion = CrearContexto();
        if (eliminada) (await comprobacion.Polizas.SingleAsync()).Should().BeEquivalentTo(original);
        else (await comprobacion.Polizas.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task SoftDelete_Existente_ConservaHistoricoYNoRepiteBaja() {
        // Arrange
        var original = Poliza();
        await Guardar(original);
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var primera = await repository.SoftDelete(original.Id);
        var segunda = await repository.SoftDelete(original.Id);
        // Assert
        primera.Should().BeTrue();
        segunda.Should().BeFalse();
        await using var comprobacion = CrearContexto();
        var guardada = await comprobacion.Polizas.SingleAsync();
        guardada.Should().BeEquivalentTo(original, o => o.Excluding(p => p.Activo).Excluding(p => p.IsDeleted).Excluding(p => p.DeletedAt).Excluding(p => p.UpdatedAt));
        guardada.Activo.Should().BeFalse();
        guardada.IsDeleted.Should().BeTrue();
        guardada.DeletedAt.Should().NotBeNull().And.Be(guardada.UpdatedAt);
        (await repository.GetById(original.Id)).Should().BeNull();
        (await repository.GetAll()).Should().BeEmpty();
    }

    [Test]
    public async Task SoftDelete_Ausente_DevuelveFalse() {
        // Arrange
        await using var db = CrearContexto();
        var repository = new PolizaRepository(db, NullLogger<PolizaRepository>.Instance);
        // Act
        var resultado = await repository.SoftDelete(Guid.NewGuid());
        // Assert
        resultado.Should().BeFalse();
        await using var comprobacion = CrearContexto();
        (await comprobacion.Polizas.CountAsync()).Should().Be(0);
    }
}
