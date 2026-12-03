namespace Alquiler_Vehiculos.Dto.Poliza;

/// <summary>
/// Datos de entrada para crear una póliza.
/// </summary>
public record CreatePolizaDto {
    
    /// <summary>Nombre de la póliza.</summary>
    public string Nombre { get; set; } = string.Empty;
    
    /// <summary>Descripción de la cobertura de la póliza.</summary>
    public string Descripcion { get; set; } = string.Empty;
    
    /// <summary>Importe que se añade al precio del alquiler por cada día.</summary>
    public decimal IncrementoDiario { get; set; }
    
    /// <summary>Indica si la póliza está activa; por defecto se crea activa.</summary>
    public bool Activo { get; set; } = true;
}