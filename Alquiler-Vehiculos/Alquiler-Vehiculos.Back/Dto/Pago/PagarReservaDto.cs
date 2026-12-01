using Alquiler_Vehiculos.Enums;

namespace Alquiler_Vehiculos.Dto.Pago;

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
    decimal ImporteRembolsado,
    string Divisa,
    EstadoPago Estado,
    DateTime Fecha,
    string MarcaTarjeta,
    string UltimosCuatroDigitos,
    string ReferenciaPasarela,
    string? MotivoRechazo
);