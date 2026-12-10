namespace Alquiler_Vehiculos.Services.Reservas;

public interface IReservaCaducidadService {
    Task<int> ProcesarCaducadasAsync(CancellationToken ct = default);
}
