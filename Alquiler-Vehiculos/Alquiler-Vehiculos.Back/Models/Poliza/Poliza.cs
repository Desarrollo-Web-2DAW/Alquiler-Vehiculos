
namespace Alquiler_Vehiculos.Models.Poliza;

/// <summary>
/// Póliza de seguro y suplemento diario aplicable al alquiler de un vehículo.
/// </summary>
public record Poliza {
    /// <summary>Identificador GUID de la póliza generado por el servidor.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();
    
    /// <summary>Nombre de la póliza.</summary>
    public string Nombre { get; init; } = string.Empty;
    
    /// <summary>Descripción de la cobertura de la póliza.</summary>
    public string Descripcion { get; init; } = string.Empty;
    
    /// <summary>Importe que se añade al precio del alquiler por cada día.</summary>
    public decimal IncrementoDiario { get; init; }

    /// <summary>Indica si es la póliza básica obligatoria de 0 euros, independientemente de su nombre o GUID.</summary>
    public bool EsBasica { get; init; }
    
    /// <summary>Indica si la póliza está activa; permite conservarla al darla de baja.</summary>
    public bool Activo { get; init; }

    /// <summary>Fecha de creación en UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Fecha de la última modificación en UTC, si se ha modificado.</summary>
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Fecha de baja lógica en UTC, si se ha dado de baja.</summary>
    public DateTime? DeletedAt { get; set; }
    
    /// <summary>Indica si la póliza se ha dado de baja lógicamente.</summary>
    public bool IsDeleted { get; init; }
}
