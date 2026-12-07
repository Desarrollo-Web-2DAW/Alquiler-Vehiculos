using System.Security.Claims;
using Alquiler_Vehiculos.Controllers.Taller;
using Alquiler_Vehiculos.Dto.Taller;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Repositories.Trabajadores;
using Alquiler_Vehiculos.Services.Taller;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Controllers;

/// <summary>
/// Pruebas unitarias de <see cref="ParteTallerController"/> (RF-08, RF-12, RF-46).
/// </summary>
[TestFixture]
[Category("Unit")]
public class ParteTallerControllerTests {
    private static readonly DateTime Ahora = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task ListarAbiertosYTienePartesAbiertos_Devuelven200_YAbrirSinClaimDevuelve403() {
        var tallerSvc = new Mock<IParteTallerService>();
        var trabRepo = new Mock<ITrabajadorRepository>();
        var parteDto = new ParteTallerDto(Guid.NewGuid(), Ahora, Guid.NewGuid(), "veh-1", "Cambio aceite", EstadoParte.Abierto);

        tallerSvc.Setup(s => s.ListarAbiertosAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<IReadOnlyList<ParteTallerDto>, DomainError>([parteDto]));
        tallerSvc.Setup(s => s.TienePartesAbiertosAsync("veh-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success<bool, DomainError>(true));

        var controller = new ParteTallerController(
            tallerSvc.Object, trabRepo.Object, NullLogger<ParteTallerController>.Instance);

        (await controller.ListarAbiertos(CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        var tieneRes = (await controller.TienePartesAbiertos("veh-1", CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>().Subject;
        tieneRes.Value.Should().BeEquivalentTo(new TienePartesAbiertosDto(true));

        controller.ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
        };
        var sinClaim = (await controller.Abrir(new AbrirParteDto { VehiculoId = "veh-1", Descripcion = "Frenos" }, CancellationToken.None)).Result;
        sinClaim.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }
}
