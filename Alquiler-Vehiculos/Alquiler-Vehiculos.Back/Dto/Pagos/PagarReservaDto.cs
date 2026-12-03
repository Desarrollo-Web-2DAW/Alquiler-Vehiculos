using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Reservas;

namespace Alquiler_Vehiculos.Dto.Pagos;

/// <summary>
/// Entrada para pagar una reserva (POST /api/reservas/{reservaId}/pagos).
/// Solo admite TipoMedio = "Credito". El CVC solo se valida en memoria y JAMÁS se guarda.
/// </summary>
public record PagarReservaDto(
    string TipoMedio,
    string NumeroTarjeta,
    int MesCaducidad,
    int AnioCaducidad,
    string Cvc
);

/// <summary>
/// Respuesta segura de un pago (RF-22): solo viajan MarcaTarjeta y UltimosCuatroDigitos,
/// nunca el número de tarjeta ni cifrado ni en claro, ni el CVC.
/// </summary>
public record PagoResponseDto(
    Guid Id,
    Guid ReservaId,
    decimal Importe,
    decimal? ImporteReembolsado,
    string Divisa,
    EstadoPago Estado,
    DateTime Fecha,
    string MarcaTarjeta,
    string UltimosCuatroDigitos,
    string ReferenciaPasarela,
    string? MotivoRechazo
);

/// <summary>Resultado devuelto por la pasarela de pago al intentar un cobro (RF-22, CU-11).</summary>
public record ResultadoCobroPasarelaDto(
    bool Aprobado,
    string ReferenciaPasarela,
    string? MotivoRechazo = null);

/// <summary>Resultado devuelto por la pasarela de pago al tramitar un reembolso (CU-09, CU-13).</summary>
public record ResultadoReembolsoPasarelaDto(
    bool Aprobado,
    string ReferenciaReembolso,
    string? MotivoError = null);