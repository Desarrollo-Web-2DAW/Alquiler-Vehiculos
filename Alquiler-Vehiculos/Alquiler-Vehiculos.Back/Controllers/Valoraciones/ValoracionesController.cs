
using System.Security.Claims;
using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Valoraciones;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Valoraciones;

[ApiController]
[Route("api/valoraciones")]
[Produces("application/json")]
[Authorize(Policy = PolicyNames.Cliente)]
public class ValoracionesController(
    IValoracionService valoracionService,
    ILogger<ValoracionesController> logger
) : ControllerBase {

    /// <summary>
    /// Crea una valoración asociada al usuario autenticado.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ValoracionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateValoracionDto dto) {

        var usuarioId = ObtenerUsuarioId();

        if (usuarioId is null)
            return Unauthorized();

        logger.LogInformation(
            "Creación de valoración solicitada por el usuario {UsuarioId}",
            usuarioId);

        var resultado = await valoracionService.Create(
            dto,
            usuarioId.Value);

        return resultado.Match(
            creada => CreatedAtAction(
                nameof(Create),
                new { id = creada.Id },
                creada),
            error => error.ToHttpResult());
    }

    /// <summary>
    /// Actualiza una valoración propia.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ValoracionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateValoracionDto dto) {

        var usuarioId = ObtenerUsuarioId();

        if (usuarioId is null)
            return Unauthorized();

        var resultado = await valoracionService.Update(
            dto,
            id,
            usuarioId.Value);

        return resultado.Match(
            actualizada => Ok(actualizada),
            error => error.ToHttpResult());
    }

    /// <summary>
    /// Elimina una valoración propia.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id) {

        var usuarioId = ObtenerUsuarioId();

        if (usuarioId is null)
            return Unauthorized();

        var resultado = await valoracionService.Delete(
            id,
            usuarioId.Value);

        return resultado.Match(
            _ => NoContent(),
            error => error.ToHttpResult());
    }

    /// <summary>
    /// Obtiene la valoración asociada a una reserva.
    /// </summary>
    [HttpGet("reserva/{reservaId:guid}")]
    [ProducesResponseType(typeof(ValoracionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByReservaId(Guid reservaId) {

        var resultado = await valoracionService.GetByReservaId(reservaId);

        return resultado.Match(
            valoracion => Ok(valoracion),
            error => error.ToHttpResult());
    }

    // ── Helper para obtener el usuario del JWT ─────────────────

    private Guid? ObtenerUsuarioId() =>
        Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var id)
                ? id
                : null;
}
