using Alquiler_Vehiculos.Cache;
using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Enums.Analytics;
using Alquiler_Vehiculos.Enums.Usuarios;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Pagos;
using Alquiler_Vehiculos.Errors.Reservas;
using Alquiler_Vehiculos.Errors.Usuarios;
using Alquiler_Vehiculos.Mappers.Reservas;
using Alquiler_Vehiculos.Models.Analytics;
using Alquiler_Vehiculos.Models.Email;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Realtime;
using Alquiler_Vehiculos.Repositories.Clientes;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Repositories.Trabajadores;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Pagos;
using Alquiler_Vehiculos.Validators.Reservas;
using CSharpFunctionalExtensions;
using Microsoft.AspNetCore.SignalR;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
///     Servicio principal de reservas (RF-25 a RF-33, RF-37, RNF-01, RNF-02).
///     Implementa el enfoque mixto de concurrencia (apuntes 15.3.3): lectura sin bloqueo,
///     reintento por categoría, caché Redis con invalidación por etiquetas, SignalR en tiempo real y garantía en
///     PostgreSQL (23P01 / 40P01 / xmin).
/// </summary>
public class ReservaService(
    IReservaRepository reservaRepository,
    IPagoRepository pagoRepository,
    IClienteRepository clienteRepository,
    IOficinaService oficinaService,
    ICatalogoReservaProvider catalogoProvider,
    IPasarelaPagoService pasarelaService,
    IEmailNotifier emailNotifier,
    ILogger<ReservaService> logger,
    ICacheService? cacheService = null,
    TimeProvider? timeProvider = null,
    IHubContext<NotificacionesHub>? hubContext = null,
    ITarjetaService? tarjetaService = null,
    ITrabajadorRepository? trabajadorRepository = null
) : IReservaService {
    private const string TagDisponibilidad = "disponibilidad";
    private const int MaxReintentosReembolso = 3;
    private readonly FechasReservaValidator _fechasValidator = new(timeProvider);
    private readonly TimeProvider _reloj = timeProvider ?? TimeProvider.System;

    public async Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindAllAsync() {
        var reservas = await reservaRepository.FindAllAsync();
        return Result.Success<IReadOnlyList<ReservaResponseDto>, DomainError>(
            reservas.Select(r => r.ToDto()).ToList());
    }

    public async Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindByClienteIdAsync(Guid clienteId) {
        var reservas = await reservaRepository.FindByClienteIdAsync(clienteId);
        return Result.Success<IReadOnlyList<ReservaResponseDto>, DomainError>(
            reservas.Select(r => r.ToDto()).ToList());
    }

    public async Task<Result<ReservaResponseDto, DomainError>> FindByIdAsync(Guid id) {
        var reserva = await reservaRepository.FindByIdAsync(id);
        return reserva is null
            ? Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id))
            : Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto());
    }

    public async Task<Result<ReservaResponseDto, DomainError>> FindByCodigoAsync(string codigo) {
        var reserva = await reservaRepository.FindByCodigoAsync(codigo);
        return reserva is null
            ? Result.Failure<ReservaResponseDto, DomainError>(
                new NotFoundError("RESERVA_NO_ENCONTRADA", $"No existe ninguna reserva con código '{codigo}'"))
            : Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto());
    }

    public async Task<Result<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>> GetDisponibilidadAsync(
        DateTime fechaRecogida,
        DateTime fechaDevolucion,
        string? categoria = null,
        bool esAdmin = false) {
        var validacion = await ValidarFechasYHorarioAsync(fechaRecogida, fechaDevolucion);
        if (validacion.IsFailure)
            return Result.Failure<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>(validacion.Error);

        var cacheKey =
            $"disponibilidad:cat:{categoria?.Trim().ToUpperInvariant() ?? "ALL"}:{fechaRecogida:yyyyMMddHHmm}:{fechaDevolucion:yyyyMMddHHmm}:{esAdmin}";
        var cacheado = await IntentarLeerCacheAsync<List<DisponibilidadCategoriaDto>>(cacheKey);
        if (cacheado is not null)
            return Result.Success<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>(cacheado);

        var dias = FechasReservaValidator.CalcularDias(fechaRecogida, fechaDevolucion);
        var flota = await catalogoProvider.FindVehiculosActivosAsync(categoria);
        var ocupados = await reservaRepository.FindVehiculosOcupadosAsync(fechaRecogida, fechaDevolucion);

        var resultado = flota
            .GroupBy(v => v.Categoria)
            .Select(grupo => {
                var libres = grupo
                    .Where(v => !ocupados.Contains(v.Id) && v.Estado is not ("Mantenimiento" or "Retirado"))
                    .ToList();
                var tarifaMin = libres.Count > 0 ? libres.Min(v => v.PrecioBaseDia) : 0m;
                return new DisponibilidadCategoriaDto(
                    grupo.Key,
                    libres.Count,
                    tarifaMin,
                    Math.Round(tarifaMin * dias, 2, MidpointRounding.AwayFromZero));
            })
            // RF-06 / RF-26: al cliente no se le ofrecen categorías sin unidades libres; el admin sí las ve
            .Where(d => esAdmin || d.UnidadesLibres > 0)
            .OrderBy(d => d.TarifaMinimaDia)
            .ToList();

        await IntentarGuardarCacheAsync(cacheKey, resultado);
        return Result.Success<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>(resultado);
    }

    public async Task<Result<DisponibilidadVehiculoDto, DomainError>> GetDisponibilidadPorMatriculaAsync(
        string matricula,
        DateTime fechaRecogida,
        DateTime fechaDevolucion) {
        if (string.IsNullOrWhiteSpace(matricula))
            return Result.Failure<DisponibilidadVehiculoDto, DomainError>(
                ValidationError.Create("La matrícula es obligatoria"));

        var validacion = await ValidarFechasYHorarioAsync(fechaRecogida, fechaDevolucion);
        if (validacion.IsFailure) return Result.Failure<DisponibilidadVehiculoDto, DomainError>(validacion.Error);

        var matNorm = matricula.Trim().ToUpperInvariant();
        var cacheKey = $"disponibilidad:mat:{matNorm}:{fechaRecogida:yyyyMMddHHmm}:{fechaDevolucion:yyyyMMddHHmm}";
        var cacheado = await IntentarLeerCacheAsync<DisponibilidadVehiculoDto>(cacheKey);
        if (cacheado is not null) return Result.Success<DisponibilidadVehiculoDto, DomainError>(cacheado);

        var vehiculo = await catalogoProvider.FindVehiculoByMatriculaAsync(matNorm);
        if (vehiculo is null)
            return Result.Failure<DisponibilidadVehiculoDto, DomainError>(
                new NotFoundError("VEHICULO_NO_ENCONTRADO",
                    $"No existe ningún vehículo activo con matrícula '{matNorm}'"));

        var dias = FechasReservaValidator.CalcularDias(fechaRecogida, fechaDevolucion);
        var precioEstimado = Math.Round(vehiculo.PrecioBaseDia * dias, 2, MidpointRounding.AwayFromZero);

        bool disponible;
        string? motivo = null;

        if (vehiculo.Estado is "Mantenimiento" or "Retirado") {
            disponible = false;
            motivo = $"El vehículo no está disponible (estado actual: '{vehiculo.Estado}')";
        }
        else {
            disponible = await reservaRepository.EstaVehiculoLibreAsync(vehiculo.Id, fechaRecogida, fechaDevolucion);
            if (!disponible) motivo = "El vehículo ya tiene una reserva activa en ese rango de fechas";
        }

        var dto = new DisponibilidadVehiculoDto(
            vehiculo.Id,
            vehiculo.Matricula,
            vehiculo.Descripcion,
            vehiculo.Categoria,
            disponible,
            vehiculo.PrecioBaseDia,
            precioEstimado,
            motivo);

        await IntentarGuardarCacheAsync(cacheKey, dto);
        return Result.Success<DisponibilidadVehiculoDto, DomainError>(dto);
    }

    public async Task<Result<ReservaResponseDto, DomainError>> CreateAsync(
        CreateReservaDto dto,
        Guid? trabajadorId = null,
        Guid? usuarioId = null) {
        // 1. Fechas (RF-19, CU-25) y horario de oficina (RF-11, CU-22)
        var validacionFechas = await ValidarFechasYHorarioAsync(dto.FechaRecogida, dto.FechaDevolucion);
        if (validacionFechas.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacionFechas.Error);

        // 2. Cliente activo (RF-13)
        var cliente = await clienteRepository.GetByIdAsync(dto.ClienteId);
        if (cliente is null || !cliente.Activo)
            return Result.Failure<ReservaResponseDto, DomainError>(
                NotFoundError.FromId(dto.ClienteId, "Cliente", "CLIENTE_NO_ENCONTRADO"));

        // 3. Póliza (básica 0 € por defecto) y extras (RF-23, RF-24)
        var poliza = await catalogoProvider.FindPolizaAsync(dto.PolizaId);
        if (poliza is null)
            return Result.Failure<ReservaResponseDto, DomainError>(ValidationError.WithFieldErrors(
                new Dictionary<string, string[]> {
                    [nameof(dto.PolizaId)] = [
                        dto.PolizaId.HasValue
                            ? "La póliza seleccionada no existe o no está disponible."
                            : "No hay una póliza básica activa con incremento diario cero."
                    ]
                }));

        var extrasSolicitados = dto.Extras?.Where(e => e.Cantidad > 0).ToList() ?? [];
        var extras = extrasSolicitados.Count > 0
            ? await catalogoProvider.FindExtrasAsync(extrasSolicitados.Select(e => (e.ExtraId, e.Cantidad)))
            : [];
        if (extras.Count < extrasSolicitados.Count) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new NotFoundError("EXTRA_NO_ENCONTRADO", "Alguno de los extras solicitados no existe o no está activo"));
        }
        var extraIds = extrasSolicitados.Select(e => (Guid?)e.ExtraId).ToList();

        // 4. Candidatos: vehículo concreto (Id o Matrícula) o categoría (RF-27)
        var candidatos = await ResolverCandidatosAsync(dto);
        if (candidatos.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(candidatos.Error);

        // Fase 1 del enfoque mixto (15.3.3): filtrar ocupados sin bloqueo
        var ocupados = await reservaRepository.FindVehiculosOcupadosAsync(dto.FechaRecogida, dto.FechaDevolucion);
        var libres = candidatos.Value
            .Where(v => !ocupados.Contains(v.Id) && v.Estado is not ("Mantenimiento" or "Retirado"))
            .ToList();

        if (libres.Count == 0)
            return Result.Failure<ReservaResponseDto, DomainError>(
                await ConstruirErrorSinDisponibilidadAsync(candidatos.Value[0].Categoria, dto.FechaRecogida,
                    dto.FechaDevolucion));

        // Fase 2 y 3: insertar bajo EXCLUDE USING gist; en categoría reintenta con los siguientes libres (RF-30)
        var esPorCategoria = string.IsNullOrWhiteSpace(dto.VehiculoId) && string.IsNullOrWhiteSpace(dto.Matricula);
        var intentos = esPorCategoria ? libres.Take(3) : libres.Take(1);

        foreach (var vehiculo in intentos) {
            var presupuesto = ReservaPrecioCalculator.Calcular(
                cliente.FechaNacimiento,
                dto.FechaRecogida,
                dto.FechaDevolucion,
                $"{vehiculo.Descripcion} ({vehiculo.Matricula})",
                vehiculo.PrecioBaseDia,
                poliza.Nombre,
                poliza.IncrementoDiario,
                extras);

            if (presupuesto.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(presupuesto.Error);

            var ahora = _reloj.GetUtcNow().UtcDateTime;
            var reserva = new Reserva {
                Id = Guid.NewGuid(),
                Codigo = GenerarCodigo(ahora),
                ClienteId = cliente.Id,
                VehiculoId = vehiculo.Id,
                TrabajadorId = trabajadorId,
                FechaRecogida = dto.FechaRecogida,
                FechaDevolucion = dto.FechaDevolucion,
                ExpiraEn = ahora.AddMinutes(ReservasConstantes.MinutosCaducidadPendiente),
                Estado = EstadoReserva.Pendiente,
                PrecioBaseDiaCongelado = vehiculo.PrecioBaseDia,
                NombrePolizaCongelada = poliza.Nombre,
                IncrementoPolizaDiaCongelado = poliza.IncrementoDiario,
                PrecioTotal = presupuesto.Value.PrecioTotal,
                Observaciones = dto.Observaciones,
                CreatedAt = ahora,
                UpdatedAt = ahora,
                HistorialEstados = [
                    new CambioEstadoReserva {
                        EstadoAnterior = null,
                        EstadoNuevo = EstadoReserva.Pendiente,
                        RealizadoPorUsuarioId = usuarioId,
                        Motivo = "Alta de reserva",
                        FechaCambio = ahora
                    }
                ]
            };
            ReemplazarLineas(reserva, presupuesto.Value.Lineas, poliza.Id, extraIds);

            // RF-43: registrar la creación de la reserva para su posterior exportación.
            var evento = new Evento {
                Id = Guid.NewGuid(),
                ReservaId = reserva.Id,
                VehiculoId = vehiculo.Id,
                Tipo = TipoEvento.ReservaCreada,
                Fecha = ahora,
                Importe = reserva.PrecioTotal,
                Marca = vehiculo.Marca,
                Modelo = vehiculo.Modelo,
                TipoCategoria = vehiculo.Categoria,
                PolizaId = poliza.Id,
                NombrePoliza = poliza.Nombre
            };

            // Reserva y evento se guardan juntos en PostgreSQL.
            var resultado = await reservaRepository.SaveWithEventAsync(reserva, evento);
            if (resultado == ResultadoGuardadoReserva.Ok) {
                await SincronizarEstadoVehiculoAsync(vehiculo.Id, EstadoReserva.Pendiente, vehiculo.Estado, reserva.Id);
                await InvalidarCacheDisponibilidadAsync();
                reserva.Cliente = cliente;
                await NotificarAltaAsync(reserva, vehiculo, dto.CategoriaSolicitada ?? vehiculo.Categoria);
                await EnviarNotificacionSignalRAsync(NotificacionEventos.ReservaCreada, new {
                    reservaId = reserva.Id,
                    codigo = reserva.Codigo,
                    vehiculoId = reserva.VehiculoId,
                    matricula = vehiculo.Matricula,
                    estado = reserva.Estado.ToString(),
                    fechaRecogida = reserva.FechaRecogida,
                    fechaDevolucion = reserva.FechaDevolucion,
                    fecha = _reloj.GetUtcNow().UtcDateTime
                });

                logger.LogInformation("Reserva {Codigo} creada para vehículo {VehiculoId}", reserva.Codigo,
                    reserva.VehiculoId);
                return Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto());
            }

            if (!esPorCategoria)
                return Result.Failure<ReservaResponseDto, DomainError>(
                    await ConstruirErrorSinDisponibilidadAsync(vehiculo.Categoria, dto.FechaRecogida,
                        dto.FechaDevolucion));
        }

        return Result.Failure<ReservaResponseDto, DomainError>(
            await ConstruirErrorSinDisponibilidadAsync(libres[0].Categoria, dto.FechaRecogida, dto.FechaDevolucion));
    }

    public async Task<Result<ReservaResponseDto, DomainError>> UpdateFechasAsync(
        Guid id,
        UpdateReservaDto dto,
        Guid? usuarioId = null) {
        var validacionFechas = await ValidarFechasYHorarioAsync(dto.FechaRecogida, dto.FechaDevolucion);
        if (validacionFechas.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacionFechas.Error);

        var reserva = await reservaRepository.FindByIdAsync(id, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        // CU-21: solo modificable en Pendiente o Confirmada
        var modificable = ReservaEstadoServices.ValidarModificable(reserva.Estado);
        if (modificable.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(modificable.Error);

        // Fase 1: comprobación rápida excluyendo esta misma reserva (CU-14)
        var libre = await reservaRepository.EstaVehiculoLibreAsync(
            reserva.VehiculoId, dto.FechaRecogida, dto.FechaDevolucion, reserva.Id);
        if (!libre)
            return Result.Failure<ReservaResponseDto, DomainError>(
                ReservaError.VehiculoNoDisponible("El vehículo no está libre para las nuevas fechas solicitadas"));

        // Recalcular conservando tarifa diaria, póliza y extras congelados (RF-25, CU-14)
        var totalAnterior = reserva.PrecioTotal;
        var diasAnteriores = Math.Max(1,
            FechasReservaValidator.CalcularDias(reserva.FechaRecogida, reserva.FechaDevolucion));
        var (extrasExistentes, extraIdsExistentes, polizaIdExistente) =
            ExtraerLineasConservables(reserva, diasAnteriores);

        var conceptoVehiculo = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Vehiculo)?.Concepto
                               ?? reserva.VehiculoId;
        var presupuesto = ReservaPrecioCalculator.Calcular(
            reserva.Cliente.FechaNacimiento,
            dto.FechaRecogida,
            dto.FechaDevolucion,
            conceptoVehiculo,
            reserva.PrecioBaseDiaCongelado,
            reserva.NombrePolizaCongelada,
            reserva.IncrementoPolizaDiaCongelado,
            extrasExistentes);

        if (presupuesto.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(presupuesto.Error);

        // CU-14: si ya estaba Confirmada (pagada), gestionamos la diferencia económica
        var diferencia = Math.Round(presupuesto.Value.PrecioTotal - totalAnterior, 2, MidpointRounding.AwayFromZero);
        var eventosModificacion = new List<Evento>();
        Pago? pagoModificado = null;
        var importeReembolsadoModificacion = 0m;

        if (reserva.Estado == EstadoReserva.Confirmada && diferencia != 0m) {
            var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, true);
            if (pagoAprobado is not null && diferencia < 0m) {
                var importeDevolver = Math.Abs(diferencia);
                var reembolso = await pasarelaService.ReembolsarAsync(pagoAprobado.ReferenciaPasarela, importeDevolver);
                if (!reembolso.Aprobado) {
                    logger.LogError("Error al reembolsar diferencia de {Importe} EUR en reserva {ReservaId}: {Motivo}",
                        importeDevolver, reserva.Id, reembolso.MotivoError);
                    return Result.Failure<ReservaResponseDto, DomainError>(
                        PagoError.PagoRechazado(reembolso.MotivoError ??
                                                "No se pudo reembolsar la diferencia en la pasarela"));
                }

                pagoAprobado.ImporteReembolsado = Math.Round(
                    (pagoAprobado.ImporteReembolsado ?? 0m) + importeDevolver, 2, MidpointRounding.AwayFromZero);
                pagoModificado = pagoAprobado;
                importeReembolsadoModificacion = importeDevolver;

                // RF-43: registrar el reembolso confirmado por la pasarela.
                var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);

                eventosModificacion.Add(new Evento {
                    Id = Guid.NewGuid(),
                    ReservaId = reserva.Id,
                    VehiculoId = reserva.VehiculoId,
                    Tipo = TipoEvento.Reembolso,
                    Fecha = _reloj.GetUtcNow().UtcDateTime,
                    Importe = importeDevolver,
                    Marca = vehiculo?.Marca ?? string.Empty,
                    Modelo = vehiculo?.Modelo ?? string.Empty,
                    TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                    PolizaId = polizaIdExistente,
                    NombrePoliza = reserva.NombrePolizaCongelada
                });
            }
            else if (pagoAprobado is not null && diferencia > 0m) {
                if (tarjetaService is not null && !string.IsNullOrWhiteSpace(pagoAprobado.NumeroTarjeta)) {
                    var numeroTarjeta = tarjetaService.DescifrarNumero(pagoAprobado.NumeroTarjeta);
                    var cobroExtra = await pasarelaService.CobrarAsync(numeroTarjeta, diferencia, reserva.Divisa);
                    if (!cobroExtra.Aprobado) {
                        logger.LogWarning(
                            "Cobro de suplemento ({Diferencia} {Divisa}) rechazado en reserva {Codigo}: {Motivo}",
                            diferencia, reserva.Divisa, reserva.Codigo, cobroExtra.MotivoRechazo);
                        return Result.Failure<ReservaResponseDto, DomainError>(
                            PagoError.PagoRechazado(cobroExtra.MotivoRechazo ??
                                                    "La pasarela rechazó el cobro del suplemento por ampliación de fechas"));
                    }

                    pagoAprobado.Importe = Math.Round(pagoAprobado.Importe + diferencia, 2, MidpointRounding.AwayFromZero);
                    var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);
                    eventosModificacion.Add(new Evento {
                        Id = Guid.NewGuid(),
                        ReservaId = reserva.Id,
                        VehiculoId = reserva.VehiculoId,
                        Tipo = TipoEvento.PagoAprobado,
                        Fecha = _reloj.GetUtcNow().UtcDateTime,
                        Importe = diferencia,
                        Marca = vehiculo?.Marca ?? string.Empty,
                        Modelo = vehiculo?.Modelo ?? string.Empty,
                        TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                        PolizaId = polizaIdExistente,
                        NombrePoliza = reserva.NombrePolizaCongelada
                    });
                    logger.LogInformation(
                        "Suplemento por ampliación cobrado ({Diferencia} {Divisa}) en reserva {Codigo} ({Ref})",
                        diferencia, reserva.Divisa, reserva.Codigo, cobroExtra.ReferenciaPasarela);
                }
                else {
                    var nota = $"Suplemento por ampliación de fechas: +{diferencia:F2} {reserva.Divisa}";
                    reserva.Observaciones = string.IsNullOrWhiteSpace(reserva.Observaciones)
                        ? nota
                        : $"{reserva.Observaciones} | {nota}";
                    logger.LogInformation("Reserva {Codigo} ampliada: suplemento pendiente de {Diferencia} {Divisa}",
                        reserva.Codigo, diferencia, reserva.Divisa);
                }
            }
        }

        var ahoraMod = _reloj.GetUtcNow().UtcDateTime;
        reserva.FechaRecogida = dto.FechaRecogida;
        reserva.FechaDevolucion = dto.FechaDevolucion;
        reserva.PrecioTotal = presupuesto.Value.PrecioTotal;
        ReemplazarLineas(reserva, presupuesto.Value.Lineas, polizaIdExistente, extraIdsExistentes);
        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reserva.Id,
            EstadoAnterior = reserva.Estado,
            EstadoNuevo = reserva.Estado,
            RealizadoPorUsuarioId = usuarioId,
            Motivo = $"Modificación de fechas ({dto.FechaRecogida:yyyy-MM-dd} a {dto.FechaDevolucion:yyyy-MM-dd})",
            FechaCambio = ahoraMod
        });

        ResultadoGuardadoReserva guardado;

        if (eventosModificacion.Count > 0)
            guardado = await reservaRepository.UpdateWithEventsAsync(reserva, eventosModificacion);
        else
            guardado = await reservaRepository.UpdateAsync(reserva);

        if (guardado == ResultadoGuardadoReserva.ConflictoSolape)
            return Result.Failure<ReservaResponseDto, DomainError>(
                ReservaError.VehiculoNoDisponible("Conflicto de disponibilidad al modificar las fechas"));
        if (guardado == ResultadoGuardadoReserva.ConflictoVersion)
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("CONFLICTO_CONCURRENCIA", "La reserva fue modificada simultáneamente; reinténtelo"));

        if (pagoModificado is not null && importeReembolsadoModificacion > 0m) {
            await NotificarReembolsoAsync(
                reserva,
                pagoModificado,
                TipoReembolso.AnulacionReserva,
                0m,
                importeReembolsadoModificacion,
                $"Reembolso:{reserva.Codigo}:mod-{ahoraMod:yyyyMMddHHmmss}");
        }

        await InvalidarCacheDisponibilidadAsync();
        return Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto());
    }

    public async Task<Result<ReservaResponseDto, DomainError>> RecogerAsync(Guid id, Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.EnCurso);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        var (res, vehiculo) = await AplicarYGuardarTransicionAsync(
            reserva, EstadoReserva.EnCurso, "Recogida del vehículo en oficina", usuarioId);
        if (res.IsFailure) return res;

        await NotificarRecogidaAsync(reserva, vehiculo);
        return res;
    }

    public async Task<Result<ReservaResponseDto, DomainError>> DevolverAsync(
        Guid id,
        DevolverReservaDto? dto = null,
        Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Finalizada);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        var fechaReal = dto?.FechaDevolucionReal ?? _reloj.GetUtcNow().UtcDateTime;
        var diasRetraso = Math.Max(0, (fechaReal.Date - reserva.FechaDevolucion.Date).Days);

        // CU-24: +1 día en la línea de vehículo por cada día de retraso al precio congelado, conservando extras y póliza
        if (diasRetraso > 0) {
            var diasBase = Math.Max(1,
                FechasReservaValidator.CalcularDias(reserva.FechaRecogida, reserva.FechaDevolucion));
            var (extrasExistentes, extraIdsExistentes, polizaIdExistente) =
                ExtraerLineasConservables(reserva, diasBase);
            var conceptoVehiculo = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Vehiculo)?.Concepto
                                   ?? reserva.VehiculoId;

            var presupuesto = ReservaPrecioCalculator.Calcular(
                reserva.Cliente.FechaNacimiento,
                reserva.FechaRecogida,
                reserva.FechaDevolucion,
                conceptoVehiculo,
                reserva.PrecioBaseDiaCongelado,
                reserva.NombrePolizaCongelada,
                reserva.IncrementoPolizaDiaCongelado,
                extrasExistentes,
                diasRetraso);

            if (presupuesto.IsSuccess) {
                reserva.PrecioTotal = presupuesto.Value.PrecioTotal;
                ReemplazarLineas(reserva, presupuesto.Value.Lineas, polizaIdExistente, extraIdsExistentes);
            }
        }

        reserva.FechaDevolucionReal = fechaReal;
        if (!string.IsNullOrWhiteSpace(dto?.Observaciones)) reserva.Observaciones = dto.Observaciones;

        var (res, vehiculo) = await AplicarYGuardarTransicionAsync(
            reserva,
            EstadoReserva.Finalizada,
            diasRetraso > 0 ? $"Devolución con {diasRetraso} día(s) de retraso" : "Devolución en plazo",
            usuarioId);
        if (res.IsFailure) return res;

        await NotificarDevolucionAsync(reserva, vehiculo, diasRetraso);

        // CU-24: si hubo retraso, avisamos en tiempo real y por correo al siguiente cliente afectado si existe
        if (diasRetraso > 0) {
            var siguientes = await reservaRepository.FindReservasVivasPorVehiculoAsync(reserva.VehiculoId);
            var siguienteReserva = siguientes?.FirstOrDefault(r => r.Id != reserva.Id);

            await EnviarNotificacionSignalRAsync(NotificacionEventos.EstadoReservaCambiado, new {
                reservaId = reserva.Id,
                codigo = reserva.Codigo,
                vehiculoId = reserva.VehiculoId,
                estadoAnterior = EstadoReserva.EnCurso.ToString(),
                estadoNuevo = EstadoReserva.Finalizada.ToString(),
                motivo = $"Devolución tardía ({diasRetraso} día(s) de retraso)",
                diasRetraso,
                siguienteReservaId = siguienteReserva?.Id,
                fecha = fechaReal
            });

            if (siguienteReserva is not null)
                await NotificarDevolucionTardiaAsync(siguienteReserva, vehiculo, diasRetraso, fechaReal);
        }

        return res;
    }

    public async Task<Result<ReservaResponseDto, DomainError>> CancelarAsync(
        Guid id,
        CancelarReservaDto? dto = null,
        Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Cancelada);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        reserva.MotivoCancelacion = dto?.Motivo ?? "Cancelación solicitada";

        // CU-09: devolver únicamente el importe pendiente. Si la pasarela falla, reintenta y, si se agotan,
        // la reserva pasa a Cancelada pero el pago sigue Aprobado con constancia del fallo para el Responsable (RF-46).
        var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, true);
        var importeReembolso = 0m;
        var reembolsoCompletado = false;

        if (pagoAprobado is not null) {
            importeReembolso = ObtenerImportePendienteReembolso(pagoAprobado);

            if (importeReembolso > 0m) {
                ResultadoReembolsoPasarelaDto? resultadoReembolso = null;
                for (var intento = 1; intento <= MaxReintentosReembolso; intento++) {
                    resultadoReembolso = await pasarelaService.ReembolsarAsync(
                        pagoAprobado.ReferenciaPasarela, importeReembolso);
                    if (resultadoReembolso.Aprobado) {
                        reembolsoCompletado = true;
                        break;
                    }

                    logger.LogWarning(
                        "Intento {Intento}/{Max} de reembolso fallido en reserva {ReservaId}: {Motivo}",
                        intento, MaxReintentosReembolso, reserva.Id, resultadoReembolso.MotivoError);
                }

                if (reembolsoCompletado) {
                    pagoAprobado.ImporteReembolsado = Math.Round(
                        (pagoAprobado.ImporteReembolsado ?? 0m) + importeReembolso,
                        2,
                        MidpointRounding.AwayFromZero);
                    pagoAprobado.Estado = EstadoPago.Reembolsado;
                    pagoAprobado.MotivoRechazo = null;
                }
                else {
                    var motivoFallo = resultadoReembolso?.MotivoError ?? "Error en la pasarela de pagos";
                    pagoAprobado.MotivoRechazo =
                        $"Reembolso pendiente tras {MaxReintentosReembolso} intentos ({importeReembolso:F2} {reserva.Divisa}): {motivoFallo}";
                    var aviso = "Reembolso pendiente de revisión por Responsable (CU-09)";
                    reserva.Observaciones = string.IsNullOrWhiteSpace(reserva.Observaciones)
                        ? aviso
                        : $"{reserva.Observaciones} | {aviso}";
                    logger.LogError(
                        "Reembolso agotó {Max} intentos en reserva cancelada {ReservaId}; queda pendiente para el Responsable: {Motivo}",
                        MaxReintentosReembolso, reserva.Id, motivoFallo);
                }
            }
        }

        var (res, _) = await AplicarYGuardarTransicionAsync(
            reserva,
            EstadoReserva.Cancelada,
            reembolsoCompletado || importeReembolso == 0m
                ? reserva.MotivoCancelacion
                : $"{reserva.MotivoCancelacion} (reembolso pendiente para Responsable)",
            usuarioId,
            reembolsoCompletado ? importeReembolso : null);

        if (res.IsFailure) return res;

        await NotificarCancelacionAsync(reserva);

        if (pagoAprobado is not null && reembolsoCompletado && importeReembolso > 0m)
            await NotificarReembolsoAsync(reserva, pagoAprobado, TipoReembolso.AnulacionReserva, 0m);

        return res;
    }

    public async Task<Result<ReservaResponseDto, DomainError>>
        MarcarNoPresentadoAsync(Guid id, Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.NoPresentado);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        // CU-13: se calcula el reembolso objetivo y se descuenta lo ya devuelto.
        var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, true);
        var importeReembolso = 0m;
        var retenido = 0m;

        if (pagoAprobado is not null) {
            var importeYaReembolsado = pagoAprobado.ImporteReembolsado ?? 0m;
            var importePendiente = ObtenerImportePendienteReembolso(pagoAprobado);

            var reembolsoObjetivo = ReservaPrecioCalculator.CalcularReembolsoNoPresentado(
                pagoAprobado.Importe, reserva.PrecioBaseDiaCongelado);

            // Solo devolvemos la diferencia que todavía no se había reembolsado.
            importeReembolso = Math.Min(
                importePendiente,
                Math.Max(0m, reembolsoObjetivo - importeYaReembolsado));

            importeReembolso = Math.Round(
                importeReembolso, 2, MidpointRounding.AwayFromZero);

            if (importeReembolso > 0m) {
                var resultadoReembolso = await pasarelaService.ReembolsarAsync(
                    pagoAprobado.ReferenciaPasarela, importeReembolso);

                if (!resultadoReembolso.Aprobado) {
                    logger.LogError("Fallo al reembolsar NoPresentado en reserva {ReservaId}: {Motivo}",
                        reserva.Id, resultadoReembolso.MotivoError);
                    return Result.Failure<ReservaResponseDto, DomainError>(
                        PagoError.PagoRechazado(resultadoReembolso.MotivoError ??
                                                "No se pudo tramitar el reembolso en la pasarela"));
                }

                pagoAprobado.ImporteReembolsado = Math.Round(
                    importeYaReembolsado + importeReembolso,
                    2,
                    MidpointRounding.AwayFromZero);

                pagoAprobado.Estado = EstadoPago.Reembolsado;
            }

            // Retención total, incluyendo las devoluciones realizadas anteriormente.
            var totalReembolsado = pagoAprobado.ImporteReembolsado ?? 0m;
            retenido = Math.Max(0m, Math.Round(
                pagoAprobado.Importe - totalReembolsado,
                2,
                MidpointRounding.AwayFromZero));
        }

        var (res, _) = await AplicarYGuardarTransicionAsync(
            reserva,
            EstadoReserva.NoPresentado,
            "Cliente no presentado en la recogida",
            usuarioId,
            importeReembolso);

        if (res.IsFailure) return res;

        if (pagoAprobado is not null)
            await NotificarReembolsoAsync(reserva, pagoAprobado, TipoReembolso.PenalizacionNoPresentado, retenido);

        return res;
    }

    public async Task<Result<ResolucionTallerVehiculoDto, DomainError>> ResolverAfectacionTallerAsync(
        string vehiculoId,
        string? motivo = null,
        Guid? usuarioId = null) {
        var vehiculoOriginal = await catalogoProvider.FindVehiculoByIdAsync(vehiculoId);
        if (vehiculoOriginal is null) {
            return Result.Failure<ResolucionTallerVehiculoDto, DomainError>(
                new NotFoundError("VEHICULO_NO_ENCONTRADO", $"No existe el vehículo activo '{vehiculoId}'"));
        }

        var reservasVivas = await reservaRepository.FindReservasVivasPorVehiculoAsync(vehiculoId);
        if (reservasVivas.Any(r => r.Estado == EstadoReserva.EnCurso)) {
            return Result.Failure<ResolucionTallerVehiculoDto, DomainError>(
                new ConflictError("VEHICULO_EN_ALQUILER",
                    $"El vehículo '{vehiculoId}' tiene un alquiler EnCurso; debe gestionarse su devolución o sustitución en curso primero"));
        }

        var motivoTexto = string.IsNullOrWhiteSpace(motivo) ? "Entrada del vehículo en taller" : motivo.Trim();
        var candidatosCategoria = await catalogoProvider.FindVehiculosActivosAsync(vehiculoOriginal.Categoria);
        var detalle = new List<ReservaAfectadaTallerDto>();
        var reasignadas = 0;
        var canceladas = 0;

        foreach (var reserva in reservasVivas) {
            var ocupados = await reservaRepository.FindVehiculosOcupadosAsync(
                reserva.FechaRecogida, reserva.FechaDevolucion, excluirReservaId: reserva.Id);

            var sustituto = candidatosCategoria.FirstOrDefault(v =>
                v.Id != vehiculoId
                && !ocupados.Contains(v.Id)
                && v.Estado is not ("Mantenimiento" or "Retirado"));

            if (sustituto is not null) {
                var ahora = _reloj.GetUtcNow().UtcDateTime;
                reserva.VehiculoId = sustituto.Id;
                var lineaVehiculo = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Vehiculo);
                if (lineaVehiculo is not null) {
                    lineaVehiculo.Concepto = $"{sustituto.Descripcion} ({sustituto.Matricula})";
                }
                reserva.HistorialEstados.Add(new CambioEstadoReserva {
                    ReservaId = reserva.Id,
                    EstadoAnterior = reserva.Estado,
                    EstadoNuevo = reserva.Estado,
                    RealizadoPorUsuarioId = usuarioId,
                    Motivo = $"Reasignado a {sustituto.Descripcion} ({sustituto.Matricula}) por taller: {motivoTexto}",
                    FechaCambio = ahora
                });

                var guardado = await reservaRepository.UpdateAsync(reserva);
                if (guardado == ResultadoGuardadoReserva.Ok) {
                    await SincronizarEstadoVehiculoAsync(sustituto.Id, EstadoReserva.Pendiente, sustituto.Estado, reserva.Id);
                    await NotificarAfectacionTallerAsync(
                        reserva,
                        vehiculoOriginal,
                        TipoAfectacionTaller.CambioVehiculo,
                        $"Hemos asignado un vehículo equivalente de tu misma categoría sin coste adicional ({motivoTexto}).",
                        $"{sustituto.Descripcion} ({sustituto.Matricula})");

                    await EnviarNotificacionSignalRAsync(NotificacionEventos.EstadoReservaCambiado, new {
                        reservaId = reserva.Id,
                        codigo = reserva.Codigo,
                        vehiculoId = sustituto.Id,
                        estadoAnterior = reserva.Estado.ToString(),
                        estadoNuevo = reserva.Estado.ToString(),
                        motivo = $"Reasignado por taller a {sustituto.Matricula}",
                        fecha = ahora
                    });

                    reasignadas++;
                    detalle.Add(new ReservaAfectadaTallerDto(
                        reserva.Id, reserva.Codigo, "Reasignada", sustituto.Id, sustituto.Matricula, null));
                    continue;
                }
            }

            // Sin sustituto disponible en la misma categoría -> cancelar con reembolso íntegro pendiente si estaba pagada
            var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, tracking: true);
            decimal? importeReembolsado = null;
            if (pagoAprobado is not null) {
                var reembolso = ObtenerImportePendienteReembolso(pagoAprobado);
                if (reembolso > 0m) {
                    var resPasarela = await pasarelaService.ReembolsarAsync(pagoAprobado.ReferenciaPasarela, reembolso);
                    if (!resPasarela.Aprobado) {
                        return Result.Failure<ResolucionTallerVehiculoDto, DomainError>(
                            PagoError.PagoRechazado(resPasarela.MotivoError ?? "No se pudo reembolsar una reserva afectada por taller"));
                    }
                    pagoAprobado.Estado = EstadoPago.Reembolsado;
                    pagoAprobado.ImporteReembolsado = Math.Round(
                        (pagoAprobado.ImporteReembolsado ?? 0m) + reembolso,
                        2,
                        MidpointRounding.AwayFromZero);
                    importeReembolsado = reembolso;
                }
            }

            reserva.MotivoCancelacion = $"Cancelada por entrada del vehículo en taller: {motivoTexto}";
            var (resCancel, _) = await AplicarYGuardarTransicionAsync(
                reserva, EstadoReserva.Cancelada, reserva.MotivoCancelacion, usuarioId, importeReembolsado);
            if (resCancel.IsFailure) {
                return Result.Failure<ResolucionTallerVehiculoDto, DomainError>(resCancel.Error);
            }

            await NotificarAfectacionTallerAsync(
                reserva,
                vehiculoOriginal,
                TipoAfectacionTaller.CancelacionReserva,
                $"No quedaban vehículos equivalentes disponibles ({motivoTexto}). Hemos cancelado la reserva y tramitado el reembolso íntegro si correspondía.");
            if (pagoAprobado is not null && importeReembolsado > 0m) {
                await NotificarReembolsoAsync(reserva, pagoAprobado, TipoReembolso.AnulacionReserva, 0m);
            }

            canceladas++;
            detalle.Add(new ReservaAfectadaTallerDto(
                reserva.Id, reserva.Codigo, "Cancelada", null, null, importeReembolsado));
        }

        if (reservasVivas.Count > 0) {
            await catalogoProvider.ActualizarEstadoVehiculoAsync(vehiculoId, "Disponible");
            await InvalidarCacheDisponibilidadAsync();
        }

        return Result.Success<ResolucionTallerVehiculoDto, DomainError>(
            new ResolucionTallerVehiculoDto(vehiculoId, reasignadas, canceladas, detalle));
    }

    /// <inheritdoc />
    public async Task<Result<ReservaResponseDto, DomainError>> ReintentarReembolsoPendienteAsync(
        Guid reservaId,
        Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(reservaId, true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(reservaId));

        if (reserva.Estado is not (EstadoReserva.Cancelada or EstadoReserva.NoPresentado)) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("REEMBOLSO_NO_APLICA",
                    $"Solo se pueden reintentar reembolsos pendientes en reservas Cancelada o NoPresentado (actual: {reserva.Estado})"));
        }

        var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, true);
        if (pagoAprobado is null) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("SIN_REEMBOLSO_PENDIENTE",
                    "Esta reserva no tiene ningún pago aprobado pendiente de reembolso"));
        }

        var importePendiente = ObtenerImportePendienteReembolso(pagoAprobado);
        var importeReembolso = reserva.Estado == EstadoReserva.NoPresentado
            ? Math.Min(importePendiente, Math.Max(0m,
                ReservaPrecioCalculator.CalcularReembolsoNoPresentado(pagoAprobado.Importe, reserva.PrecioBaseDiaCongelado)
                - (pagoAprobado.ImporteReembolsado ?? 0m)))
            : importePendiente;
        importeReembolso = Math.Round(importeReembolso, 2, MidpointRounding.AwayFromZero);

        if (importeReembolso <= 0m) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("SIN_REEMBOLSO_PENDIENTE", "El importe ya había sido reembolsado en su totalidad"));
        }

        var resultadoReembolso = await pasarelaService.ReembolsarAsync(
            pagoAprobado.ReferenciaPasarela, importeReembolso);
        if (!resultadoReembolso.Aprobado) {
            pagoAprobado.MotivoRechazo =
                $"Reintento manual fallido ({importeReembolso:F2} {reserva.Divisa}): {resultadoReembolso.MotivoError}";
            await reservaRepository.UpdateAsync(reserva);
            return Result.Failure<ReservaResponseDto, DomainError>(
                PagoError.PagoRechazado(resultadoReembolso.MotivoError ??
                                        "La pasarela volvió a rechazar el reembolso"));
        }

        var ahora = _reloj.GetUtcNow().UtcDateTime;
        pagoAprobado.ImporteReembolsado = Math.Round(
            (pagoAprobado.ImporteReembolsado ?? 0m) + importeReembolso,
            2,
            MidpointRounding.AwayFromZero);
        pagoAprobado.Estado = EstadoPago.Reembolsado;
        pagoAprobado.MotivoRechazo = null;

        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reserva.Id,
            EstadoAnterior = reserva.Estado,
            EstadoNuevo = reserva.Estado,
            RealizadoPorUsuarioId = usuarioId,
            Motivo = $"Reembolso pendiente resuelto por Responsable ({importeReembolso:F2} {reserva.Divisa})",
            FechaCambio = ahora
        });

        var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);
        var eventoReembolso = new Evento {
            Id = Guid.NewGuid(),
            ReservaId = reserva.Id,
            VehiculoId = reserva.VehiculoId,
            Tipo = TipoEvento.Reembolso,
            Fecha = ahora,
            Importe = importeReembolso,
            Marca = vehiculo?.Marca ?? string.Empty,
            Modelo = vehiculo?.Modelo ?? string.Empty,
            TipoCategoria = vehiculo?.Categoria ?? string.Empty,
            PolizaId = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId,
            NombrePoliza = reserva.NombrePolizaCongelada
        };

        var guardado = await reservaRepository.UpdateWithEventAsync(reserva, eventoReembolso);
        if (guardado == ResultadoGuardadoReserva.ConflictoVersion) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("CONFLICTO_CONCURRENCIA", "La reserva fue modificada simultáneamente; reinténtelo"));
        }

        var retenido = Math.Max(0m, Math.Round(
            pagoAprobado.Importe - (pagoAprobado.ImporteReembolsado ?? 0m),
            2,
            MidpointRounding.AwayFromZero));
        await NotificarReembolsoAsync(
            reserva,
            pagoAprobado,
            reserva.Estado == EstadoReserva.NoPresentado
                ? TipoReembolso.PenalizacionNoPresentado
                : TipoReembolso.AnulacionReserva,
            retenido);

        logger.LogInformation("Reembolso pendiente de {Importe} {Divisa} resuelto en reserva {Codigo} por {UsuarioId}",
            importeReembolso, reserva.Divisa, reserva.Codigo, usuarioId);
        return Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto());
    }

    /// <inheritdoc />
    public async Task<Result<ReasignacionReservasTrabajadorDto, DomainError>> ReasignarReservasTrabajadorAsync(
        Guid trabajadorOrigenId,
        Guid trabajadorDestinoId,
        Guid? usuarioId = null) {
        if (trabajadorOrigenId == Guid.Empty || trabajadorDestinoId == Guid.Empty) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                ValidationError.Create("Los identificadores de trabajador origen y destino son obligatorios"));
        }

        if (trabajadorOrigenId == trabajadorDestinoId) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                ValidationError.Create("El trabajador destino debe ser distinto del trabajador origen"));
        }

        if (trabajadorRepository is null) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                new BusinessRuleError("SERVICIO_TRABAJADORES_NO_DISPONIBLE",
                    "No se pudo verificar el trabajador destino para reasignar reservas"));
        }

        var destino = await trabajadorRepository.GetById(trabajadorDestinoId);
        if (destino is null) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                TrabajadorError.NotFound(trabajadorDestinoId));
        }

        if (!destino.Activo || destino.IsDeleted) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                TrabajadorError.TrabajadorInactivo(trabajadorDestinoId));
        }

        if (destino.Tipo != TipoTrabajador.Operaciones) {
            return Result.Failure<ReasignacionReservasTrabajadorDto, DomainError>(
                new BusinessRuleError("TRABAJADOR_NO_OPERACIONES",
                    "Solo un trabajador activo de Operaciones puede recibir reservas reasignadas"));
        }

        var reservasVivas = await reservaRepository.FindReservasVivasPorTrabajadorAsync(trabajadorOrigenId);
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        var reasignadas = 0;

        foreach (var reserva in reservasVivas) {
            reserva.TrabajadorId = trabajadorDestinoId;
            reserva.HistorialEstados.Add(new CambioEstadoReserva {
                ReservaId = reserva.Id,
                EstadoAnterior = reserva.Estado,
                EstadoNuevo = reserva.Estado,
                RealizadoPorUsuarioId = usuarioId,
                Motivo = $"Reasignada de trabajador {trabajadorOrigenId} a {trabajadorDestinoId} (CU-18)",
                FechaCambio = ahora
            });

            var guardado = await reservaRepository.UpdateAsync(reserva);
            if (guardado == ResultadoGuardadoReserva.Ok) reasignadas++;
        }

        logger.LogInformation("Reasignadas {Count} reservas vivas de trabajador {Origen} a {Destino} (CU-18)",
            reasignadas, trabajadorOrigenId, trabajadorDestinoId);

        return Result.Success<ReasignacionReservasTrabajadorDto, DomainError>(
            new ReasignacionReservasTrabajadorDto(trabajadorOrigenId, trabajadorDestinoId, reasignadas));
    }

    private async Task NotificarAfectacionTallerAsync(
        Reserva reserva,
        VehiculoCatalogoDto vehiculoOriginal,
        TipoAfectacionTaller tipo,
        string detalle,
        string nuevoVehiculoDescripcion = "") {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarAfectacionTallerAsync(new AfectacionTallerEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            TipoAfectacion = tipo,
            Detalle = detalle,
            VehiculoDescripcion = $"{vehiculoOriginal.Descripcion} ({vehiculoOriginal.Matricula})",
            NuevoVehiculoDescripcion = nuevoVehiculoDescripcion
        });
    }

    // ── Helpers de transición, líneas, caché, validación y correos ───────────

    private static decimal ObtenerImportePendienteReembolso(Pago pago) {
        var importeYaReembolsado = pago.ImporteReembolsado ?? 0m;

        return Math.Max(0m, Math.Round(pago.Importe - importeYaReembolsado, 2, MidpointRounding.AwayFromZero));
    }

    private async Task<(Result<ReservaResponseDto, DomainError> Resultado, VehiculoCatalogoDto? Vehiculo)>
        AplicarYGuardarTransicionAsync(
            Reserva reserva, EstadoReserva destino, string motivo, Guid? usuarioId, decimal? importeReembolso = null) {
        var estadoAnterior = reserva.Estado;
        var fechaCambio = _reloj.GetUtcNow().UtcDateTime;
        reserva.Estado = destino;
        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reserva.Id,
            EstadoAnterior = estadoAnterior,
            EstadoNuevo = destino,
            RealizadoPorUsuarioId = usuarioId,
            Motivo = motivo,
            FechaCambio = fechaCambio
        });

        var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);

        TipoEvento? tipoEvento = destino switch {
            EstadoReserva.EnCurso => TipoEvento.Recogida,
            EstadoReserva.Finalizada => TipoEvento.Devolucion,
            EstadoReserva.Cancelada => TipoEvento.Cancelacion,
            EstadoReserva.NoPresentado => TipoEvento.NoPresentado,
            _ => null
        };

        ResultadoGuardadoReserva guardado;

        if (tipoEvento.HasValue) {
            var eventos = new List<Evento> {
                new() {
                    Id = Guid.NewGuid(),
                    ReservaId = reserva.Id,
                    VehiculoId = reserva.VehiculoId,
                    Tipo = tipoEvento.Value,
                    Fecha = fechaCambio,
                    Importe = reserva.PrecioTotal,
                    Marca = vehiculo?.Marca ?? string.Empty,
                    Modelo = vehiculo?.Modelo ?? string.Empty,
                    TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                    PolizaId = reserva.Lineas
                        .FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId,
                    NombrePoliza = reserva.NombrePolizaCongelada
                }
            };

            if (importeReembolso is > 0m)
                eventos.Add(new Evento {
                    Id = Guid.NewGuid(),
                    ReservaId = reserva.Id,
                    VehiculoId = reserva.VehiculoId,
                    Tipo = TipoEvento.Reembolso,
                    Fecha = fechaCambio,
                    Importe = importeReembolso.Value,
                    Marca = vehiculo?.Marca ?? string.Empty,
                    Modelo = vehiculo?.Modelo ?? string.Empty,
                    TipoCategoria = vehiculo?.Categoria ?? string.Empty,
                    PolizaId = reserva.Lineas
                        .FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId,
                    NombrePoliza = reserva.NombrePolizaCongelada
                });

            guardado = await reservaRepository.UpdateWithEventsAsync(reserva, eventos);
        }
        else {
            guardado = await reservaRepository.UpdateAsync(reserva);
        }

        if (guardado == ResultadoGuardadoReserva.ConflictoVersion)
            return (Result.Failure<ReservaResponseDto, DomainError>(
                    new ConflictError("CONFLICTO_CONCURRENCIA",
                        "La reserva fue modificada simultáneamente; reinténtelo")),
                null);

        if (vehiculo is not null)
            await SincronizarEstadoVehiculoAsync(vehiculo.Id, destino, vehiculo.Estado, reserva.Id);

        await InvalidarCacheDisponibilidadAsync();
        await EnviarNotificacionSignalRAsync(NotificacionEventos.EstadoReservaCambiado, new {
            reservaId = reserva.Id,
            codigo = reserva.Codigo,
            vehiculoId = reserva.VehiculoId,
            estadoAnterior = estadoAnterior.ToString(),
            estadoNuevo = destino.ToString(),
            motivo,
            fecha = fechaCambio
        });

        return (Result.Success<ReservaResponseDto, DomainError>(reserva.ToDto()), vehiculo);
    }

    private static (List<ExtraSeleccionado> Extras, List<Guid?> ExtraIds, Guid? PolizaId)
        ExtraerLineasConservables(Reserva reserva, int diasBase) {
        var polizaId = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Poliza)?.PolizaId;
        var extras = new List<ExtraSeleccionado>();
        var extraIds = new List<Guid?>();

        foreach (var linea in reserva.Lineas.Where(l => l.Tipo == TipoLineaReserva.Extra)) {
            var unidades = Math.Max(1, linea.Cantidad / diasBase);
            var nombre = QuitarSufijoUnidades(linea.Concepto);
            extras.Add(new ExtraSeleccionado(nombre, linea.PrecioUnitario, unidades));
            extraIds.Add(linea.ExtraId);
        }

        return (extras, extraIds, polizaId);
    }

    private static string QuitarSufijoUnidades(string concepto) {
        var indice = concepto.LastIndexOf(" (x", StringComparison.Ordinal);
        return indice > 0 && concepto.EndsWith(')') ? concepto[..indice] : concepto;
    }

    private static void ReemplazarLineas(
        Reserva reserva,
        IReadOnlyList<LineaCalculada> lineasCalculadas,
        Guid? polizaId,
        IReadOnlyList<Guid?> extraIds) {
        reserva.Lineas.Clear();
        var indiceExtra = 0;

        foreach (var l in lineasCalculadas) {
            Guid? extraId = null;
            if (l.Tipo == TipoLineaReserva.Extra) {
                extraId = indiceExtra < extraIds.Count ? extraIds[indiceExtra] : null;
                indiceExtra++;
            }

            reserva.Lineas.Add(new LineaReserva {
                ReservaId = reserva.Id,
                Tipo = l.Tipo,
                Concepto = l.Concepto,
                Cantidad = l.Cantidad,
                PrecioUnitario = l.PrecioUnitario,
                Subtotal = l.Subtotal,
                PolizaId = l.Tipo == TipoLineaReserva.Poliza ? polizaId : null,
                ExtraId = extraId
            });
        }
    }

    private async Task<T?> IntentarLeerCacheAsync<T>(string key) {
        if (cacheService is null) return default;
        try {
            return await cacheService.GetAsync<T>(key);
        }
        catch (Exception ex) {
            logger.LogWarning(ex, "Caché no disponible al leer '{Key}'; se consulta directamente a BD", key);
            return default;
        }
    }

    private async Task IntentarGuardarCacheAsync<T>(string key, T valor) {
        if (cacheService is null) return;
        try {
            await cacheService.SetAsync(key, valor, tags: [TagDisponibilidad]);
        }
        catch (Exception ex) {
            logger.LogWarning(ex, "Caché no disponible al guardar '{Key}'", key);
        }
    }

    private async Task InvalidarCacheDisponibilidadAsync() {
        if (cacheService is null) return;
        try {
            await cacheService.RemoveByTagAsync(TagDisponibilidad);
        }
        catch (Exception ex) {
            logger.LogWarning(ex, "Caché no disponible al invalidar etiqueta '{Tag}'", TagDisponibilidad);
        }
    }

    private async Task<UnitResult<DomainError>> ValidarFechasYHorarioAsync(DateTime recogida, DateTime devolucion) {
        var resFechas = await _fechasValidator.ValidateAsync(new RangoFechasReserva(recogida, devolucion));
        if (!resFechas.IsValid) {
            var errores = resFechas.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            return UnitResult.Failure<DomainError>(ReservaError.ValidacionConCampos(errores));
        }

        var abiertaRecogida = await oficinaService.EstaAbiertaAsync(recogida);
        var abiertaDevolucion = await oficinaService.EstaAbiertaAsync(devolucion);
        if (!abiertaRecogida || !abiertaDevolucion)
            return UnitResult.Failure<DomainError>(ReservaError.FueraDeHorarioOficina());

        return UnitResult.Success<DomainError>();
    }

    private async Task<Result<IReadOnlyList<VehiculoCatalogoDto>, DomainError>> ResolverCandidatosAsync(
        CreateReservaDto dto) {
        if (!string.IsNullOrWhiteSpace(dto.VehiculoId)) {
            var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(dto.VehiculoId);
            return vehiculo is null
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoDto>, DomainError>(
                    new NotFoundError("VEHICULO_NO_ENCONTRADO", $"No existe el vehículo '{dto.VehiculoId}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoDto>, DomainError>([vehiculo]);
        }

        if (!string.IsNullOrWhiteSpace(dto.Matricula)) {
            var vehiculo = await catalogoProvider.FindVehiculoByMatriculaAsync(dto.Matricula);
            return vehiculo is null
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoDto>, DomainError>(
                    new NotFoundError("VEHICULO_NO_ENCONTRADO",
                        $"No existe ningún vehículo con matrícula '{dto.Matricula}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoDto>, DomainError>([vehiculo]);
        }

        if (!string.IsNullOrWhiteSpace(dto.CategoriaSolicitada)) {
            var candidatos = await catalogoProvider.FindVehiculosActivosAsync(dto.CategoriaSolicitada);
            return candidatos.Count == 0
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoDto>, DomainError>(
                    ReservaError.VehiculoNoDisponible(
                        $"No hay vehículos disponibles en la categoría '{dto.CategoriaSolicitada}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoDto>, DomainError>(candidatos);
        }

        return Result.Failure<IReadOnlyList<VehiculoCatalogoDto>, DomainError>(
            ValidationError.Create("Debe indicar VehiculoId, Matricula o CategoriaSolicitada"));
    }

    private async Task SincronizarEstadoVehiculoAsync(
        string vehiculoId, EstadoReserva nuevoEstado, string estadoActualVehiculo, Guid reservaId) {
        var tieneOtras = await reservaRepository.VehiculoTieneReservasVivasAsync(vehiculoId, reservaId);
        var nuevoEstadoVehiculo = ReservaEstadoServices.CalcularNuevoEstadoVehiculo(
            nuevoEstado, estadoActualVehiculo, tieneOtras);

        if (nuevoEstadoVehiculo is not null) {
            await catalogoProvider.ActualizarEstadoVehiculoAsync(vehiculoId, nuevoEstadoVehiculo);
            if (nuevoEstadoVehiculo == "Disponible")
                await EnviarNotificacionSignalRAsync(NotificacionEventos.VehiculoDisponible, new {
                    vehiculoId,
                    reservaId,
                    fecha = _reloj.GetUtcNow().UtcDateTime
                });
        }
    }

    private async Task EnviarNotificacionSignalRAsync<T>(string nombreEvento, T datos) {
        if (hubContext is null) return;
        try {
            await hubContext.SendToTrabajadoresAsync(nombreEvento, datos, CancellationToken.None);
        }
        catch (Exception ex) {
            logger.LogError(ex, "No se pudo enviar la notificación SignalR {NombreEvento}", nombreEvento);
        }
    }

    private async Task<DomainError> ConstruirErrorSinDisponibilidadAsync(
        string categoria, DateTime inicio, DateTime fin) {
        var ocupados = await reservaRepository.FindVehiculosOcupadosAsync(inicio, fin);
        var alternativos = (await catalogoProvider.FindVehiculosActivosAsync(categoria))
            .Where(v => !ocupados.Contains(v.Id) && v.Estado is not ("Mantenimiento" or "Retirado"))
            .Select(v => $"{v.Descripcion} ({v.Matricula})")
            .Take(5)
            .ToList();

        var detalle = alternativos.Count > 0
            ? $"Vehículo no disponible en esas fechas. Alternativos en '{categoria}': {string.Join(", ", alternativos)}"
            : $"No quedan vehículos disponibles en la categoría '{categoria}' para las fechas indicadas";

        return ReservaError.VehiculoNoDisponible(detalle);
    }

    private async Task<OficinaResponseDto?> ObtenerOficinaAsync() {
        var res = await oficinaService.ObtenerAsync();
        return res.IsSuccess ? res.Value : null;
    }

    private async Task NotificarAltaAsync(Reserva reserva, VehiculoCatalogoDto vehiculo, string categoriaPedida) {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarReservaCreadaAsync(new ReservaCreadaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            CategoriaPedida = categoriaPedida,
            VehiculoDescripcion = $"{vehiculo.Descripcion} ({vehiculo.Matricula})",
            Matricula = vehiculo.Matricula,
            FechaRecogida = DateOnly.FromDateTime(reserva.FechaRecogida),
            FechaDevolucion = DateOnly.FromDateTime(reserva.FechaDevolucion),
            Dias = FechasReservaValidator.CalcularDias(reserva.FechaRecogida, reserva.FechaDevolucion),
            Lineas = reserva.ToEmailDto(),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarRecogidaAsync(Reserva reserva, VehiculoCatalogoDto? vehiculo) {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarReservaRecogidaAsync(new ReservaRecogidaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            FechaRecogida = new DateTimeOffset(DateTime.SpecifyKind(reserva.FechaRecogida, DateTimeKind.Utc)),
            FechaDevolucion = DateOnly.FromDateTime(reserva.FechaDevolucion),
            VehiculoDescripcion = vehiculo is not null
                ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})"
                : reserva.VehiculoId,
            Matricula = vehiculo?.Matricula ?? reserva.VehiculoId,
            Color = vehiculo?.Color ?? string.Empty
        });
    }

    private async Task NotificarDevolucionAsync(Reserva reserva, VehiculoCatalogoDto? vehiculo, int diasRetraso) {
        var oficina = await ObtenerOficinaAsync();
        var diasTotales = FechasReservaValidator.CalcularDias(reserva.FechaRecogida, reserva.FechaDevolucion) +
                          diasRetraso;
        await emailNotifier.NotificarReservaDevueltaAsync(new ReservaDevueltaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            FechaDevolucion =
                new DateTimeOffset(DateTime.SpecifyKind(reserva.FechaDevolucionReal ?? _reloj.GetUtcNow().UtcDateTime,
                    DateTimeKind.Utc)),
            Dias = diasTotales,
            VehiculoDescripcion = vehiculo is not null
                ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})"
                : reserva.VehiculoId,
            Lineas = reserva.ToEmailDto(),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarCancelacionAsync(Reserva reserva) {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarReservaCanceladaAsync(new ReservaCanceladaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            FechaCancelacion = _reloj.GetUtcNow(),
            Motivo = reserva.MotivoCancelacion ?? "Cancelación solicitada",
            FechaRecogida = DateOnly.FromDateTime(reserva.FechaRecogida),
            FechaDevolucion = DateOnly.FromDateTime(reserva.FechaDevolucion),
            Lineas = reserva.ToEmailDto(),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarDevolucionTardiaAsync(
        Reserva reservaAfectada,
        VehiculoCatalogoDto? vehiculo,
        int diasRetraso,
        DateTime fechaDevolucionReal) {
        if (reservaAfectada.Cliente is null) return;

        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarDevolucionTardiaAsync(new DevolucionTardiaEmail {
            CodigoReferencia = reservaAfectada.Codigo,
            ClienteNombre = $"{reservaAfectada.Cliente.Nombre} {reservaAfectada.Cliente.Apellidos}",
            ClienteEmail = reservaAfectada.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            Detalle = $"El alquiler anterior devolvió el vehículo con {diasRetraso} día(s) de retraso.",
            NuevaFechaRecogidaEstimada = $"{fechaDevolucionReal:dd/MM/yyyy HH:mm} UTC",
            Alternativas = "Puedes esperar a la puesta a punto, solicitar un vehículo equivalente o cancelar sin coste.",
            VehiculoDescripcion = vehiculo is not null
                ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})"
                : reservaAfectada.VehiculoId
        });
    }

    private async Task NotificarReembolsoAsync(
        Reserva reserva,
        Pago pago,
        TipoReembolso tipo,
        decimal importeRetenido,
        decimal? importeReembolsadoExplicito = null,
        string? claveIdempotencia = null) {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarReembolsoAsync(new ReembolsoEmail {
            ClaveIdempotencia = claveIdempotencia,
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            Motivo = tipo,
            ImporteReembolsado = importeReembolsadoExplicito ?? pago.ImporteReembolsado ?? 0m,
            ImporteRetenido = importeRetenido,
            MarcaTarjeta = pago.MarcaTarjeta,
            UltimosCuatroDigitos = pago.UltimosCuatroDigitos
        });
    }

    private static string GenerarCodigo(DateTime ahoraUtc) {
        return $"RES-{ahoraUtc:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }
}