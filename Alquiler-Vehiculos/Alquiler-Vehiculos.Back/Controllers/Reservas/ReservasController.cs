using System.Security.Claims;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Reservas;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Reservas;

/// <summary>
/// Endpoints REST del módulo de reservas (RF-25 a RF-33, RF-46, CU-01 a CU-26).
/// Aplica la matriz de permisos: disponibilidad pública, clientes restringidos a sus propias reservas,
/// operaciones de mostrador solo para personal de Operaciones/Responsable/Admin y bloqueo 403 a Mecánico.
/// </summary>
[ApiController]
[Route("api/reservas")]
[Produces("application/json")]
public class ReservasController(
    IReservaService reservaService,
    ILogger<ReservasController> logger
) : ControllerBase {
    /// <summary>Consulta disponibilidad agrupada por categoría para un rango de fechas (RF-26).</summary>
    [AllowAnonymous]
    [HttpGet("disponibilidad")]
    [ProducesResponseType(typeof(IReadOnlyList<DisponibilidadCategoriaDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<DisponibilidadCategoriaDto>>> GetDisponibilidad(
        [FromQuery] DateTime fechaRecogida,
        [FromQuery] DateTime fechaDevolucion,
        [FromQuery] string? categoria = null) {
        var esAdmin = EsPersonalOperaciones();
        var resultado = await reservaService.GetDisponibilidadAsync(
            fechaRecogida, fechaDevolucion, categoria, esAdmin);

        return resultado.Match(
            lista => Ok(lista),
            error => error.ToHttpResult<IReadOnlyList<DisponibilidadCategoriaDto>>());
    }

    /// <summary>Consulta la disponibilidad exacta de un vehículo concreto por matrícula (RF-26).</summary>
    [AllowAnonymous]
    [HttpGet("disponibilidad/{matricula}")]
    [ProducesResponseType(typeof(DisponibilidadVehiculoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DisponibilidadVehiculoDto>> GetDisponibilidadPorMatricula(
        string matricula,
        [FromQuery] DateTime fechaRecogida,
        [FromQuery] DateTime fechaDevolucion) {
        var resultado = await reservaService.GetDisponibilidadPorMatriculaAsync(
            matricula, fechaRecogida, fechaDevolucion);

        return resultado.Match(
            disponibilidad => Ok(disponibilidad),
            error => error.ToHttpResult<DisponibilidadVehiculoDto>());
    }

    /// <summary>Lista reservas: el personal de operaciones ve todas; un cliente solo las suyas (RF-28, RF-46).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ReservaResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ReservaResponseDto>>> GetAll() {
        if (EsMecanico()) return Forbid();

        if (EsPersonalOperaciones()) {
            var todas = await reservaService.FindAllAsync();
            return todas.Match(
                lista => Ok(lista),
                error => error.ToHttpResult<IReadOnlyList<ReservaResponseDto>>());
        }

        var clienteId = ObtenerClienteId();
        if (clienteId is null) return Forbid();

        var propias = await reservaService.FindByClienteIdAsync(clienteId.Value);
        return propias.Match(
            lista => Ok(lista),
            error => error.ToHttpResult<IReadOnlyList<ReservaResponseDto>>());
    }

    /// <summary>Consulta el detalle de una reserva por ID (con líneas e historial de estados) (RF-28).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservaResponseDto>> GetById(Guid id) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.FindByIdAsync(id);
        if (resultado.IsFailure) return resultado.Error.ToHttpResult<ReservaResponseDto>();
        if (!PuedeAccederAReserva(resultado.Value)) return Forbid();

        return Ok(resultado.Value);
    }

    /// <summary>Consulta una reserva por su código de referencia (RF-28).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpGet("codigo/{codigo}")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservaResponseDto>> GetByCodigo(string codigo) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.FindByCodigoAsync(codigo);
        if (resultado.IsFailure) return resultado.Error.ToHttpResult<ReservaResponseDto>();
        if (!PuedeAccederAReserva(resultado.Value)) return Forbid();

        return Ok(resultado.Value);
    }

    /// <summary>Crea una reserva por vehículo concreto (ID o matrícula) o por categoría (RF-27, RF-30).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpPost]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReservaResponseDto>> Create([FromBody] CreateReservaDto dto) {
        if (EsMecanico()) return Forbid();

        var dtoFinal = dto;
        Guid? trabajadorId = null;

        if (EsPersonalOperaciones()) {
            trabajadorId = ObtenerTrabajadorId();
        } else {
            var clienteId = ObtenerClienteId();
            if (clienteId is null) return Forbid();

            // Un cliente solo puede reservar a su propio nombre (RF-46)
            if (dto.ClienteId != Guid.Empty && dto.ClienteId != clienteId.Value) {
                return Forbid();
            }

            dtoFinal = dto with { ClienteId = clienteId.Value };
        }

        var usuarioId = ObtenerUsuarioId();
        logger.LogInformation("Alta de reserva solicitada por usuario {UsuarioId}", usuarioId);

        var resultado = await reservaService.CreateAsync(dtoFinal, trabajadorId, usuarioId);
        return resultado.Match(
            creada => CreatedAtAction(nameof(GetById), new { id = creada.Id }, creada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>Modifica las fechas de una reserva en estado Pendiente o Confirmada (CU-14, CU-21).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpPut("{id:guid}/fechas")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReservaResponseDto>> UpdateFechas(
        Guid id,
        [FromBody] UpdateReservaDto dto) {
        if (EsMecanico()) return Forbid();

        if (!EsPersonalOperaciones()) {
            var existente = await reservaService.FindByIdAsync(id);
            if (existente.IsFailure) return existente.Error.ToHttpResult<ReservaResponseDto>();
            if (!PuedeAccederAReserva(existente.Value)) return Forbid();
        }

        var resultado = await reservaService.UpdateFechasAsync(id, dto, ObtenerUsuarioId());
        return resultado.Match(
            actualizada => Ok(actualizada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>Registra la recogida del vehículo en oficina: Confirmada → EnCurso (CU-03, RF-33).</summary>
    [Authorize(Policy = PolicyNames.Trabajador)]
    [HttpPost("{id:guid}/recoger")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReservaResponseDto>> Recoger(Guid id) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.RecogerAsync(id, ObtenerUsuarioId());
        return resultado.Match(
            actualizada => Ok(actualizada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>Registra la devolución del vehículo en oficina: EnCurso → Finalizada (CU-04, CU-24, RF-33).</summary>
    [Authorize(Policy = PolicyNames.Trabajador)]
    [HttpPost("{id:guid}/devolver")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReservaResponseDto>> Devolver(
        Guid id,
        [FromBody] DevolverReservaDto? dto = null) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.DevolverAsync(id, dto, ObtenerUsuarioId());
        return resultado.Match(
            actualizada => Ok(actualizada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>Cancela una reserva Pendiente o Confirmada con reembolso íntegro si estaba pagada (CU-05, CU-09).</summary>
    [Authorize(Policy = PolicyNames.Cliente)]
    [HttpPost("{id:guid}/cancelar")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReservaResponseDto>> Cancelar(
        Guid id,
        [FromBody] CancelarReservaDto? dto = null) {
        if (EsMecanico()) return Forbid();

        if (!EsPersonalOperaciones()) {
            var existente = await reservaService.FindByIdAsync(id);
            if (existente.IsFailure) return existente.Error.ToHttpResult<ReservaResponseDto>();
            if (!PuedeAccederAReserva(existente.Value)) return Forbid();
        }

        var resultado = await reservaService.CancelarAsync(id, dto, ObtenerUsuarioId());
        return resultado.Match(
            cancelada => Ok(cancelada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>Marca una reserva Confirmada como NoPresentado con penalización de 1 día (CU-13).</summary>
    [Authorize(Policy = PolicyNames.Trabajador)]
    [HttpPost("{id:guid}/no-presentado")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReservaResponseDto>> MarcarNoPresentado(Guid id) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.MarcarNoPresentadoAsync(id, ObtenerUsuarioId());
        return resultado.Match(
            actualizada => Ok(actualizada),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>
    /// Resuelve las reservas vivas de un vehículo antes de enviarlo al taller (RF-07, CU-07):
    /// reasigna a un vehículo libre de la misma categoría o cancela con reembolso íntegro y aviso.
    /// </summary>
    [Authorize(Policy = PolicyNames.Trabajador)]
    [HttpPost("vehiculos/{vehiculoId}/resolver-taller")]
    [ProducesResponseType(typeof(ResolucionTallerVehiculoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ResolucionTallerVehiculoDto>> ResolverAfectacionTaller(
        string vehiculoId,
        [FromBody] ResolverTallerVehiculoDto? dto = null) {
        if (EsMecanico()) return Forbid();

        var resultado = await reservaService.ResolverAfectacionTallerAsync(
            vehiculoId, dto?.Motivo, ObtenerUsuarioId());
        return resultado.Match(
            resumen => Ok(resumen),
            error => error.ToHttpResult<ResolucionTallerVehiculoDto>());
    }

    /// <summary>
    /// Reintenta y resuelve un reembolso que quedó pendiente tras agotar reintentos automáticos (CU-09, RF-46).
    /// Reservado al Responsable de oficina y al Administrador.
    /// </summary>
    [Authorize(Policy = PolicyNames.Responsable)]
    [HttpPost("{id:guid}/reembolso/reintentar")]
    [ProducesResponseType(typeof(ReservaResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReservaResponseDto>> ReintentarReembolsoPendiente(Guid id) {
        var resultado = await reservaService.ReintentarReembolsoPendienteAsync(id, ObtenerUsuarioId());
        return resultado.Match(
            reserva => Ok(reserva),
            error => error.ToHttpResult<ReservaResponseDto>());
    }

    /// <summary>
    /// Reasigna todas las reservas vivas de un trabajador a otro trabajador activo de Operaciones (CU-18, RF-12).
    /// Paso previo obligatorio antes de dar de baja a un trabajador con reservas vivas.
    /// </summary>
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpPost("trabajadores/{trabajadorOrigenId:guid}/reasignar")]
    [ProducesResponseType(typeof(ReasignacionReservasTrabajadorDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReasignacionReservasTrabajadorDto>> ReasignarReservasTrabajador(
        Guid trabajadorOrigenId,
        [FromBody] ReasignarReservasTrabajadorDto dto) {
        var resultado = await reservaService.ReasignarReservasTrabajadorAsync(
            trabajadorOrigenId, dto.TrabajadorDestinoId, ObtenerUsuarioId());
        return resultado.Match(
            resumen => Ok(resumen),
            error => error.ToHttpResult<ReasignacionReservasTrabajadorDto>());
    }

    // ── Helpers de autorización por claims del JWT (RF-46) ───────────────────

    private bool EsAdmin() => User.IsInRole(nameof(RolUsuario.Admin));

    private bool EsMecanico() =>
        !EsAdmin()
        && !User.IsInRole(nameof(RolUsuario.Responsable))
        && string.Equals(User.FindFirstValue("tipo_trabajador"), nameof(TipoTrabajador.Mecanico), StringComparison.OrdinalIgnoreCase);

    private bool EsPersonalOperaciones() =>
        EsAdmin()
        || User.IsInRole(nameof(RolUsuario.Responsable))
        || (User.IsInRole(nameof(RolUsuario.Trabajador)) && !EsMecanico());

    private bool PuedeAccederAReserva(ReservaResponseDto reserva) {
        if (EsPersonalOperaciones()) return true;
        var clienteId = ObtenerClienteId();
        return clienteId.HasValue && reserva.ClienteId == clienteId.Value;
    }

    private Guid? ObtenerUsuarioId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private Guid? ObtenerClienteId() =>
        Guid.TryParse(User.FindFirstValue("cliente_id"), out var id) ? id : null;

    private Guid? ObtenerTrabajadorId() =>
        Guid.TryParse(User.FindFirstValue("trabajador_id"), out var id) ? id : null;
}
