using System.Globalization;
using Alquiler_Vehiculos.Dto.Analytics;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Analytics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Analytics;

/// <summary>
///     Consulta las estadísticas históricas y permite ejecutar manualmente
///     su procesamiento (RF-39, RF-40 y RF-45).
/// </summary>
[ApiController]
[Route("api/estadisticas")]
[Produces("application/json")]
[Authorize(Policy = PolicyNames.Responsable)]
public class EstadisticasController(
    IEstadisticasService estadisticasService,
    ILogger<EstadisticasController> logger
) : ControllerBase {
    /// <summary>Obtiene los modelos más reservados de un periodo mensual.</summary>
    [HttpGet("modelos/{periodo}")]
    [ProducesResponseType(typeof(IReadOnlyList<ModeloMasReservadoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ModeloMasReservadoDto>>> ObtenerModelosMasReservados(
        string periodo,
        [FromQuery] int limite = 10,
        CancellationToken ct = default
    ) {
        if (!EsPeriodoValido(periodo))
            return BadRequest("El periodo debe tener el formato yyyy-MM.");

        if (!EsLimiteValido(limite))
            return BadRequest("El límite debe estar entre 1 y 100.");

        var resultado = await estadisticasService.ObtenerModelosMasReservadosAsync(
            periodo, limite, ct
        );

        return Ok(resultado);
    }

    /// <summary>Obtiene las pólizas más contratadas de un periodo mensual.</summary>
    [HttpGet("polizas/{periodo}")]
    [ProducesResponseType(typeof(IReadOnlyList<PolizaMasContratadaDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<PolizaMasContratadaDto>>> ObtenerPolizasMasContratadas(
        string periodo,
        [FromQuery] int limite = 10,
        CancellationToken ct = default
    ) {
        if (!EsPeriodoValido(periodo))
            return BadRequest("El periodo debe tener el formato yyyy-MM.");

        if (!EsLimiteValido(limite))
            return BadRequest("El límite debe estar entre 1 y 100.");

        var resultado = await estadisticasService.ObtenerPolizasMasContratadasAsync(
            periodo, limite, ct
        );

        return Ok(resultado);
    }

    /// <summary>Obtiene las categorías más alquiladas de un mes.</summary>
    [HttpGet("categorias/{mes}")]
    [ProducesResponseType(typeof(IReadOnlyList<CategoriaMasAlquiladaDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<CategoriaMasAlquiladaDto>>> ObtenerCategoriasMasAlquiladas(
        string mes,
        [FromQuery] int limite = 10,
        CancellationToken ct = default
    ) {
        if (!EsPeriodoValido(mes))
            return BadRequest("El mes debe tener el formato yyyy-MM.");

        if (!EsLimiteValido(limite))
            return BadRequest("El límite debe estar entre 1 y 100.");

        var resultado = await estadisticasService.ObtenerCategoriasMasAlquiladasPorMesAsync(
            mes, limite, ct
        );

        return Ok(resultado);
    }

    /// <summary>Obtiene la ocupación de la flota de una fecha.</summary>
    [HttpGet("ocupacion/{fecha}")]
    [ProducesResponseType(typeof(IReadOnlyList<OcupacionFlotaEstadoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OcupacionFlotaEstadoDto>>> ObtenerOcupacionFlota(
        string fecha,
        CancellationToken ct = default
    ) {
        if (!DateOnly.TryParseExact(
                fecha,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out _
            ))
            return BadRequest("La fecha debe tener el formato yyyy-MM-dd.");

        var resultado = await estadisticasService.ObtenerOcupacionFlotaAsync(fecha, ct);

        return Ok(resultado);
    }

    /// <summary>Obtiene los eventos históricos registrados durante un día.</summary>
    [HttpGet("eventos/dia/{fecha}")]
    [ProducesResponseType(typeof(IReadOnlyList<EventoEstadisticaDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<EventoEstadisticaDto>>> ObtenerEventosPorDia(
        string fecha,
        CancellationToken ct = default
    ) {
        if (!DateOnly.TryParseExact(
                fecha,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var dia
            ))
            return BadRequest("La fecha debe tener el formato yyyy-MM-dd.");

        var resultado = await estadisticasService.ObtenerEventosPorDiaAsync(dia, ct);

        return Ok(resultado);
    }

    /// <summary>Obtiene el historial de eventos de una reserva.</summary>
    [HttpGet("eventos/reserva/{reservaId:guid}")]
    [ProducesResponseType(typeof(IReadOnlyList<EventoEstadisticaDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<EventoEstadisticaDto>>> ObtenerEventosPorReserva(
        Guid reservaId,
        CancellationToken ct = default
    ) {
        var resultado = await estadisticasService.ObtenerEventosPorReservaAsync(
            reservaId, ct
        );

        return Ok(resultado);
    }

    /// <summary>Obtiene el historial de eventos de un vehículo.</summary>
    [HttpGet("eventos/vehiculo/{vehiculoId}")]
    [ProducesResponseType(typeof(IReadOnlyList<EventoEstadisticaDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<EventoEstadisticaDto>>> ObtenerEventosPorVehiculo(
        string vehiculoId,
        CancellationToken ct = default
    ) {
        if (string.IsNullOrWhiteSpace(vehiculoId))
            return BadRequest("El identificador del vehículo es obligatorio.");

        var resultado = await estadisticasService.ObtenerEventosPorVehiculoAsync(
            vehiculoId, ct
        );

        return Ok(resultado);
    }

    /// <summary>
    ///     Ejecuta manualmente la exportación de eventos y la actualización
    ///     de las estadísticas precalculadas.
    /// </summary>
    [Authorize(Policy = PolicyNames.Responsable)]
    [HttpPost("procesar")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ProcesarEstadisticas(CancellationToken ct) {
        logger.LogInformation("Ejecución manual del procesamiento de estadísticas solicitada.");

        await estadisticasService.ProcesarEstadisticasAsync(ct);

        return NoContent();
    }

    private static bool EsPeriodoValido(string periodo) {
        return DateTime.TryParseExact(
            periodo,
            "yyyy-MM",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out _
        );
    }

    private static bool EsLimiteValido(int limite) {
        return limite is >= 1 and <= 100;
    }
}
