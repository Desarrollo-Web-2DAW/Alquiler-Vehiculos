namespace Alquiler_Vehiculos.Services.Reserva;

public interface IReservaCaducidadService {
    Task<int> ProcesarCaducadasAsync(CancellationToken ct = default);
}