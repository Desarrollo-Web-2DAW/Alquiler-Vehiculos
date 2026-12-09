using System.Security.Claims;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Extensions;
using Alquiler_Vehiculos.Infrastructure;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Services.Reservas;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Alquiler_Vehiculos.Controllers.Pagos;

/// <summary>
/// Endpoints REST de cobros asociados a una reserva (RF-21, RF-22, RF-46, CU-10, CU-11, CU-20).
/// Nunca devuelve el número de tarjeta ni el CVC: solo marca y últimos cuatro dígitos.
/// </summary>
[ApiController]
[Route("api/reservas/{reservaId:guid}/pagos")]
[Produces("application/json")]
[Authorize(Policy = PolicyNames.Cliente)]
public class PagosController(
    IPagoService pagoService,
    IReservaService reservaService,
    ILogger<PagosController> logger
) : ControllerBase {
    /// <summary>Lista todos los intentos de pago (aprobados, rechazados o reembolsados) de una reserva (RF-22).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PagoResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PagoResponseDto>>> GetByReserva(Guid reservaId) {
        if (EsMecanico()) return Forbid();

        if (!EsPersonalOperaciones()) {
            var reserva = await reservaService.FindByIdAsync(reservaId);
            if (reserva.IsFailure) return reserva.Error.ToHttpResult<IReadOnlyList<PagoResponseDto>>();

            var clienteId = ObtenerClienteId();
            if (!clienteId.HasValue || reserva.Value.ClienteId != clienteId.Value) return Forbid();
        }

        var resultado = await pagoService.FindByReservaIdAsync(reservaId);
        return resultado.Match(
            pagos => Ok(pagos),
            error => error.ToHttpResult<IReadOnlyList<PagoResponseDto>>());
    }

    /// <summary>Tramita el pago con tarjeta de crédito de una reserva Pendiente (RF-21, RF-22, CU-10, CU-11, CU-20).</summary>
    [HttpPost]
    [ProducesResponseType(typeof(PagoResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PagoResponseDto>> Pagar(
        Guid reservaId,
        [FromBody] PagarReservaDto dto) {
        if (EsMecanico()) return Forbid();

        if (!EsPersonalOperaciones()) {
            var reserva = await reservaService.FindByIdAsync(reservaId);
            if (reserva.IsFailure) return reserva.Error.ToHttpResult<PagoResponseDto>();

            var clienteId = ObtenerClienteId();
            if (!clienteId.HasValue || reserva.Value.ClienteId != clienteId.Value) return Forbid();
        }

        var usuarioId = ObtenerUsuarioId();
        logger.LogInformation("Intento de pago para reserva {ReservaId} por usuario {UsuarioId}", reservaId, usuarioId);

        var resultado = await pagoService.PagarReservaAsync(reservaId, dto, usuarioId);
        return resultado.Match(
            pago => CreatedAtAction(nameof(GetByReserva), new { reservaId }, pago),
            error => error.ToHttpResult<PagoResponseDto>());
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

    private Guid? ObtenerUsuarioId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private Guid? ObtenerClienteId() =>
        Guid.TryParse(User.FindFirstValue("cliente_id"), out var id) ? id : null;
}
