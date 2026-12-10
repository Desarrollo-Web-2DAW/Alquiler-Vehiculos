using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Repositories.Poliza;
using Alquiler_Vehiculos.Repositories.Reservas.Extra;
using Alquiler_Vehiculos.Services.Reservas;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Reservas;

/// <summary>
/// Pruebas unitarias de <see cref="CatalogoReservaProvider"/> (RF-24).
/// </summary>
[TestFixture]
[Category("Unit")]
public class CatalogoReservaProviderTests {
    private static readonly DateTime Ahora = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task FindExtrasAsync_SoloDevuelveActivosConPrecioReal() {
        var extraActivoId = Guid.NewGuid();
        var extraInactivoId = Guid.NewGuid();
        var extraRepo = new Mock<IExtraRepository>();
        extraRepo.Setup(r => r.GetById(extraActivoId)).ReturnsAsync(
            new Extra(extraActivoId, "GPS", "Navegador", 5m, true, Ahora, null, null));
        extraRepo.Setup(r => r.GetById(extraInactivoId)).ReturnsAsync(
            new Extra(extraInactivoId, "Cadenas", "Nieve", 4m, false, Ahora, null, Ahora));

        var dbOpts = new DbContextOptionsBuilder<PostgreDbContext>().Options;
        using var db = new PostgreDbContext(dbOpts);
        var provider = new CatalogoReservaProvider(
            db,
            new Mock<IPolizaRepository>().Object,
            extraRepo.Object,
            NullLogger<CatalogoReservaProvider>.Instance);

        var res = await provider.FindExtrasAsync([(extraActivoId, 2), (extraInactivoId, 1)]);

        res.Should().ContainSingle();
        res[0].Nombre.Should().Be("GPS");
        res[0].PrecioDiario.Should().Be(5m);
        res[0].Cantidad.Should().Be(2);
    }
}
