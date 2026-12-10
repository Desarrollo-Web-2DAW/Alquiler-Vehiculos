using Alquiler_Vehiculos.Enums;

namespace Alquiler_Vehiculos.Dto.Reservas;

/// <summary>
///     Extra opcional que el cliente elige al crear la reserva con su cantidad
///     (ej. silla infantil x2, GPS x1) (RF-24).
///     El precio NO lo envía el cliente: el servidor lo lee del catálogo para evitar manipulaciones.
/// </summary>
public record ExtraReservaRequestDto(Guid ExtraId, int Cantidad);

/// <summary>
///     Petición de entrada para crear una reserva (POST /api/reservas) (RF-27, RF-28).
///     Admite las dos vías del enunciado: elegir unidad concreta (VehiculoId o Matricula)
///     o pedir una categoría (CategoriaSolicitada) para que el sistema asigne un vehículo libre.
///     PolizaId es único y opcional: null contrata la básica de 0 euros; otra póliza incluye esa cobertura mínima.
/// </summary>
public record CreateReservaDto(
    Guid ClienteId,
    string? VehiculoId,
    string? Matricula,
    string? CategoriaSolicitada,
    DateTime FechaRecogida,
    DateTime FechaDevolucion,
    Guid? PolizaId = null,
    IReadOnlyList<ExtraReservaRequestDto>? Extras = null,
    string? Observaciones = null);

/// <summary>
///     Petición de entrada para modificar las fechas de una reserva ya existente
///     (PUT/PATCH /api/reservas/{id}/fechas) (CU-14, CU-21).
///     Solo se admite en estados Pendiente o Confirmada; conserva la tarifa diaria congelada.
/// </summary>
public record UpdateReservaDto(DateTime FechaRecogida, DateTime FechaDevolucion);

/// <summary>
///     Petición de entrada para cancelar una reserva (POST /api/reservas/{id}/cancelar) (CU-05, CU-09).
///     Lleva un motivo opcional que queda guardado en la reserva y en el historial de estados.
/// </summary>
public record CancelarReservaDto(string? Motivo = null);

/// <summary>
///     Petición de entrada para registrar la devolución del vehículo en oficina
///     (POST /api/reservas/{id}/devolver) (CU-04, CU-24).
///     Si FechaDevolucionReal es null se usa la hora UTC actual; si supera FechaDevolucion se calcula retraso.
/// </summary>
public record DevolverReservaDto(
    DateTime? FechaDevolucionReal = null,
    string? Observaciones = null);

/// <summary>
///     Salida de cada línea económica congelada de la reserva (Vehiculo, Poliza, Extra o Recargo) (RF-25).
///     Se devuelve dentro de ReservaResponseDto para mostrar el desglose exacto del PrecioTotal.
/// </summary>
public record LineaReservaResponseDto(
    Guid Id,
    TipoLineaReserva Tipo,
    string Concepto,
    int Cantidad,
    decimal PrecioUnitario,
    decimal Subtotal);

/// <summary>
///     Salida de cada registro de auditoría de cambio de estado (quién, cuándo y por qué) (RF-31, RI-05).
///     Permite consultar la trazabilidad completa de la máquina de estados de la reserva.
/// </summary>
public record CambioEstadoResponseDto(
    EstadoReserva? EstadoAnterior,
    EstadoReserva EstadoNuevo,
    Guid? RealizadoPorUsuarioId,
    string? Motivo,
    DateTime FechaCambio);

/// <summary>
///     Salida agrupada de la búsqueda de disponibilidad por fechas (GET /api/reservas/disponibilidad) (RF-26).
///     Indica cuántas unidades quedan libres de una categoría, la tarifa diaria más baja y el precio estimado.
/// </summary>
public record DisponibilidadCategoriaDto(
    string Categoria,
    int UnidadesLibres,
    decimal TarifaMinimaDia,
    decimal PrecioEstimado);

/// <summary>
///     Salida de disponibilidad exacta de un vehículo concreto consultado por matrícula (RF-26).
/// </summary>
public record DisponibilidadVehiculoDto(
    string VehiculoId,
    string Matricula,
    string Descripcion,
    string Categoria,
    bool Disponible,
    decimal PrecioBaseDia,
    decimal PrecioEstimado,
    string? MotivoNoDisponible = null);

/// <summary>
///     Salida completa de una reserva para la API (RF-28).
///     Separa la respuesta pública de la entidad de BD (oculta IsDeleted, DeletedAt, Version/xmin
///     y evita ciclos de serialización con Cliente/Trabajador/Pagos).
/// </summary>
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
    EstadoReserva Estado,
    decimal PrecioTotal,
    string Divisa,
    string? Observaciones,
    string? MotivoCancelacion,
    DateTime CreatedAt,
    IReadOnlyList<LineaReservaResponseDto> Lineas,
    IReadOnlyList<CambioEstadoResponseDto> HistorialEstados);

/// <summary>Datos mínimos de un vehículo que necesita Reservas desde la BD de catálogo.</summary>
public record VehiculoCatalogoDto(
    string Id,
    string Matricula,
    string Descripcion,
    string Categoria,
    string Color,
    decimal PrecioBaseDia,
    string Estado,
    string Marca = "",
    string Modelo = "");

/// <summary>Entrada opcional para resolver reservas vivas de un vehículo que entra al taller (RF-07).</summary>
public record ResolverTallerVehiculoDto(string? Motivo = null);

/// <summary>Detalle de la resolución aplicada a una reserva afectada por entrada al taller (RF-07).</summary>
public record ReservaAfectadaTallerDto(
    Guid ReservaId,
    string Codigo,
    string Solucion,
    string? NuevoVehiculoId,
    string? NuevaMatricula,
    decimal? ImporteReembolsado);

/// <summary>Resumen de reservas reasignadas o canceladas para liberar un vehículo hacia taller (RF-07).</summary>
public record ResolucionTallerVehiculoDto(
    string VehiculoId,
    int Reasignadas,
    int Canceladas,
    IReadOnlyList<ReservaAfectadaTallerDto> Detalle);

/// <summary>Entrada para reasignar las reservas vivas de un trabajador antes de su baja (CU-18).</summary>
public record ReasignarReservasTrabajadorDto(Guid TrabajadorDestinoId);

/// <summary>Resumen de reservas vivas reasignadas de un trabajador a otro (CU-18).</summary>
public record ReasignacionReservasTrabajadorDto(
    Guid TrabajadorOrigenId,
    Guid TrabajadorDestinoId,
    int ReservasReasignadas);
