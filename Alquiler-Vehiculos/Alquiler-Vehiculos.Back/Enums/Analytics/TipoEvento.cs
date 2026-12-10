namespace Alquiler_Vehiculos.Enums.Analytics;

/// <summary>
///     Tipos de eventos de negocio que se registran para su análisis histórico (RI-02).
/// </summary>
public enum TipoEvento {
    ReservaCreada,
    ReservaConfirmada,
    PagoAprobado,
    Recogida,
    Devolucion,
    Cancelacion,
    Caducidad,
    Reembolso,
    NoPresentado,
    EntradaTaller,
    SalidaTaller
}
