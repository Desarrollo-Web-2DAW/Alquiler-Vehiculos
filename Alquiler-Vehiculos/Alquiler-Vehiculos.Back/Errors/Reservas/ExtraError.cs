using Alquiler_Vehiculos.Errors.Common;

namespace Alquiler_Vehiculos.Errors.Reservas;

/// <summary>
/// Contiene los errores de dominio relacionados con la entidad Extra.
/// </summary>
public static class ExtraError
{
    /// <summary>
    /// Crea un error cuando no se encuentra un extra por su identificador.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Una instancia de NotFoundError (HTTP 404).</returns>
    public static NotFoundError NotFoundExtra(object id)
    {
        return new NotFoundError(
            "EXTRA_NO_ENCONTRADO",
            $"Extra con ID '{id}' no encontrado."
        );
    }

    /// <summary>
    /// Crea un error cuando no se encuentra un extra por su nombre.
    /// </summary>
    /// <param name="nombre">Nombre del extra buscado.</param>
    /// <returns>Una instancia de NotFoundError (HTTP 404).</returns>
    public static NotFoundError NotFoundExtraNombre(string nombre)
    {
        return new NotFoundError(
            "EXTRA_NO_ENCONTRADO",
            $"Extra con nombre '{nombre}' no encontrado."
        );
    }

    /// <summary>
    /// Crea un error cuando se intenta crear o actualizar
    /// un extra con un nombre que ya está registrado.
    /// </summary>
    /// <param name="nombre">Nombre duplicado.</param>
    /// <returns>Una instancia de ConflictError (HTTP 409).</returns>
    public static ConflictError ExtraYaExiste(string nombre)
    {
        return new ConflictError(
            "EXTRA_NOMBRE_DUPLICADO",
            $"Ya existe un extra con el nombre '{nombre}'."
        );
    }

    /// <summary>
    /// Crea un error cuando se intenta operar (actualizar/borrar) con un extra
    /// que está marcado como inactivo.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Una instancia de ConflictError (HTTP 409).</returns>
    public static ConflictError ExtraYaInactivo(Guid id)
    {
        return new ConflictError(
            "EXTRA_YA_INACTIVO",
            $"No se puede operar con el extra '{id}' porque está dado de baja."
        );
    }
    
    /// <summary>
    /// Crea un error cuando se intenta realizar una eliminación física u operación
    /// restrictiva sobre un extra que está siendo referenciado por una o más reservas.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Una instancia de ConflictError (HTTP 409).</returns>
    public static ConflictError ExtraTieneReservasReferenciadas(Guid id)
    {
        return new ConflictError(
            "EXTRA_TIENE_RESERVAS_REFERENCIADAS",
            $"No se puede realizar la operación porque el extra '{id}' está siendo referenciado por una o más reservas."
        );
    }

    /// <summary>
    /// Crea un error cuando se intenta restaurar un extra
    /// que ya está activo.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Una instancia de ConflictError (HTTP 409).</returns>
    public static ConflictError ExtraYaActivo(Guid id)
    {
        return new ConflictError(
            "EXTRA_YA_ACTIVO",
            $"No se puede restaurar el extra '{id}' porque ya está activo."
        );
    }

    /// <summary>
    /// Crea un error cuando no se puede realizar el borrado
    /// físico o lógico de un extra.
    /// </summary>
    /// <returns>Una instancia de BusinessRuleError.</returns>
    public static BusinessRuleError BorradoError()
    {
        return new BusinessRuleError(
            "BORRADO_EXTRA",
            "No se ha podido completar la operación de borrado del extra."
        );
    }

    /// <summary>
    /// Crea un error cuando no se puede restaurar un extra.
    /// </summary>
    /// <returns>Una instancia de BusinessRuleError.</returns>
    public static BusinessRuleError RestauracionError()
    {
        return new BusinessRuleError(
            "RESTAURACION_EXTRA",
            "No se ha podido completar la operación de restauración del extra."
        );
    }

    /// <summary>
    /// Crea un error cuando no se puede eliminar físicamente
    /// un extra porque tiene reservas asociadas.
    /// </summary>
    /// <param name="id">Identificador del extra.</param>
    /// <returns>Una instancia de ConflictError (HTTP 409).</returns>
    public static ConflictError ExtraConReservas(Guid id)
    {
        return new ConflictError(
            "EXTRA_CON_RESERVAS",
            $"No se puede eliminar físicamente el extra '{id}' porque tiene reservas asociadas."
        );
    }
}
