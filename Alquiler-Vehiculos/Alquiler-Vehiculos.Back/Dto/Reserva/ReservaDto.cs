using System.Runtime.InteropServices.JavaScript;
using Alquiler_Vehiculos.Enums;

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


public record UpdateReservaDto(DateTime FechaRecogida, DateTime FechaDevolucion);

public record CancelarReservaDto(string Motivo = null);

public record DevolverReservaDto(
    DateTime? FechaDevolucionReal = null,
    string? Observaciones = null);

public record CambioEstadoResponseDto(
    Guid Id,
    TipoLineaReserva Tipo,
    string Concepto,
    int Cantidad,
    decimal PrecioUnitario,
    decimal Subtotal);


public record ReservaResponseDto(
    Guid Id,
    string Codigo,
    Guid ClienteId,
    string NombreCliente,
    string VehiculoId,
    Guid? TrabajadorId,
    DateTime FechaRecogida,
    DateTime FechaDevolucion,
    DateTime? FechaDevolucionReal,
    DateTime? ExpiraEn,
    EstadoReserva EstadoReserva
);



    