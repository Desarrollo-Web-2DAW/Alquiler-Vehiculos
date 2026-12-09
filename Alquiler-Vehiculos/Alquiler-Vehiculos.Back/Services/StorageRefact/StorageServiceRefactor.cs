using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using CSharpFunctionalExtensions;
using Microsoft.Extensions.Options;

namespace Alquiler_Vehiculos.Services.StorageRefact;

public class StorageServiceRefactor : IStorageServiceRefactor
{
    private readonly StorageSettings _settings;
    private readonly string _rootPath;
    private readonly string _uploadPath;
    private readonly ILogger<StorageServiceRefactor> _logger;

    /// <summary>
    /// Lee los límites y tipos admitidos, calcula la ubicación del almacenamiento
    /// y crea su carpeta si todavía no existe, sin borrar su contenido.
    /// </summary>
    /// <param name="settings">Configuración que contiene la sección Storage.</param>
    /// <param name="logger">Registrador de los mensajes y errores de este servicio.</param>
    public StorageServiceRefactor(IOptions<StorageSettings> settings, ILogger<StorageServiceRefactor> logger)
    {
        _settings = settings.Value;
        _logger = logger;
        _uploadPath = _settings.UploadPath;

        var webRoot = string.IsNullOrEmpty(_settings.CustomRootPath) ? Environment.CurrentDirectory : _settings.CustomRootPath;

        _rootPath = Path.Combine(webRoot, _uploadPath);

        if (!Directory.Exists(_rootPath))
        {
            Directory.CreateDirectory(_rootPath);
            _logger.LogInformation("Directorio raíz de almacenamiento creado en: {Path}", _rootPath);
        }

        _logger.LogInformation("Storage service inicializado correctamente en: {Path}", _rootPath);
    }

    /// <inheritdoc cref="IStorageServiceRefactor.SaveFileAsync"/>
    public async Task<Result<string, DomainError>> SaveFileAsync(IFormFile file, string folder, CancellationToken ct = default)
    {
        string? filePath = null;
        string? fileName = null;
        try
        {
            fileName = GenerateUniqueFilename(file.FileName);
            var mainFolderPath = Path.Combine(_rootPath, folder);
            if (!Directory.Exists(mainFolderPath))
            {
                Directory.CreateDirectory(mainFolderPath);
                _logger.LogInformation("Carpeta de categoría creada: {FolderPath}", mainFolderPath);
            }

            filePath = Path.Combine(mainFolderPath, fileName);

            _logger.LogInformation("Iniciando guardado de archivo: {FileName} en ruta: {FilePath}", fileName, filePath);

            await using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream, ct);
            }

            _logger.LogInformation("Archivo guardado exitosamente: {FileName} ({Size} bytes)", fileName, file.Length);

            return GetRelativePath(fileName, folder);
        }
        catch (OperationCanceledException)
        {
            // Una cancelación no es un fallo del servidor: se registra como aviso, no como error.
            _logger.LogWarning(
                "Guardado cancelado del archivo {OriginalName} ({FileName}) en la carpeta {Folder}; se descarta lo escrito",
                file.FileName, fileName, folder);
            await DeleteFileAsync(filePath);
            return StorageError.ErrorGuardando();
        }
        catch (Exception e)
        {
            // Se registra antes de limpiar para que el log muestre primero la causa real.
            _logger.LogError(e,
                "Error al guardar el archivo {OriginalName} como {FileName} en la carpeta {Folder}; se descarta lo escrito",
                file.FileName, fileName, folder);
            await DeleteFileAsync(filePath);
            return StorageError.ErrorGuardando();
        }
    }

    /// <inheritdoc cref="IStorageServiceRefactor.DeleteFileAsync"/>
    public Task<Result<bool, DomainError>> DeleteFileAsync(string? filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
            return Task.FromResult<Result<bool, DomainError>>(true);

        if (!TryResolveFullPath(filename, out var fullPath))
        {
            // La ruta viene de datos internos: si escapa de la raíz es un dato corrupto o un intento de ataque.
            _logger.LogError("Borrado rechazado: la ruta {Filename} queda fuera del almacenamiento {Root}", filename, _rootPath);
            return Task.FromResult<Result<bool, DomainError>>(StorageError.RutaFueraDelAlmacenamiento());
        }

        if (!File.Exists(fullPath))
        {
            _logger.LogWarning("No se encontró el archivo {Filename} al borrarlo; se considera ya eliminado", filename);
            return Task.FromResult<Result<bool, DomainError>>(true);
        }

        try
        {
            File.Delete(fullPath);
            _logger.LogInformation("Archivo eliminado correctamente: {Filename}", filename);
            return Task.FromResult<Result<bool, DomainError>>(true);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error al eliminar el archivo {Filename} ({FullPath}); el fichero sigue en disco", filename, fullPath);
            return Task.FromResult<Result<bool, DomainError>>(StorageError.ErrorEliminando());
        }
    }

    /// <inheritdoc cref="IStorageServiceRefactor.FileExists"/>
    public bool FileExists(string? filename)
    {
        if (!TryResolveFullPath(filename, out var fullPath))
            return false;

        var exists = File.Exists(fullPath);

        _logger.LogDebug("Comprobando existencia del archivo {Filename}: {Exists}", filename, exists);

        return exists;
    }

    /// <inheritdoc cref="IStorageServiceRefactor.GetFullPath"/>
    /// <exception cref="ArgumentException">La ruta está vacía o queda fuera del almacenamiento.</exception>
    public string GetFullPath(string filename)
    {
        if (!TryResolveFullPath(filename, out var fullPath))
            throw new ArgumentException("La ruta queda fuera del almacenamiento.", nameof(filename));

        return fullPath;
    }

    /// <inheritdoc cref="IStorageServiceRefactor.GetRelativePath"/>
    public string GetRelativePath(string filename, string folder = "vehiculos")
    {
        return $"/{_uploadPath}/{folder}/{filename}";
    }

    /// <inheritdoc cref="IStorageServiceRefactor.GetFileName"/>
    public string GetFileName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));

        return Path.GetFileName(path.Replace('\\', '/'));
    }

    /// <summary>
    /// Genera un nombre de archivo único combinando una marca de tiempo UTC y un GUID corto,
    /// conservando únicamente la extensión original en minúsculas.
    /// </summary>
    private static string GenerateUniqueFilename(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        return $"{timestamp}_{uniqueId}{extension}";
    }

    /// <summary>
    /// Resuelve una ruta pública (<c>/uploads/carpeta/fichero</c>), una ruta relativa a la raíz
    /// o una ruta física dentro de la raíz, y comprueba que el resultado queda dentro del almacenamiento.
    /// Cualquier ruta que escape de la raíz (<c>..</c>, unidad absoluta o ruta UNC) se rechaza.
    /// </summary>
    private bool TryResolveFullPath(string? filename, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(filename)) return false;

        var root = Path.GetFullPath(_rootPath);

        // Ruta física absoluta que ya está dentro de la raíz (p. ej. la que devuelve SaveFileAsync internamente).
        if (Path.IsPathFullyQualified(filename))
        {
            var absoluta = Path.GetFullPath(filename);
            if (IsInside(absoluta, root))
            {
                fullPath = absoluta;
                return true;
            }
        }

        // Ruta pública o relativa: se quita la barra inicial y el prefijo de uploads.
        var relative = filename.Replace('\\', '/').TrimStart('/');

        var prefix = $"{_uploadPath.Trim('/')}/";
        if (relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            relative = relative[prefix.Length..];

        var candidate = Path.GetFullPath(Path.Combine(root, relative));
        if (!IsInside(candidate, root)) return false;

        fullPath = candidate;
        return true;
    }

    private static bool IsInside(string path, string root) =>
        path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
