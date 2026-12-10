using Alquiler_Vehiculos.Errors.Common;

namespace Alquiler_Vehiculos.Errors.Valoraciones;

public static class ValoracionError {
    public static NotFoundError NotFoundValoracion(Guid id) =>
        new NotFoundError(
            "VALORACION_NOT_FOUND",
            $"No se ha encontrado la valoración con ID {id}");

    public static NotFoundError NotFoundValoracionDeReserva(Guid reservaId) =>
        new NotFoundError(
            "VALORACION_NOT_FOUND",
            $"La reserva con ID {reservaId} no tiene ninguna valoración");

    public static ConflictError ReservaYaValorada() =>
        new ConflictError(
            "RESERVA_YA_VALORADA",
            "Esta reserva ya tiene una valoración");

    public static ConflictError ReservaNoFinalizada() =>
        new ConflictError(
            "RESERVA_NO_FINALIZADA",
            "Solo se pueden valorar reservas finalizadas");

    public static NotFoundError ReservaNoEncontrada(Guid id) =>
        new NotFoundError(
            "RESERVA_NOT_FOUND",
            $"No se ha encontrado la reserva con ID {id}");

    public static ForbiddenError SinPermiso() =>
        new ForbiddenError(
            "VALORACION_FORBIDDEN",
            "No tienes permiso para modificar esta valoración");

    public static BusinessRuleError ErrorBorrado() =>
        new BusinessRuleError(
            "VALORACION_DELETE_ERROR",
            "No se ha podido eliminar la valoración");
}
