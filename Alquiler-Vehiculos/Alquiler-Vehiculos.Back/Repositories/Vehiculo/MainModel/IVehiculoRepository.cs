using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Models.Vehiculo.Enums;
using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Query;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Repositories.Vehiculo.MainModel;

/// <summary>
/// Define las operaciones de persistencia y consulta de vehículos.
/// No hereda de ICrud porque Create devuelve Result con el vehículo o un error de dominio,
/// mientras que el contrato genérico devuelve únicamente la entidad creada.
/// Este contrato permite comunicar el conflicto de matrícula duplicada sin modificar
/// el CRUD compartido por los demás repositorios.
/// </summary>
public interface IVehiculoRepository {
    
    /// <summary>
    /// Crea un vehículo en el repositorio.
    /// </summary>
    /// <param name="item">Vehículo que se desea guardar.</param>
    /// <returns>El vehículo creado o un error de dominio si su matrícula ya está registrada.</returns>
    Task<Result<VehiculoModel, DomainError>> Create(VehiculoModel item);

    /// <summary>
    /// Obtiene un vehículo por su identificador, incluidos los dados de baja.
    /// </summary>
    /// <param name="key">Identificador del vehículo.</param>
    /// <returns>El vehículo encontrado o null si no existe.</returns>
    Task<VehiculoModel?> GetById(string key);

    /// <summary>Obtiene la entidad rastreada para aplicar cambios dentro de una transacción.</summary>
    Task<VehiculoModel?> GetByIdForUpdate(string key, CancellationToken ct = default);

    /// <summary>Applies editable fields to the tracked vehicle without saving changes.</summary>
    VehiculoModel ApplyChanges(VehiculoModel actual, VehiculoModel datos);

    /// <summary>
    /// Realiza la baja lógica de un vehículo, dejándolo Retirado y con Activo en false.
    /// </summary>
    /// <param name="key">Identificador del vehículo que se desea desactivar.</param>
    /// <returns>True si se realiza la baja o false si el vehículo no existe.</returns>
    /// <remarks>Las comprobaciones de estado, reservas y partes corresponden a la lógica de negocio.</remarks>
    Task<bool> SoftDelete(string key);

    /// <summary>
    /// Actualiza los datos de un vehículo activo.
    /// </summary>
    /// <param name="key">Identificador del vehículo que se desea modificar.</param>
    /// <param name="item">Datos que se aplicarán al vehículo existente.</param>
    /// <returns>El vehículo actualizado o null si no existe o está inactivo.</returns>
    /// <remarks>
    /// No modifica <c>Activo</c>, <c>Estado</c> ni <c>DeletedAt</c>: el alta, la baja y
    /// las transiciones de estado tienen sus propias operaciones. Así un PUT concurrente
    /// no sobrescribe un cambio de estado hecho por otro proceso.
    /// </remarks>
    Task<VehiculoModel?> Update(string key, VehiculoModel item);

    /// <summary>
    /// Obtiene todos los vehículos activos del repositorio.
    /// </summary>
    /// <returns>Colección de vehículos activos ordenados por matrícula.</returns>
    Task<IEnumerable<VehiculoModel>> GetAll();

    /// <summary>
    /// Consulta los vehículos que cumplen los filtros indicados.
    /// </summary>
    /// <param name="request">Filtros opcionales de la búsqueda de vehículos.</param>
    /// <returns>Vehículos coincidentes, o una colección vacía si no hay coincidencias.</returns>
    /// <remarks>
    /// Aplica los filtros del catálogo, no las fechas de recogida y devolución.
    /// El servicio combina estos vehículos con la consulta de disponibilidad por fechas
    /// y calcula las unidades totales y libres de cada grupo.
    /// </remarks>
    Task<IEnumerable<VehiculoModel>> GetByFilters(QueryRequestVehiculoDto request);

    /// <summary>
    /// Comprueba si existe un vehículo por su identificador, incluidos los dados de baja.
    /// </summary>
    /// <param name="key">Identificador del vehículo.</param>
    /// <returns>True si existe o false si no existe.</returns>
    Task<bool> ExistById(string key);
    
    /// <summary>
    /// Comprueba si una matrícula está registrada, incluidos los vehículos dados de baja.
    /// </summary>
    /// <param name="matricula">Matrícula que se desea comprobar.</param>
    /// <returns>True si la matrícula está registrada o false si no lo está.</returns>
    Task<bool> ExistByMatricula(string matricula);
    
    /// <summary>
    /// Obtiene un vehículo por su matrícula, incluidos los dados de baja.
    /// </summary>
    /// <param name="matricula">Matrícula del vehículo que se desea consultar.</param>
    /// <returns>El vehículo encontrado o null si no existe.</returns>
    Task<VehiculoModel?> GetByMatricula(string matricula);
    
    /// <summary>
    /// Cuenta los vehículos activos y recupera la página solicitada, ordenada por matrícula.
    /// </summary>
    /// <param name="page">Número de página, desde 1.</param>
    /// <param name="pageSize">Número máximo de elementos por página.</param>
    /// <returns>Elementos de la página y total de registros.</returns>
    Task<(IEnumerable<VehiculoModel> Items, int TotalItems)> GetPaged(int page, int pageSize);
    
    /// <summary>
    /// Reactiva un vehículo por su identificador, <b>solo si está retirado</b>,
    /// dejándolo Disponible y con Activo en true.
    /// </summary>
    /// <param name="key">Identificador del vehículo que se desea restaurar.</param>
    /// <returns>El vehículo restaurado o null si no existe o no está retirado.</returns>
    /// <remarks>
    /// La comprobación del estado viaja en el <c>WHERE</c> del <c>UPDATE</c>:
    /// un vehículo reservado, alquilado o en mantenimiento nunca se libera.
    /// </remarks>
    Task<VehiculoModel?> Restore(string key);

    /// <summary>
    /// Cambia el estado de un vehículo activo <b>solo si su estado actual es</b>
    /// <paramref name="esperado"/> (compare-and-set). Se usa en las transiciones de RF-05
    /// que no son una baja ni una restauración, como la entrada y la salida del taller.
    /// </summary>
    /// <param name="key">Identificador del vehículo.</param>
    /// <param name="esperado">Estado que debe tener ahora para aplicar el cambio.</param>
    /// <param name="nuevo">Estado resultante.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>True si se cambió; false si no existe, está inactivo o su estado ya no era el esperado.</returns>
    /// <remarks>
    /// El estado esperado viaja en el <c>WHERE</c> del <c>UPDATE</c>: si otro proceso lo cambió
    /// entre la lectura y la escritura, no se pisa su cambio. Participa en la transacción en curso.
    /// </remarks>
    Task<bool> CambiarEstado(string key, EstadoVehiculo esperado, EstadoVehiculo nuevo, CancellationToken ct = default);
}
