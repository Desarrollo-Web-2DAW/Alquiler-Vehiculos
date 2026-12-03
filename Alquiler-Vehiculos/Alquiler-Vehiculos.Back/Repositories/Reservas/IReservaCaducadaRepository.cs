using Alquiler_Vehiculos.Dto.Reservas;

namespace Alquiler_Vehiculos.Repositories.Reservas;

public interface IReservaCaducadaRepository {
    Task<IReadOnlyList<ReservaCaducableDto>> ObtenerPendientesParaCaducarAsync(DateTime corteUtc);
    
    Task<bool> ComprobarEstadoReservaAsync(Guid reservaId, DateTime ahoraUtc);
}