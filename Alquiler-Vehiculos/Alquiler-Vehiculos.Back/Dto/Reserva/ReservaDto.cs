namespace Alquiler_Vehiculos.Dto.Reserva;

public record ReservaDto(
    Guid ClienteId,
    string? VehiculoId,
    string? CategoriaSolicitada,
    DateTime FechaRecogida,
    DateTime FechaDevolucion,
    Guid? PolizaId = null,
    string? Observaciones = null);
    
    
public record CreateReservaDto(
    Guid ClienteId,
    string? VehiculoId,
    string? CategoriaSolicitada,
    DateTime FechaRecogida,
    DateTime FechaDevolucion,
    Guid? PolizaId = null,
    string? Observaciones = null);