using Alquiler_Vehiculos.Errors.Common;

namespace Alquiler_Vehiculos.Errors.Poliza;

/// <summary>Errores de dominio relacionados con las pólizas.</summary>
public static class PolizaError {
    /// <summary>La póliza no existe o está dada de baja lógicamente.</summary>
    /// <param name="id">Identificador de la póliza.</param>
    /// <returns>Error de recurso no encontrado (HTTP 404).</returns>
    public static NotFoundError NotFoundPoliza(Guid id) {
        return new NotFoundError("POLIZA_NO_ENCONTRADA", $"Póliza con ID '{id}' no encontrada.");
    }

    /// <summary>La póliza está desactivada y no se puede asignar a una reserva.</summary>
    /// <param name="id">Identificador de la póliza.</param>
    /// <returns>Error de conflicto con el estado actual de la póliza (HTTP 409).</returns>
    public static ConflictError PolizaInactiva(Guid id) {
        return new ConflictError("POLIZA_INACTIVA", $"No se puede asignar la póliza '{id}' a una reserva porque está desactivada.");
    }

    /// <summary>La póliza básica debe permanecer activa, sin baja lógica y con incremento diario cero.</summary>
    /// <returns>Error de regla de negocio (HTTP 422).</returns>
    public static BusinessRuleError PolizaBasicaProtegida() {
        return new BusinessRuleError("POLIZA_BASICA_PROTEGIDA",
            "La póliza básica no se puede dar de baja ni desactivar y su incremento diario debe permanecer en 0 euros.");
    }

    /// <summary>No se pudo completar la baja lógica de la póliza.</summary>
    /// <returns>Error de regla de negocio (HTTP 422).</returns>
    public static BusinessRuleError BorradoError() {
        return new BusinessRuleError("BORRADO_POLIZA", "No se ha podido completar la baja lógica de la póliza.");
    }
}
