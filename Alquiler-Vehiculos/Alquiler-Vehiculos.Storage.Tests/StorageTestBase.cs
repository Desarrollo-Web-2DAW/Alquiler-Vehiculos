using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Repositories.StorageRefactor;
using Alquiler_Vehiculos.Services.Storage;
using Alquiler_Vehiculos.Validators.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Alquiler_Vehiculos.Storage.Tests;

public abstract class StorageTestBase {
    protected string RootPath = null!;
    protected PostgreDbContext Db = null!;

    [SetUp]
    public async Task PrepararDirectorioDelContenedor() {
        // Impide ejecutar accidentalmente estas operaciones de disco fuera de Docker.
        if (Environment.GetEnvironmentVariable("STORAGE_TEST_CONTAINER") != "1")
            throw new InvalidOperationException("Ejecuta StorageContainerTests desde Alquiler-Vehiculos.Tests; estos tests requieren Docker.");
        RootPath = Path.Combine("/tmp", "alquiler-storage-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(RootPath);
        var conexion = Environment.GetEnvironmentVariable("STORAGE_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Falta la conexión al PostgreSQL de pruebas.");
        Db = new PostgreDbContext(new DbContextOptionsBuilder<PostgreDbContext>()
            .UseNpgsql(conexion).Options);
        await Db.Database.MigrateAsync();
        await Db.Vehiculos.ExecuteDeleteAsync();
        await Db.Fotos.ExecuteDeleteAsync();
        await Db.Concesionarios.ExecuteDeleteAsync();
    }

    [TearDown]
    public async Task LimpiarDirectorioDelContenedor() {
        if (Db is not null) await Db.DisposeAsync();
        if (RootPath is not null && Directory.Exists(RootPath)) Directory.Delete(RootPath, true);
    }

    protected string Uploads => Path.Combine(RootPath, "uploads");

    protected static IConfiguration Configuracion(Dictionary<string, string?>? valores = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(valores ?? new Dictionary<string, string?>()).Build();

    protected StorageService CrearServicio(IConfiguration? configuracion = null, ILogger<StorageService>? logger = null) =>
        new(Options.Create(CrearStorageSettings(configuracion)), logger ?? NullLogger<StorageService>.Instance);

    protected FotoService CrearFotoService(
        IConfiguration? configuracion = null,
        IFotoRepositoryRefactor? repository = null,
        ILogger<FotoService>? logger = null) =>
        new(
            new FileValidator(Options.Create(CrearStorageSettings(configuracion))),
            repository ?? new FotoRepository(Db, NullLogger<FotoRepository>.Instance),
            CrearServicio(configuracion),
            logger ?? NullLogger<FotoService>.Instance);

    protected StorageSettings CrearStorageSettings(IConfiguration? configuracion = null) {
        var settings = new StorageSettings {
            CustomRootPath = RootPath,
            UploadPath = "uploads",
            MaxFileSize = 5 * 1024 * 1024,
            AllowedExtensions = [".jpg", ".jpeg", ".png", ".gif"],
            AllowedContentTypes = ["image/jpeg", "image/png", "image/gif"]
        };
        configuracion?.GetSection(StorageSettings.SectionName).Bind(settings);
        if (string.IsNullOrEmpty(settings.CustomRootPath)) settings.CustomRootPath = RootPath;
        if (string.IsNullOrEmpty(settings.UploadPath)) settings.UploadPath = "uploads";
        return settings;
    }

    protected PostgreDbContext CrearContextoDeLectura() =>
        new(new DbContextOptionsBuilder<PostgreDbContext>()
            .UseNpgsql(Db.Database.GetConnectionString()).Options);

    protected WebApplication CrearAplicacion(string? webRoot = null) =>
        WebApplication.CreateBuilder(new WebApplicationOptions {
            ContentRootPath = RootPath, WebRootPath = webRoot,
            EnvironmentName = "Testing", Args = Array.Empty<string>()
        }).Build();

    /// <summary>Ficheros físicos guardados bajo uploads (sin contar .gitkeep).</summary>
    protected string[] FicherosEnUploads() =>
        Directory.Exists(Uploads)
            ? Directory.GetFiles(Uploads, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f) != ".gitkeep").ToArray()
            : [];
}
