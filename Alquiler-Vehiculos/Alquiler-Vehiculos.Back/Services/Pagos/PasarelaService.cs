using Alquiler_Vehiculos.Dto.Pagos;

namespace Alquiler_Vehiculos.Services.Pagos;

/// <summary>
///     Pasarela simulada determinista para desarrollo y pruebas (RF-22, CU-11).
///     - Si la tarjeta termina en "0000" -> rechazada por fondos insuficientes.
///     - Si la tarjeta termina en "9999" -> rechazada por la entidad emisora.
///     - Cualquier otra tarjeta válida según Luhn -> aprobada con referencia SIM-...
/// </summary>
public class SimulatedPasarelaPagoService : IPasarelaPagoService {
    /// <inheritdoc />
    public Task<ResultadoCobroPasarelaDto> CobrarAsync(string numeroTarjeta, decimal importe, string divisa) {
        // Quitamos espacios o guiones para quedarnos solo con los dígitos
        var soloDigitos = new string(numeroTarjeta.Where(char.IsDigit).ToArray());

        // Referencia única para conciliar el cobro en pagos (RF-22)
        var referencia = $"SIM-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        if (soloDigitos.EndsWith("0000", StringComparison.Ordinal)) {
            return Task.FromResult(new ResultadoCobroPasarelaDto(
                false, referencia, "Fondos insuficientes en la tarjeta"));
        }

        if (soloDigitos.EndsWith("9999", StringComparison.Ordinal)) {
            return Task.FromResult(new ResultadoCobroPasarelaDto(
                false, referencia, "Operación rechazada por la entidad emisora"));
        }

        return Task.FromResult(new ResultadoCobroPasarelaDto(true, referencia));
    }

    /// <inheritdoc />
    public Task<ResultadoReembolsoPasarelaDto> ReembolsarAsync(string referenciaOriginal, decimal importe) {
        var refReembolso = $"REF-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        return Task.FromResult(new ResultadoReembolsoPasarelaDto(true, refReembolso));
    }
}
