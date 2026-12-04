namespace Alquiler_Vehiculos.Dto.Poliza;

/// <summary>
/// Datos de una póliza devueltos por la API.
/// </summary>
public record PolizaDto {
    /// <summary>Identificador GUID de la póliza.</summary>
    public Guid Id { get; set; }
    
    /// <summary>Nombre de la póliza.</summary>
    public string Nombre { get; set; } = string.Empty;
    
    /// <summary>Descripción de la cobertura de la póliza.</summary>
    public string Descripcion { get; set; } = string.Empty;
    
    /// <summary>Importe que se añade al precio del alquiler por cada día.</summary>
    public decimal IncrementoDiario { get; set; }
    
    /// <summary>Indica si la póliza está activa.</summary>
    public bool IsActivo { get; set; }
}
