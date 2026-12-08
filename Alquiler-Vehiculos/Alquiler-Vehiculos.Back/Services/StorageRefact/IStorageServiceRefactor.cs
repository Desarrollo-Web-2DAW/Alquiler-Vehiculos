
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.StorageRefact;

/// <summary>
/// Define las operaciones disponibles para gestionar el almacenamiento
/// de archivos dentro de la aplicación.
/// </summary>
public interface IStorageServiceRefactor
{
    /// <summary>
    /// Guarda un archivo en el directorio de almacenamiento indicado,
    /// generando un nombre único para evitar colisiones.
    /// </summary>
    /// <param name="file">Archivo recibido que se desea almacenar.</param>
    /// <param name="folder">Carpeta de destino dentro del almacenamiento.</param>
    /// <param name="ct">Token para cancelar la operación de guardado.</param>
    /// <returns>
    /// Un resultado que contiene la ruta relativa del archivo guardado
    /// si la operación tiene éxito, o un error de dominio si falla.
    /// </returns>
    Task<Result<string, DomainError>> SaveFileAsync(IFormFile file, string folder, CancellationToken ct = default);

    /// <summary>
    /// Elimina un archivo del almacenamiento.
    /// Si el archivo no existe, la operación se considera exitosa.
    /// </summary>
    /// <param name="filename">Ruta o nombre del archivo que se desea eliminar.</param>
    /// <returns>
    /// Un resultado que indica si la operación se ha realizado correctamente
    /// o contiene un error de dominio si se produce un fallo.
    /// </returns>
    Task<Result<bool, DomainError>> DeleteFileAsync(string? filename);

    /// <summary>
    /// Comprueba si un archivo existe dentro del almacenamiento.
    /// </summary>
    /// <param name="filename">Ruta o nombre del archivo que se desea comprobar.</param>
    /// <returns>
    /// True si el archivo existe; false en caso contrario.
    /// </returns>
    bool FileExists(string? filename);

    /// <summary>
    /// Obtiene la ruta física absoluta correspondiente a una ruta de archivo.
    /// </summary>
    /// <param name="filename">Ruta relativa o pública del archivo.</param>
    /// <returns>Ruta física absoluta del archivo.</returns>
    string GetFullPath(string filename);

    /// <summary>
    /// Genera la ruta relativa o pública de un archivo dentro del almacenamiento.
    /// </summary>
    /// <param name="filename">Nombre del archivo.</param>
    /// <param name="folder">Carpeta donde se encuentra el archivo.</param>
    /// <returns>Ruta relativa del archivo.</returns>
    string GetRelativePath(string filename, string folder = "vehiculos");
    
    /// <summary>
    /// Obtiene el nombre de un archivo a partir de una ruta relativa o absoluta.
    /// </summary>
    /// <param name="path">Ruta del archivo.</param>
    /// <returns>Nombre del archivo con su extensión.</returns>
    string GetFileName(string path);
}
