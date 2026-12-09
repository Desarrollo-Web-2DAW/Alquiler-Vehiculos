using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Models.Reservas;

namespace Alquiler_Vehiculos.Mappers.Reservas;

public static class ReservaMapper {
    public static ReservaResponseDto ToDto(this Reserva reserva) => new(
        reserva.Id,
        reserva.Codigo,
        reserva.ClienteId,
        reserva.Cliente is not null ? $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}" : string.Empty,
        reserva.VehiculoId,
        reserva.TrabajadorId,
        reserva.FechaRecogida,
        reserva.FechaDevolucion,
        reserva.FechaDevolucionReal,
        reserva.ExpiraEn,
        reserva.Estado,
        reserva.PrecioTotal,
        reserva.Divisa,
        reserva.Observaciones,
        reserva.MotivoCancelacion,
        reserva.CreatedAt,
        reserva.Lineas.Select(l => new LineaReservaResponseDto(l.Id, l.Tipo, l.Concepto, l.Cantidad, l.PrecioUnitario, l.Subtotal)).ToList(),
        reserva.HistorialEstados
            .OrderBy(h => h.FechaCambio)
            .Select(h => new CambioEstadoResponseDto(h.EstadoAnterior, h.EstadoNuevo, h.RealizadoPorUsuarioId, h.Motivo, h.FechaCambio))
            .ToList()
    );

    public static IReadOnlyList<LineaEmailDto> ToEmailDto(this Reserva reserva) =>
        reserva.Lineas
            .Select(l => new LineaEmailDto(l.Concepto, l.Cantidad, l.PrecioUnitario, l.Subtotal))
            .ToList();
}
