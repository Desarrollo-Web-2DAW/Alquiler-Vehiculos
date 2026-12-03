using Alquiler_Vehiculos.Dto.Reserva;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Repositories.Reserva;

public interface IReservaCaducadaRepository {
    Task<IReadOnlyList<ReservaCaducableDto>> ObtenerPendientesParaCaducarAsync(DateTime corteUtc);
    
    Task<bool> ComprobarEstadoReservaAsync(Guid reservaId, DateTime ahoraUtc);
}