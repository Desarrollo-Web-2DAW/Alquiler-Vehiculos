using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Storage;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Services.Storage;
using CSharpFunctionalExtensions;
using Microsoft.Extensions.Options;

namespace Alquiler_Vehiculos.Services.StorageRefact;

public class StorageServiceRefactor : IStorageServiceRefactor
{
    private readonly StorageSettings _settings;
    private readonly string _rootPath;
    private readonly string _uploadPath;
    private readonly ILogger<StorageService> _logger;

    /// <summary>
    /// Lee los límites y tipos admitidos, calcula la ubicación del almacenamiento
    /// y crea su carpeta si todavía no existe, sin borrar su contenido.
    /// </summary>
    /// <param name="settings">Configuración que contiene la sección Storage.</param>
    /// <param name="logger">Registrador de los mensajes y errores de este servicio.</param>
    public StorageServiceRefactor(IOptions<StorageSettings> settings, ILogger<StorageService> logger)
    {
        _settings = settings.Value;
        _logger = logger;
        _uploadPath = _settings.UploadPath;
        
        var webRoot = string.IsNullOrEmpty(_settings.CustomRootPath) ?  Environment.CurrentDirectory : _settings.CustomRootPath;
            
        _rootPath = Path.Combine(webRoot, _uploadPath);

        if (!Directory.Exists(_rootPath))
        {
            Directory.CreateDirectory(_rootPath);
            _logger.LogInformation("Directorio raíz de almacenamiento creado en: {Path}", _rootPath);
        }
        
        _logger.LogInformation("Storage service inicializado correctamente en: {Path}", _rootPath);
    }

    /// <inheritdoc cref="IStorageService.SaveFileAsync"/>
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

            return GetRelativePath(fileName, folder);;
        }
        catch (Exception e)
        {
            await DeleteFileAsync(filePath);
            _logger.LogError(e, "Error crítico al guardar el archivo {FileName} en la carpeta {Folder}", fileName, folder);
            return StorageError.ErrorGuardando();
        }
    }
    
    /// <inheritdoc cref="IStorageService.DeleteFileAsync"/>
    public Task<Result<bool, DomainError>> DeleteFileAsync(string? filename)
    {
        if (!FileExists(filename))
        {
            _logger.LogWarning("No se encontró el archivo {Filename}", filename);
            return Task.FromResult<Result<bool, DomainError>>(true);
        }
        
        try
        {
            File.Delete(ResolvePath(filename));
            _logger.LogInformation("Archivo eliminado correctamente: {Filename}", filename);
            return Task.FromResult<Result<bool, DomainError>>(true);
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error al intentar eliminar el archivo {Filename}", filename);

            return Task.FromResult<Result<bool, DomainError>>(StorageError.ErrorEliminando());
        }
    }

    /// <inheritdoc cref="IStorageService.FileExists"/>
    public bool FileExists(string? filename)
    {
        if (string.IsNullOrWhiteSpace(filename))
            return false;

        var exists = File.Exists(ResolvePath(filename));

        _logger.LogDebug("Comprobando existencia del archivo {Filename}: {Exists}", filename, exists);

        return exists;
    }

    /// <inheritdoc cref="IStorageService.GetFullPath"/>
    /// <remarks>
    /// Devuelve sin cambios las rutas que Path.IsPathRooted reconoce como enraizadas.
    /// Para las demás, retira el prefijo de uploads si aparece y las combina con la raíz del almacenamiento.
    /// </remarks>
    public string GetFullPath(string filename)
    {
        filename = filename.Replace('\\', '/').TrimStart('/');

        var prefix = $"{_uploadPath.Trim('/')}/";

        if (filename.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            filename = filename[prefix.Length..];

        var root = Path.GetFullPath(_rootPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, filename));

        return fullPath;
    }

    /// <inheritdoc cref="IStorageService.GetRelativePath"/>
    public string GetRelativePath(string filename, string folder = "vehiculos")
    {
        return $"/{_uploadPath}/{folder}/{filename}";
    }
    
    /// <inheritdoc cref="IStorageService.GetFileName"/>
    public string GetFileName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("La ruta no puede estar vacía.", nameof(path));

        return Path.GetFileName(path.Replace('\\', '/'));
    }
    
    /// <summary>
    /// Genera un nombre de archivo único combinando una marca de tiempo UTC y un GUID corto, 
    /// conservando únicamente la extensión original en minúsculas. Se descarta el nombre 
    /// original para evitar problemas de compatibilidad con caracteres especiales o de otros idiomas.
    /// </summary>
    /// <param name="fileName">Nombre original del archivo del cual se extraerá la extensión.</param>
    /// <returns>Un nombre de archivo único y seguro para contenedores y sistemas de almacenamiento.</returns>
    private static string GenerateUniqueFilename(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var uniqueId = Guid.NewGuid().ToString("N")[..8];
        return $"{timestamp}_{uniqueId}{extension}";
    }
    
    /// <summary>
    /// Resuelve la ruta de un archivo convirtiéndola en una ruta física absoluta.
    /// Si la ruta proporcionada ya es absoluta, la normaliza directamente.
    /// En caso contrario, obtiene su ruta física a partir del directorio raíz de almacenamiento.
    /// </summary>
    /// <param name="filename">Ruta relativa o absoluta del archivo.</param>
    /// <returns>Ruta física absoluta del archivo.</returns>
    private string ResolvePath(string filename)
    {
        var fullPath = Path.IsPathRooted(filename) ? Path.GetFullPath(filename) ç: GetFullPath(filename);
        return fullPath;
    }
}