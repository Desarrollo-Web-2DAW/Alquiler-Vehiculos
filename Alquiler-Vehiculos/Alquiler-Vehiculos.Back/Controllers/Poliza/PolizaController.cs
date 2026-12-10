using Alquiler_Vehiculos.Dto.Poliza;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Poliza;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Poliza;

/// <summary>
/// Gestiona el catálogo de pólizas y sus bajas lógicas.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = PolicyNames.Admin)]
public class PolizaController(IPolizaService service) : ControllerBase {

    /// <summary>
    /// Consulta pública de las pólizas activas disponibles para contratar en una reserva (RF-23).
    /// </summary>
    [AllowAnonymous]
    [HttpGet("activas")]
    [ProducesResponseType(typeof(IEnumerable<PolizaDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<PolizaDto>>> GetActivas() {
        var todas = await service.GetAll();
        return Ok(todas.Where(p => p.IsActivo).ToList());
    }

    /// <summary>
    /// Consulta las pólizas no eliminadas, incluidas las desactivadas (solo Admin).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<PolizaDto>>> GetAll() {
        return Ok(await service.GetAll());
    }

    /// <summary>
    /// Consulta una póliza por su identificador GUID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PolizaDto>> GetById(Guid id) {
        return (await service.GetById(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<PolizaDto>()
        );
    }

    /// <summary>
    /// Crea una póliza y devuelve la ubicación del recurso.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(PolizaDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PolizaDto>> Create([FromBody] CreatePolizaDto dto) {
        return (await service.Create(dto)).Match(
            response => CreatedAtAction(nameof(GetById), new { id = response.Id }, response),
            error => error.ToHttpResult<PolizaDto>()
        );
    }

    /// <summary>
    /// Sustituye los datos y el estado de activación de una póliza, sin modificar su baja lógica.
    /// </summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PolizaDto>> Update(Guid id, [FromBody] UpdatePolizaDto dto) {
        return (await service.Update(dto, id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<PolizaDto>()
        );
    }

    /// <summary>
    /// Da de baja lógicamente una póliza, conservando sus datos y desactivándola.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<bool>> Delete(Guid id) {
        return (await service.SoftDelete(id)).Match(
            response => Ok(response),
            error => error.ToHttpResult<bool>()
        );
    }
}
