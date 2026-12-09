using Alquiler_Vehiculos.Dto.Pagos;

namespace Alquiler_Vehiculos.Services.Pagos;

/// <summary>
///     Contrato de la pasarela de pago con tarjeta (RF-22, CU-09, CU-11).
/// </summary>
public interface IPasarelaPagoService {
    /// <summary>Ejecuta un cobro en la pasarela para una reserva.</summary>
    Task<ResultadoCobroPasarelaDto> CobrarAsync(string numeroTarjeta, decimal importe, string divisa);

    /// <summary>Tramita un reembolso total o parcial asociado a un cobro previo.</summary>
    Task<ResultadoReembolsoPasarelaDto> ReembolsarAsync(string referenciaOriginal, decimal importe);
}
