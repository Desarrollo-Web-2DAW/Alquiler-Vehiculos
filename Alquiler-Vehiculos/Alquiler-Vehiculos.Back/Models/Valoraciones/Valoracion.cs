using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Models.Vehiculo;

namespace Alquiler_Vehiculos.Models.Valoraciones;

public record Valoracion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    
    public Guid ReservaId { get; set; }
    public string VehiculoId { get; set; } = string.Empty;
    public Guid ClienteId { get; set; }
    
    public int Puntuacion { get; set; }
    public string Texto { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.UtcNow;
    
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}