using Alquiler_Vehiculos.Dto.Reserva.Extra;
using Alquiler_Vehiculos.Infrastructure;

namespace Alquiler_Vehiculos.Controllers.Reserva;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Gestiona el catálogo de extras, sus altas, modificaciones,
/// bajas lógicas, eliminaciones físicas y restauraciones.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class ExtraController(IExtraService service) : ControllerBase
{
    /// <summary>
    /// Consulta todos los extras activos disponibles para los usuarios.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<ExtraDto>>> GetAll()
    {
        return (await service.GetAll()).Match(
            response => Ok(response),
            error => error.ToHttpResult<IEnumerable<ExtraDto>>()
        );
    }

    /// <summary>
    /// Consulta un extra activo por su identificador.
    /// </summary>
    [HttpGet("{id:long}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExtraDto>> GetById(long id)
    {
        return (await service.GetById(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }

    /// <summary>
    /// Consulta todos los extras, incluidos los eliminados lógicamente.
    /// </summary>
    [HttpGet("historico")]
    [Authorize(Policy = PolicyNames.Admin)]
    public async Task<ActionResult<IEnumerable<ExtraDto>>> GetAllHistory()
    {
        return (await service.GetAllHistory()).Match(
            response => Ok(response),
            error => error.ToHttpResult<IEnumerable<ExtraDto>>()
        );
    }

    /// <summary>
    /// Crea un nuevo extra.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExtraDto>> Create(
        [FromBody] CreateExtraDto dto)
    {
        return (await service.Create(dto)).Match(
            response => CreatedAtAction(
                nameof(GetById),
                new { id = response.Id },
                response
            ),
            error => error.ToHttpResult<ExtraDto>()
        );
    }

    /// <summary>
    /// Actualiza los datos de un extra existente.
    /// </summary>
    [HttpPut("{id:long}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExtraDto>> Update(
        long id,
        [FromBody] UpdateExtraDto dto)
    {
        return (await service.Update(dto, id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }

    /// <summary>
    /// Realiza una baja lógica del extra, conservando su información histórica.
    /// </summary>
    [HttpDelete("{id:long}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<bool>> SoftDelete(long id)
    {
        return (await service.SoftDelete(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<bool>()
        );
    }

    /// <summary>
    /// Elimina físicamente un extra de la base de datos.
    /// </summary>
    [HttpDelete("{id:long}/permanente")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<bool>> HardDelete(long id)
    {
        return (await service.HardDelete(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<bool>()
        );
    }

    /// <summary>
    /// Restaura un extra previamente eliminado lógicamente.
    /// </summary>
    [HttpPatch("{id:long}/restaurar")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExtraDto>> Restore(long id)
    {
        return (await service.Restore(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }
}
