using Alquiler_Vehiculos.Enums;

namespace Alquiler_Vehiculos.Dto.Reservas;

public record ReservaCaducableDto {
    public Guid ReservaId { get; set; }
    public string CodigoReferencia { get; set; } = string.Empty;
    public string? VehiculoId { get; set; }
    public string VehiculoDescripcion { get; set; } = string.Empty;
    public string ClienteNombre { get; set; }  = string.Empty;
    public string ClienteEmail { get; set; }   = string.Empty;
    public DateOnly FechaRecogida { get; set; }
    public DateOnly FechaDevolucion { get; set; }
    public EstadoReserva Estado { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool TienePagoAprobado { get; set; }
}