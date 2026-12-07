namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Servicio de barrido automático de reservas Confirmada no recogidas en plazo (RF-39, CU-13).
/// Invocable a mano para pruebas deterministas con <see cref="TimeProvider"/> (RF-40).
/// </summary>
public interface IReservaNoPresentadoService {
    /// <summary>Marca como NoPresentado las reservas confirmadas que superaron el plazo sin recogerse.</summary>
    Task<int> ProcesarNoPresentadosAsync(CancellationToken ct = default);
}
