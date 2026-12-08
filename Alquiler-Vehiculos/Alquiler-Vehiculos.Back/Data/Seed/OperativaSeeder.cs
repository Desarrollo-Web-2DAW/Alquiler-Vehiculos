using Alquiler_Vehiculos.Data.Context;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Enums.Taller;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Taller;
using Alquiler_Vehiculos.Models.Vehiculo;
using Alquiler_Vehiculos.Services.Pagos;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace Alquiler_Vehiculos.Data.Seed;

/// <summary>
/// Semilla idempotente de operativa diaria (RI-03): partes de taller en estados
/// Abierto/Cerrado y reservas en estados Confirmada/EnCurso/Finalizada con sus líneas,
/// pagos cifrados (RF-22) y eventos analíticos para Cassandra (RF-43).
/// Solo se ejecuta en entorno Development, coherente con el contrato de <see cref="Vehiculo.VehiculoSeeder"/>.
/// </summary>
public static class OperativaSeeder {
    public static async Task SeedAsync(IServiceProvider serviceProvider) {
        using var scope = serviceProvider.CreateScope();
        var usuariosDb = scope.ServiceProvider.GetRequiredService<AppDbContextUsuarios>();
        var catalogoDb = scope.ServiceProvider.GetRequiredService<PostgreDbContext>();
        var tarjetaService = scope.ServiceProvider.GetRequiredService<ITarjetaService>();

        await SeedPartesTallerAsync(usuariosDb, catalogoDb);
        await SeedReservasYEventosAsync(usuariosDb, catalogoDb, tarjetaService);
    }

    private static async Task SeedPartesTallerAsync(
        AppDbContextUsuarios usuariosDb,
        PostgreDbContext catalogoDb) {
        if (await catalogoDb.PartesTaller.AnyAsync()) return;

        var mecanico = await usuariosDb.Trabajadores
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Activo && t.Tipo == TipoTrabajador.Mecanico);
        if (mecanico is null) {
            Log.Warning("OperativaSeeder: omitiendo partes de taller (no hay mecánico activo).");
            return;
        }

        var vehiculos = await catalogoDb.Vehiculos
            .AsNoTracking()
            .Where(v => v.Matrícula == "9012MNP" || v.Matrícula == "2468RST")
            .ToDictionaryAsync(v => v.Matrícula);

        var partes = new List<ParteTaller>();
        var eventosTaller = new List<Evento>();
        var ahora = DateTime.UtcNow;

        if (vehiculos.TryGetValue("9012MNP", out var transitMantenimiento)) {
            var fechaEntrada = ahora.AddDays(-1);
            partes.Add(new ParteTaller {
                Id = Guid.NewGuid(),
                Fecha = fechaEntrada,
                QuienLoTramita = mecanico.Id,
                VehiculoId = transitMantenimiento.Id,
                Descripcion = "Revisión de frenos y sustitución de pastillas delanteras",
                Estado = EstadoParte.Abierto
            });
            eventosTaller.Add(new Evento {
                Id = Guid.NewGuid(),
                VehiculoId = transitMantenimiento.Id,
                Tipo = TipoEvento.EntradaTaller,
                Fecha = fechaEntrada,
                Marca = transitMantenimiento.Marca,
                Modelo = transitMantenimiento.Modelo,
                TipoCategoria = transitMantenimiento.Carroceria.ToString()
            });
        }

        if (vehiculos.TryGetValue("2468RST", out var transitDisponible)) {
            var fechaHistorico = transitDisponible.FechaUltimaRevision;
            partes.Add(new ParteTaller {
                Id = Guid.NewGuid(),
                Fecha = fechaHistorico.AddDays(-1),
                QuienLoTramita = mecanico.Id,
                VehiculoId = transitDisponible.Id,
                Descripcion = "Revisión periódica de 30.000 km completada sin incidencias",
                Estado = EstadoParte.Cerrado
            });
            eventosTaller.Add(new Evento {
                Id = Guid.NewGuid(),
                VehiculoId = transitDisponible.Id,
                Tipo = TipoEvento.SalidaTaller,
                Fecha = fechaHistorico,
                Marca = transitDisponible.Marca,
                Modelo = transitDisponible.Modelo,
                TipoCategoria = transitDisponible.Carroceria.ToString()
            });
        }

        if (partes.Count == 0) return;

        catalogoDb.PartesTaller.AddRange(partes);
        await catalogoDb.SaveChangesAsync();

        usuariosDb.Eventos.AddRange(eventosTaller);
        await usuariosDb.SaveChangesAsync();

        Log.Information("OperativaSeeder: sembrados {Count} partes de taller (Abierto y Cerrado).", partes.Count);
    }

    private static async Task SeedReservasYEventosAsync(
        AppDbContextUsuarios usuariosDb,
        PostgreDbContext catalogoDb,
        ITarjetaService tarjetaService) {
        if (await usuariosDb.Reservas.AnyAsync()) return;

        var cliente = await usuariosDb.Clientes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Activo);
        if (cliente is null) {
            Log.Warning("OperativaSeeder: omitiendo reservas semilla (no hay cliente activo).");
            return;
        }

        var polizaBasica = await catalogoDb.Polizas
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.EsBasica && p.Activo);

        var matriculas = new[] { "2345CDF", "0123NPR", "1357PRS", "1234BCD" };
        var vehiculos = await catalogoDb.Vehiculos
            .AsNoTracking()
            .Where(v => matriculas.Contains(v.Matrícula))
            .ToDictionaryAsync(v => v.Matrícula);

        if (vehiculos.Count == 0) return;

        var ahora = DateTime.UtcNow;
        var baseFecha = new DateTime(ahora.Year, ahora.Month, ahora.Day, 10, 0, 0, DateTimeKind.Utc);
        var numeroCifrado = tarjetaService.CifrarNumero("4242424242424242");
        var reservas = new List<Reserva>();
        var eventos = new List<Evento>();

        // 1. 2345CDF (Megane Reservado) → reserva Confirmada futura (+90 días)
        if (vehiculos.TryGetValue("2345CDF", out var meganeReservado)) {
            var (res, evs) = CrearReservaSemilla(
                "RES-SEED-0001", cliente.Id, meganeReservado, polizaBasica?.Id, polizaBasica?.Nombre ?? "Básica",
                baseFecha.AddDays(90), baseFecha.AddDays(93), EstadoReserva.Confirmada,
                numeroCifrado, ahora.AddDays(-2));
            reservas.Add(res);
            eventos.AddRange(evs);
        }

        // 2. 0123NPR (Megane EnAlquiler) → reserva EnCurso actual (ayer a +4 días)
        if (vehiculos.TryGetValue("0123NPR", out var meganeAlquiler)) {
            var (res, evs) = CrearReservaSemilla(
                "RES-SEED-0002", cliente.Id, meganeAlquiler, polizaBasica?.Id, polizaBasica?.Nombre ?? "Básica",
                baseFecha.AddDays(-1), baseFecha.AddDays(4), EstadoReserva.EnCurso,
                numeroCifrado, ahora.AddDays(-5));
            reservas.Add(res);
            eventos.AddRange(evs);
        }

        // 3. 1357PRS (Corolla Reservado) → reserva Confirmada futura (+95 días)
        if (vehiculos.TryGetValue("1357PRS", out var corollaReservado)) {
            var (res, evs) = CrearReservaSemilla(
                "RES-SEED-0003", cliente.Id, corollaReservado, polizaBasica?.Id, polizaBasica?.Nombre ?? "Básica",
                baseFecha.AddDays(95), baseFecha.AddDays(98), EstadoReserva.Confirmada,
                numeroCifrado, ahora.AddDays(-1));
            reservas.Add(res);
            eventos.AddRange(evs);
        }

        // 4. 1234BCD (Corolla Disponible) → reserva Finalizada histórica (-10 a -7 días)
        if (vehiculos.TryGetValue("1234BCD", out var corollaFinalizada)) {
            var (res, evs) = CrearReservaSemilla(
                "RES-SEED-0004", cliente.Id, corollaFinalizada, polizaBasica?.Id, polizaBasica?.Nombre ?? "Básica",
                baseFecha.AddDays(-10), baseFecha.AddDays(-7), EstadoReserva.Finalizada,
                numeroCifrado, ahora.AddDays(-14));
            reservas.Add(res);
            eventos.AddRange(evs);
        }

        if (reservas.Count == 0) return;

        usuariosDb.Reservas.AddRange(reservas);
        usuariosDb.Eventos.AddRange(eventos);
        await usuariosDb.SaveChangesAsync();

        Log.Information("OperativaSeeder: sembradas {Reservas} reservas con pagos y {Eventos} eventos analíticos.",
            reservas.Count, eventos.Count);
    }

    private static (Reserva Reserva, List<Evento> Eventos) CrearReservaSemilla(
        string codigo,
        Guid clienteId,
        VehiculoModel vehiculo,
        Guid? polizaId,
        string nombrePoliza,
        DateTime inicio,
        DateTime fin,
        EstadoReserva estadoFinal,
        string numeroTarjetaCifrado,
        DateTime fechaCreacion) {
        var dias = Math.Max(1, (fin.Date - inicio.Date).Days);
        var total = Math.Round(dias * vehiculo.PrecioBaseDia, 2, MidpointRounding.AwayFromZero);
        var reservaId = Guid.NewGuid();

        var reserva = new Reserva {
            Id = reservaId,
            Codigo = codigo,
            ClienteId = clienteId,
            VehiculoId = vehiculo.Id,
            FechaRecogida = inicio,
            FechaDevolucion = fin,
            FechaDevolucionReal = estadoFinal == EstadoReserva.Finalizada ? fin : null,
            Estado = estadoFinal,
            PrecioBaseDiaCongelado = vehiculo.PrecioBaseDia,
            NombrePolizaCongelada = nombrePoliza,
            IncrementoPolizaDiaCongelado = 0m,
            PrecioTotal = total,
            Observaciones = "Reserva semilla inicial (RI-03)",
            CreatedAt = fechaCreacion,
            UpdatedAt = fechaCreacion
        };

        reserva.Lineas.Add(new LineaReserva {
            ReservaId = reservaId,
            Tipo = TipoLineaReserva.Vehiculo,
            Concepto = $"{vehiculo.Marca} {vehiculo.Modelo} ({vehiculo.Matrícula})",
            Cantidad = dias,
            PrecioUnitario = vehiculo.PrecioBaseDia,
            Subtotal = total
        });

        reserva.Lineas.Add(new LineaReserva {
            ReservaId = reservaId,
            Tipo = TipoLineaReserva.Poliza,
            Concepto = $"Póliza {nombrePoliza}",
            Cantidad = dias,
            PrecioUnitario = 0m,
            Subtotal = 0m,
            PolizaId = polizaId
        });

        reserva.Pagos.Add(new Pago {
            Id = Guid.NewGuid(),
            ReservaId = reservaId,
            Importe = total,
            Estado = EstadoPago.Aprobado,
            Fecha = fechaCreacion.AddMinutes(5),
            MarcaTarjeta = "Visa",
            UltimosCuatroDigitos = "4242",
            NumeroTarjeta = numeroTarjetaCifrado,
            ReferenciaPasarela = $"SEED-{codigo}"
        });

        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reservaId,
            EstadoAnterior = null,
            EstadoNuevo = EstadoReserva.Pendiente,
            Motivo = "Alta inicial (semilla RI-03)",
            FechaCambio = fechaCreacion
        });

        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reservaId,
            EstadoAnterior = EstadoReserva.Pendiente,
            EstadoNuevo = EstadoReserva.Confirmada,
            Motivo = $"Pago aprobado (SEED-{codigo})",
            FechaCambio = fechaCreacion.AddMinutes(5)
        });

        var categoria = vehiculo.Carroceria.ToString();
        var eventos = new List<Evento> {
            CrearEvento(reservaId, vehiculo, categoria, polizaId, nombrePoliza, TipoEvento.ReservaCreada, fechaCreacion, total),
            CrearEvento(reservaId, vehiculo, categoria, polizaId, nombrePoliza, TipoEvento.PagoAprobado, fechaCreacion.AddMinutes(5), total),
            CrearEvento(reservaId, vehiculo, categoria, polizaId, nombrePoliza, TipoEvento.ReservaConfirmada, fechaCreacion.AddMinutes(5), total)
        };

        if (estadoFinal is EstadoReserva.EnCurso or EstadoReserva.Finalizada) {
            reserva.HistorialEstados.Add(new CambioEstadoReserva {
                ReservaId = reservaId,
                EstadoAnterior = EstadoReserva.Confirmada,
                EstadoNuevo = EstadoReserva.EnCurso,
                Motivo = "Recogida del vehículo en oficina",
                FechaCambio = inicio
            });
            eventos.Add(CrearEvento(reservaId, vehiculo, categoria, polizaId, nombrePoliza, TipoEvento.Recogida, inicio, total));
        }

        if (estadoFinal == EstadoReserva.Finalizada) {
            reserva.HistorialEstados.Add(new CambioEstadoReserva {
                ReservaId = reservaId,
                EstadoAnterior = EstadoReserva.EnCurso,
                EstadoNuevo = EstadoReserva.Finalizada,
                Motivo = "Devolución en plazo",
                FechaCambio = fin
            });
            eventos.Add(CrearEvento(reservaId, vehiculo, categoria, polizaId, nombrePoliza, TipoEvento.Devolucion, fin, total));
        }

        return (reserva, eventos);
    }

    private static Evento CrearEvento(
        Guid reservaId,
        VehiculoModel vehiculo,
        string categoria,
        Guid? polizaId,
        string nombrePoliza,
        TipoEvento tipo,
        DateTime fecha,
        decimal importe) {
        return new Evento {
            Id = Guid.NewGuid(),
            ReservaId = reservaId,
            VehiculoId = vehiculo.Id,
            Tipo = tipo,
            Fecha = fecha,
            Importe = importe,
            Marca = vehiculo.Marca,
            Modelo = vehiculo.Modelo,
            TipoCategoria = categoria,
            PolizaId = polizaId,
            NombrePoliza = nombrePoliza
        };
    }
}
