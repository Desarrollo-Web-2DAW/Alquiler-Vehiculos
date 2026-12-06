using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Generators;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Vehiculo;
using Microsoft.EntityFrameworkCore;
using PolizaModel = Alquiler_Vehiculos.Models.Poliza.Poliza;

namespace Alquiler_Vehiculos.Data.Context;

/// <summary>
/// Contexto de PostgreSQL del catálogo: vehículos, fotografías, concesionarios, pólizas y partes de taller.
/// Utiliza una base de datos distinta de la del contexto de usuarios.
/// </summary>
/// <param name="options">Opciones de conexión y proveedor de Entity Framework Core.</param>
public class PostgreDbContext (DbContextOptions<PostgreDbContext> options) : DbContext(options) {
    
    /// <summary>Vehículos del catálogo.</summary>
    public DbSet<VehiculoModel> Vehiculos => Set<VehiculoModel>();
    /// <summary>Fotografías identificadas por su nombre.</summary>
    public DbSet<Foto> Fotos => Set<Foto>();
    /// <summary>Concesionarios a los que pertenecen los vehículos.</summary>
    public DbSet<ConcesionarioModel> Concesionarios => Set<ConcesionarioModel>();
    /// <summary>Pólizas del catálogo de seguros.</summary>
    public DbSet<PolizaModel> Polizas => Set<PolizaModel>();
    /// <summary>
    /// Partes de taller (RF-08). Viven junto a los vehículos para que abrir o cerrar un parte
    /// y cambiar el estado del vehículo puedan ir en la misma transacción (RF-05).
    /// </summary>
    public DbSet<ParteTaller> PartesTaller => Set<ParteTaller>();

    /// <summary>Nombre del índice único parcial «un solo parte abierto por vehículo» (RF-08).</summary>
    public const string IndiceParteAbiertoPorVehiculo = "UX_partes_taller_vehiculo_abierto";

    /// <summary>
    /// Configura la generación de identificadores, los campos obligatorios, la precisión
    /// de los precios, los índices y las relaciones con borrado restringido.
    /// </summary>
    /// <param name="modelBuilder">Constructor del modelo de persistencia.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<PolizaModel>(entity => {
            entity.ToTable("poliza");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).ValueGeneratedOnAdd();
            entity.Property(p => p.Nombre).IsRequired().HasMaxLength(100);
            entity.Property(p => p.Descripcion).IsRequired().HasMaxLength(500);
            entity.Property(p => p.IncrementoDiario).HasPrecision(10, 2);
        });

        modelBuilder.Entity<VehiculoModel>(entity => {
            entity.Property(v => v.Id)
                .HasValueGenerator<YouTubeIdValueGenerator>()
                .ValueGeneratedOnAdd();

            entity.HasOne(v => v.Foto)
                .WithOne()
                .HasForeignKey<VehiculoModel>(v => v.FotoFk)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(v => v.Matrícula)
                .HasMaxLength(7)
                .IsRequired();
            
            entity.HasIndex(v => v.Matrícula).IsUnique();
            
            entity.Property(v => v.Marca).IsRequired();
            entity.Property(v => v.Modelo).IsRequired();
            entity.Property(v => v.Acriss).IsRequired();
            entity.Property(v => v.Carroceria).IsRequired();
            entity.Property(v => v.Combustible).IsRequired();
            entity.Property(v => v.Transmision).IsRequired();
            entity.Property(v => v.Estado).IsRequired();
            entity.Property(v => v.Color).IsRequired();
            
            entity.Property(v => v.PrecioBaseDia)
                .HasPrecision(18, 2)
                .IsRequired();
            
            entity.Property(v => v.Plazas).IsRequired();
            entity.Property(v => v.MaleteroLitros).IsRequired();
            entity.Property(v => v.AutonomiaKm).IsRequired();
            entity.Property(v => v.Kilometraje).IsRequired();
            entity.Property(v => v.FechaUltimaRevision).IsRequired();

            entity.HasOne<ConcesionarioModel>()
                .WithMany()
                .HasForeignKey(v => v.ConesionarioFk)
                .OnDelete(DeleteBehavior.Restrict);
            
            entity.Property(v => v.Activo).IsRequired();
            entity.HasIndex(v => v.Marca);
            entity.HasIndex(v => v.Modelo);
            entity.HasIndex(v => v.Carroceria);
            entity.HasIndex(v => v.Estado);
            entity.HasIndex(v => v.Combustible);
        });
        
        modelBuilder.Entity<Foto>(entity => {
            entity.HasKey(f => f.Nombre);
            entity.HasIndex(f => f.Ruta).IsUnique();
            entity.Property(f => f.Nombre).IsRequired();
            entity.Property(f => f.Extension).IsRequired();
            entity.Property(f => f.Tamano).IsRequired();
            entity.Property(f => f.Activo).IsRequired();

        });
        
        modelBuilder.Entity<ConcesionarioModel>(entity => {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).ValueGeneratedOnAdd();
            entity.Property(c => c.Nombre).IsRequired();
            entity.Property(c => c.Ciudad).IsRequired();
            entity.Property(c => c.Telefono).IsRequired();
            entity.HasIndex(v => v.Telefono).IsUnique();
            entity.Property(c => c.Email).IsRequired();
        });

        modelBuilder.Entity<ParteTaller>(entity => {
            entity.ToTable("partes_taller");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).ValueGeneratedNever();
            entity.Property(p => p.Fecha).IsRequired();
            // El trabajador vive en la base de usuarios: se guarda su Id sin clave foránea.
            entity.Property(p => p.QuienLoTramita).IsRequired();
            entity.Property(p => p.Descripcion).IsRequired().HasMaxLength(1000);
            entity.Property(p => p.VehiculoId).IsRequired().HasMaxLength(11);
            entity.Property(p => p.Estado).IsRequired();

            // Mismo contexto que el vehículo: la referencia se garantiza con clave foránea.
            // Restrict conserva el historial de partes aunque el vehículo se dé de baja (es lógica).
            entity.HasOne<VehiculoModel>()
                .WithMany()
                .HasForeignKey(p => p.VehiculoId)
                .OnDelete(DeleteBehavior.Restrict);

            // Historial por vehículo y listado de partes abiertos (CU-08).
            entity.HasIndex(p => p.VehiculoId, "IX_partes_taller_VehiculoId");
            entity.HasIndex(p => p.Estado);

            // RF-08: un solo parte abierto por vehículo, garantizado por la base de datos
            // aunque dos peticiones lleguen a la vez. Abierto se guarda como 0.
            entity.HasIndex(p => p.VehiculoId, IndiceParteAbiertoPorVehiculo)
                .IsUnique()
                .HasFilter($"\"Estado\" = {(int)EstadoParte.Abierto}");
        });
    }
}