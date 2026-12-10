using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Pagos;

/// <summary>
///     Contrato de negocio del módulo de pagos con tarjeta (RF-21, RF-22, CU-10, CU-11, CU-20).
/// </summary>
public interface IPagoService {
    /// <summary>Obtiene el historial de intentos de pago de una reserva.</summary>
    Task<Result<IReadOnlyList<PagoResponseDto>, DomainError>> FindByReservaIdAsync(Guid reservaId);

    /// <summary>
    ///     Procesa el pago con tarjeta de crédito de una reserva pendiente,
    ///     la pasa a Confirmada en transacción atómica y envía el acuse por correo.
    /// </summary>
    Task<Result<PagoResponseDto, DomainError>> PagarReservaAsync(
        Guid reservaId,
        PagarReservaDto dto,
        Guid? usuarioId = null);
}
