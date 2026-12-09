using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
///     Contrato de negocio del módulo de reservas (RF-25 a RF-33, CU-01 a CU-26).
/// </summary>
public interface IReservaService {
    Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindAllAsync();
    Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindByClienteIdAsync(Guid clienteId);
    Task<Result<ReservaResponseDto, DomainError>> FindByIdAsync(Guid id);
    Task<Result<ReservaResponseDto, DomainError>> FindByCodigoAsync(string codigo);

    /// <summary>RF-26: disponibilidad agrupada por categoría para un rango de fechas.</summary>
    Task<Result<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>> GetDisponibilidadAsync(
        DateTime fechaRecogida,
        DateTime fechaDevolucion,
        string? categoria = null,
        bool esAdmin = false);

    /// <summary>RF-26: disponibilidad exacta de un vehículo concreto buscado por matrícula.</summary>
    Task<Result<DisponibilidadVehiculoDto, DomainError>> GetDisponibilidadPorMatriculaAsync(
        string matricula,
        DateTime fechaRecogida,
        DateTime fechaDevolucion);

    /// <summary>RF-27, RF-30, RNF-01: alta por vehículo/matrícula o categoría con concurrencia mixta.</summary>
    Task<Result<ReservaResponseDto, DomainError>> CreateAsync(
        CreateReservaDto dto,
        Guid? trabajadorId = null,
        Guid? usuarioId = null);

    /// <summary>CU-14, CU-21: modificar fechas en Pendiente/Confirmada manteniendo tarifa congelada.</summary>
    Task<Result<ReservaResponseDto, DomainError>> UpdateFechasAsync(
        Guid id,
        UpdateReservaDto dto,
        Guid? usuarioId = null);

    /// <summary>CU-03, RF-33: Confirmada -> EnCurso (vehículo a EnAlquiler).</summary>
    Task<Result<ReservaResponseDto, DomainError>> RecogerAsync(Guid id, Guid? usuarioId = null);

    /// <summary>CU-04, CU-24, RF-33: EnCurso -> Finalizada (añade días de retraso si los hay).</summary>
    Task<Result<ReservaResponseDto, DomainError>> DevolverAsync(
        Guid id,
        DevolverReservaDto? dto = null,
        Guid? usuarioId = null);

    /// <summary>CU-05, CU-09: Pendiente/Confirmada -> Cancelada (reembolso íntegro si estaba pagada).</summary>
    Task<Result<ReservaResponseDto, DomainError>> CancelarAsync(
        Guid id,
        CancelarReservaDto? dto = null,
        Guid? usuarioId = null);

    /// <summary>CU-13: Confirmada -> NoPresentado (reembolso automático menos 1 día).</summary>
    Task<Result<ReservaResponseDto, DomainError>> MarcarNoPresentadoAsync(Guid id, Guid? usuarioId = null);

    /// <summary>
    /// RF-07, CU-07: resuelve las reservas vivas de un vehículo antes de meterlo al taller
    /// (reasigna a otro vehículo libre de la misma categoría o cancela con reembolso íntegro y aviso al cliente).
    /// </summary>
    Task<Result<ResolucionTallerVehiculoDto, DomainError>> ResolverAfectacionTallerAsync(
        string vehiculoId,
        string? motivo = null,
        Guid? usuarioId = null);

    /// <summary>
    /// CU-09, RF-46: resolución manual por el Responsable de un reembolso que quedó pendiente tras agotar reintentos.
    /// </summary>
    Task<Result<ReservaResponseDto, DomainError>> ReintentarReembolsoPendienteAsync(
        Guid reservaId,
        Guid? usuarioId = null);

    /// <summary>
    /// CU-18, RF-12: reasigna las reservas vivas de un trabajador a otro trabajador activo de Operaciones
    /// para permitir completar su baja lógica.
    /// </summary>
    Task<Result<ReasignacionReservasTrabajadorDto, DomainError>> ReasignarReservasTrabajadorAsync(
        Guid trabajadorOrigenId,
        Guid trabajadorDestinoId,
        Guid? usuarioId = null);
}
