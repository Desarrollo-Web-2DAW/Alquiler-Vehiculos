using Alquiler_Vehiculos.Dto.Reservas.Extra;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Reservas.Extra;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Reservas;

/// <summary>
/// Gestiona el catálogo de extras, permitiendo su consulta,
/// creación, actualización, baja lógica, eliminación física
/// y restauración.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ExtraController(IExtraService service) : ControllerBase
{
    /// <summary>
    /// Obtiene todos los extras activos disponibles para los usuarios.
    /// </summary>
    /// <returns>Listado de extras activos.</returns>
    /// <response code="200">Listado obtenido correctamente.</response>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IEnumerable<ExtraDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<ExtraDto>>> GetAll()
    {
        return Ok(await service.GetAll());
    }

    /// <summary>
    /// Obtiene un extra activo mediante su nombre.
    /// </summary>
    /// <param name="nombre">Nombre del extra.</param>
    /// <returns>Información del extra solicitado.</returns>
    /// <response code="200">Extra encontrado.</response>
    /// <response code="404">No existe ningún extra activo con ese nombre.</response>
    [HttpGet("nombre/{nombre}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExtraDto>> GetByNombre(string nombre)
    {
        return (await service.GetByNombre(nombre)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }

    /// <summary>
    /// Obtiene un extra mediante su identificador, incluyendo extras inactivos.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Información del extra solicitado.</returns>
    /// <response code="200">Extra encontrado.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="404">El extra no existe.</response>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExtraDto>> GetById(Guid id)
    {
        return (await service.GetById(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }

    /// <summary>
    /// Obtiene el histórico completo de extras, incluidos los inactivos.
    /// </summary>
    /// <returns>Listado completo de extras.</returns>
    /// <response code="200">Histórico obtenido correctamente.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    [HttpGet("historico")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(IEnumerable<ExtraDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IEnumerable<ExtraDto>>> GetAllHistory()
    {
        return (await service.GetAllHistory()).Match(
            response => Ok(response),
            error => error.ToHttpResult<IEnumerable<ExtraDto>>()
        );
    }

    /// <summary>
    /// Crea un nuevo extra en el catálogo.
    /// </summary>
    /// <param name="dto">Datos necesarios para crear el extra.</param>
    /// <returns>El extra creado.</returns>
    /// <response code="201">Extra creado correctamente.</response>
    /// <response code="400">Los datos proporcionados no son válidos.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="409">Ya existe un extra con ese nombre.</response>
    [HttpPost]
    [Authorize(Policy = PolicyNames.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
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
    /// <param name="id">Identificador del extra.</param>
    /// <param name="dto">Nuevos datos del extra.</param>
    /// <returns>El extra actualizado.</returns>
    /// <response code="200">Extra actualizado correctamente.</response>
    /// <response code="400">Los datos proporcionados no son válidos.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="404">El extra no existe o está inactivo.</response>
    /// <response code="409">Ya existe otro extra con ese nombre.</response>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExtraDto>> Update(
        Guid id,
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
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Resultado de la operación.</returns>
    /// <response code="200">Extra dado de baja correctamente.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="404">El extra no existe.</response>
    /// <response code="409">El extra ya está inactivo.</response>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<bool>> SoftDelete(Guid id)
    {
        return (await service.SoftDelete(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<bool>()
        );
    }

    /// <summary>
    /// Elimina físicamente un extra de la base de datos.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Resultado de la operación.</returns>
    /// <response code="200">Extra eliminado físicamente.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="404">El extra no existe.</response>
    /// <response code="409">No se puede eliminar debido a restricciones de negocio.</response>
    [HttpDelete("{id:guid}/permanente")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<bool>> HardDelete(Guid id)
    {
        return (await service.HardDelete(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<bool>()
        );
    }

    /// <summary>
    /// Restaura un extra previamente dado de baja.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>El extra restaurado.</returns>
    /// <response code="200">Extra restaurado correctamente.</response>
    /// <response code="401">No se ha proporcionado autenticación válida.</response>
    /// <response code="403">El usuario no tiene permisos de administrador.</response>
    /// <response code="404">El extra no existe.</response>
    /// <response code="409">El extra ya está activo o existe un conflicto de negocio.</response>
    [HttpPatch("{id:guid}/restaurar")]
    [Authorize(Policy = PolicyNames.Admin)]
    [ProducesResponseType(typeof(ExtraDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExtraDto>> Restore(Guid id)
    {
        return (await service.Restore(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<ExtraDto>()
        );
    }
}