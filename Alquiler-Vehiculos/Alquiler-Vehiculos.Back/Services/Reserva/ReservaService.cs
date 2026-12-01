using Alquiler_Vehiculos.Config;
using Alquiler_Vehiculos.Dto.Email;
using Alquiler_Vehiculos.Dto.Oficina;
using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Errors.Reserva;
using Alquiler_Vehiculos.Models.Email;
using Alquiler_Vehiculos.Models.Pagos;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Repositories.Clientes;
using Alquiler_Vehiculos.Repositories.Pagos;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Email;
using Alquiler_Vehiculos.Services.Oficina;
using Alquiler_Vehiculos.Services.Reserva;
using Alquiler_Vehiculos.Validators.Reservas;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Reservas;

/// <summary>
/// Servicio principal de reservas (RF-25 a RF-33, RNF-01).
/// Implementa el enfoque mixto de concurrencia (apuntes 15.3.3): lectura sin bloqueo,
/// reintento por categoría y garantía declarativa en PostgreSQL (23P01 / 40P01 / xmin).
/// </summary>
public class ReservaService(
    IReservaRepository reservaRepository,
    IPagoRepository pagoRepository,
    IClienteRepository clienteRepository,
    IOficinaService oficinaService,
    ICatalogoReservaProvider catalogoProvider,
    IEmailNotifier emailNotifier,
    ILogger<ReservaService> logger,
    TimeProvider? timeProvider = null
) : IReservaService {
    private readonly TimeProvider _reloj = timeProvider ?? TimeProvider.System;
    private readonly FechasReservaValidator _fechasValidator = new(timeProvider);

    public async Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindAllAsync() {
        var reservas = await reservaRepository.FindAllAsync();
        return Result.Success<IReadOnlyList<ReservaResponseDto>, DomainError>(
            reservas.Select(MapearDto).ToList());
    }

    public async Task<Result<IReadOnlyList<ReservaResponseDto>, DomainError>> FindByClienteIdAsync(Guid clienteId) {
        var reservas = await reservaRepository.FindByClienteIdAsync(clienteId);
        return Result.Success<IReadOnlyList<ReservaResponseDto>, DomainError>(
            reservas.Select(MapearDto).ToList());
    }

    public async Task<Result<ReservaResponseDto, DomainError>> FindByIdAsync(Guid id) {
        var reserva = await reservaRepository.FindByIdAsync(id);
        return reserva is null
            ? Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id))
            : Result.Success<ReservaResponseDto, DomainError>(MapearDto(reserva));
    }

    public async Task<Result<ReservaResponseDto, DomainError>> FindByCodigoAsync(string codigo) {
        var reserva = await reservaRepository.FindByCodigoAsync(codigo);
        return reserva is null
            ? Result.Failure<ReservaResponseDto, DomainError>(
                new NotFoundError("RESERVA_NO_ENCONTRADA", $"No existe ninguna reserva con código '{codigo}'"))
            : Result.Success<ReservaResponseDto, DomainError>(MapearDto(reserva));
    }

    public async Task<Result<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>> GetDisponibilidadAsync(
        DateTime fechaRecogida,
        DateTime fechaDevolucion,
        string? categoria = null,
        bool esAdmin = false) {
        var validacion = await ValidarFechasYHorarioAsync(fechaRecogida, fechaDevolucion);
        if (validacion.IsFailure) {
            return Result.Failure<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>(validacion.Error);
        }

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

        return Result.Success<IReadOnlyList<DisponibilidadCategoriaDto>, DomainError>(resultado);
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
        if (cliente is null || !cliente.Activo) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                NotFoundError.FromId(dto.ClienteId, "Cliente", "CLIENTE_NO_ENCONTRADO"));
        }

        // 3. Póliza (básica 0 € por defecto) y extras (RF-23, RF-24)
        var poliza = await catalogoProvider.FindPolizaAsync(dto.PolizaId);
        if (poliza is null) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new NotFoundError("POLIZA_NO_ENCONTRADA", "La póliza indicada no existe o no está activa"));
        }

        var extras = dto.Extras is { Count: > 0 }
            ? await catalogoProvider.FindExtrasAsync(dto.Extras.Select(e => (e.ExtraId, e.Cantidad)))
            : [];

        // 4. Candidatos: vehículo concreto (Id o Matrícula) o categoría (RF-27)
        var candidatos = await ResolverCandidatosAsync(dto);
        if (candidatos.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(candidatos.Error);

        // Fase 1 del enfoque mixto (15.3.3): filtrar ocupados sin bloqueo
        var ocupados = await reservaRepository.FindVehiculosOcupadosAsync(dto.FechaRecogida, dto.FechaDevolucion);
        var libres = candidatos.Value
            .Where(v => !ocupados.Contains(v.Id) && v.Estado is not ("Mantenimiento" or "Retirado"))
            .ToList();

        if (libres.Count == 0) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                await ConstruirErrorSinDisponibilidadAsync(candidatos.Value[0].Categoria, dto.FechaRecogida, dto.FechaDevolucion));
        }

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

            if (presupuesto.IsFailure) {
                return Result.Failure<ReservaResponseDto, DomainError>(presupuesto.Error);
            }

            var ahora = _reloj.GetUtcNow().UtcDateTime;
            var reserva = new Models.Reservas.Reserva {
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
                Lineas = presupuesto.Value.Lineas.Select(l => new LineaReserva {
                    Tipo = l.Tipo,
                    Concepto = l.Concepto,
                    Cantidad = l.Cantidad,
                    PrecioUnitario = l.PrecioUnitario,
                    Subtotal = l.Subtotal,
                    PolizaId = l.Tipo == TipoLineaReserva.Poliza ? poliza.Id : null
                }).ToList(),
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

            var resultado = await reservaRepository.SaveAsync(reserva);
            if (resultado == ResultadoGuardadoReserva.Ok) {
                await SincronizarEstadoVehiculoAsync(vehiculo.Id, EstadoReserva.Pendiente, vehiculo.Estado, reserva.Id);
                reserva.Cliente = cliente;
                await NotificarAltaAsync(reserva, vehiculo, dto.CategoriaSolicitada ?? vehiculo.Categoria);

                logger.LogInformation("Reserva {Codigo} creada para vehículo {VehiculoId}", reserva.Codigo, reserva.VehiculoId);
                return Result.Success<ReservaResponseDto, DomainError>(MapearDto(reserva));
            }

            if (!esPorCategoria) {
                return Result.Failure<ReservaResponseDto, DomainError>(
                    await ConstruirErrorSinDisponibilidadAsync(vehiculo.Categoria, dto.FechaRecogida, dto.FechaDevolucion));
            }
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

        var reserva = await reservaRepository.FindByIdAsync(id, tracking: true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        // CU-21: solo modificable en Pendiente o Confirmada
        var modificable = ReservaEstadoServices.ValidarModificable(reserva.Estado);
        if (modificable.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(modificable.Error);

        // Fase 1: comprobación rápida excluyendo esta misma reserva (CU-14)
        var libre = await reservaRepository.EstaVehiculoLibreAsync(
            reserva.VehiculoId, dto.FechaRecogida, dto.FechaDevolucion, excluirReservaId: reserva.Id);
        if (!libre) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                ReservaError.VehiculoNoDisponible("El vehículo no está libre para las nuevas fechas solicitadas"));
        }

        // Recalcular manteniendo tarifa diaria y póliza congeladas al crear la reserva (RF-25, CU-14)
        var conceptoVehiculo = reserva.Lineas.FirstOrDefault(l => l.Tipo == TipoLineaReserva.Vehiculo)?.Concepto
            ?? reserva.VehiculoId;
        var presupuesto = ReservaPrecioCalculator.Calcular(
            reserva.Cliente.FechaNacimiento,
            dto.FechaRecogida,
            dto.FechaDevolucion,
            conceptoVehiculo,
            reserva.PrecioBaseDiaCongelado,
            reserva.NombrePolizaCongelada,
            reserva.IncrementoPolizaDiaCongelado);

        if (presupuesto.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(presupuesto.Error);

        reserva.FechaRecogida = dto.FechaRecogida;
        reserva.FechaDevolucion = dto.FechaDevolucion;
        reserva.PrecioTotal = presupuesto.Value.PrecioTotal;

        reserva.Lineas.Clear();
        foreach (var l in presupuesto.Value.Lineas) {
            reserva.Lineas.Add(new LineaReserva {
                ReservaId = reserva.Id,
                Tipo = l.Tipo,
                Concepto = l.Concepto,
                Cantidad = l.Cantidad,
                PrecioUnitario = l.PrecioUnitario,
                Subtotal = l.Subtotal
            });
        }

        var guardado = await reservaRepository.UpdateAsync(reserva);
        if (guardado == ResultadoGuardadoReserva.ConflictoSolape) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                ReservaError.VehiculoNoDisponible("Conflicto de disponibilidad al modificar las fechas"));
        }
        if (guardado == ResultadoGuardadoReserva.ConflictoVersion) {
            return Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("CONFLICTO_CONCURRENCIA", "La reserva fue modificada simultáneamente; reinténtelo"));
        }

        return Result.Success<ReservaResponseDto, DomainError>(MapearDto(reserva));
    }

    public async Task<Result<ReservaResponseDto, DomainError>> RecogerAsync(Guid id, Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, tracking: true);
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
        var reserva = await reservaRepository.FindByIdAsync(id, tracking: true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Finalizada);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        var fechaReal = dto?.FechaDevolucionReal ?? _reloj.GetUtcNow().UtcDateTime;
        var diasRetraso = Math.Max(0, (fechaReal.Date - reserva.FechaDevolucion.Date).Days);

        // CU-24: +1 día en la línea de vehículo por cada día de retraso al precio congelado
        if (diasRetraso > 0) {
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
                diasRetraso: diasRetraso);

            if (presupuesto.IsSuccess) {
                reserva.PrecioTotal = presupuesto.Value.PrecioTotal;
                reserva.Lineas.Clear();
                foreach (var l in presupuesto.Value.Lineas) {
                    reserva.Lineas.Add(new LineaReserva {
                        ReservaId = reserva.Id,
                        Tipo = l.Tipo,
                        Concepto = l.Concepto,
                        Cantidad = l.Cantidad,
                        PrecioUnitario = l.PrecioUnitario,
                        Subtotal = l.Subtotal
                    });
                }
            }
        }

        reserva.FechaDevolucionReal = fechaReal;
        if (!string.IsNullOrWhiteSpace(dto?.Observaciones)) {
            reserva.Observaciones = dto.Observaciones;
        }

        var (res, vehiculo) = await AplicarYGuardarTransicionAsync(
            reserva,
            EstadoReserva.Finalizada,
            diasRetraso > 0 ? $"Devolución con {diasRetraso} día(s) de retraso" : "Devolución en plazo",
            usuarioId);
        if (res.IsFailure) return res;

        await NotificarDevolucionAsync(reserva, vehiculo, diasRetraso);
        return res;
    }

    public async Task<Result<ReservaResponseDto, DomainError>> CancelarAsync(
        Guid id,
        CancelarReservaDto? dto = null,
        Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, tracking: true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.Cancelada);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        reserva.MotivoCancelacion = dto?.Motivo ?? "Cancelación solicitada";

        // CU-09: si tenía pago aprobado, reembolso íntegro
        var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, tracking: true);
        if (pagoAprobado is not null) {
            pagoAprobado.Estado = EstadoPago.Reembolsado;
            pagoAprobado.ImporteReembolsado = ReservaPrecioCalculator.CalcularReembolsoCancelacion(pagoAprobado.Importe);
        }

        var (res, _) = await AplicarYGuardarTransicionAsync(
            reserva, EstadoReserva.Cancelada, reserva.MotivoCancelacion, usuarioId);
        if (res.IsFailure) return res;

        await NotificarCancelacionAsync(reserva);
        if (pagoAprobado is not null) {
            await NotificarReembolsoAsync(reserva, pagoAprobado, TipoReembolso.AnulacionReserva, 0m);
        }

        return res;
    }

    public async Task<Result<ReservaResponseDto, DomainError>> MarcarNoPresentadoAsync(Guid id, Guid? usuarioId = null) {
        var reserva = await reservaRepository.FindByIdAsync(id, tracking: true);
        if (reserva is null) return Result.Failure<ReservaResponseDto, DomainError>(ReservaError.NotFound(id));

        var validacion = ReservaEstadoServices.ValidarTransicion(reserva.Estado, EstadoReserva.NoPresentado);
        if (validacion.IsFailure) return Result.Failure<ReservaResponseDto, DomainError>(validacion.Error);

        // CU-13: reembolso automático = importe pagado - 1 día de alquiler
        var pagoAprobado = await pagoRepository.FindPagoAprobadoAsync(reserva.Id, tracking: true);
        var retenido = 0m;
        if (pagoAprobado is not null) {
            var reembolso = ReservaPrecioCalculator.CalcularReembolsoNoPresentado(
                pagoAprobado.Importe, reserva.PrecioBaseDiaCongelado);
            retenido = Math.Round(pagoAprobado.Importe - reembolso, 2, MidpointRounding.AwayFromZero);
            pagoAprobado.Estado = EstadoPago.Reembolsado;
            pagoAprobado.ImporteReembolsado = reembolso;
        }

        var (res, _) = await AplicarYGuardarTransicionAsync(
            reserva, EstadoReserva.NoPresentado, "Cliente no presentado en la recogida", usuarioId);
        if (res.IsFailure) return res;

        if (pagoAprobado is not null) {
            await NotificarReembolsoAsync(reserva, pagoAprobado, TipoReembolso.PenalizacionNoPresentado, retenido);
        }

        return res;
    }

    // ── Helpers de transición, validación y correos ──────────────────────────

    private async Task<(Result<ReservaResponseDto, DomainError> Resultado, VehiculoCatalogoInfo? Vehiculo)>
        AplicarYGuardarTransicionAsync(
            Models.Reservas.Reserva reserva, EstadoReserva destino, string motivo, Guid? usuarioId) {
        var estadoAnterior = reserva.Estado;
        reserva.Estado = destino;
        reserva.HistorialEstados.Add(new CambioEstadoReserva {
            ReservaId = reserva.Id,
            EstadoAnterior = estadoAnterior,
            EstadoNuevo = destino,
            RealizadoPorUsuarioId = usuarioId,
            Motivo = motivo,
            FechaCambio = _reloj.GetUtcNow().UtcDateTime
        });

        var guardado = await reservaRepository.UpdateAsync(reserva);
        if (guardado == ResultadoGuardadoReserva.ConflictoVersion) {
            return (Result.Failure<ReservaResponseDto, DomainError>(
                new ConflictError("CONFLICTO_CONCURRENCIA", "La reserva fue modificada simultáneamente; reinténtelo")), null);
        }

        var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(reserva.VehiculoId);
        if (vehiculo is not null) {
            await SincronizarEstadoVehiculoAsync(vehiculo.Id, destino, vehiculo.Estado, reserva.Id);
        }

        return (Result.Success<ReservaResponseDto, DomainError>(MapearDto(reserva)), vehiculo);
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
        if (!abiertaRecogida || !abiertaDevolucion) {
            return UnitResult.Failure<DomainError>(ReservaError.FueraDeHorarioOficina());
        }

        return UnitResult.Success<DomainError>();
    }

    private async Task<Result<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>> ResolverCandidatosAsync(CreateReservaDto dto) {
        if (!string.IsNullOrWhiteSpace(dto.VehiculoId)) {
            var vehiculo = await catalogoProvider.FindVehiculoByIdAsync(dto.VehiculoId);
            return vehiculo is null
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>(
                    new NotFoundError("VEHICULO_NO_ENCONTRADO", $"No existe el vehículo '{dto.VehiculoId}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>([vehiculo]);
        }

        if (!string.IsNullOrWhiteSpace(dto.Matricula)) {
            var vehiculo = await catalogoProvider.FindVehiculoByMatriculaAsync(dto.Matricula);
            return vehiculo is null
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>(
                    new NotFoundError("VEHICULO_NO_ENCONTRADO", $"No existe ningún vehículo con matrícula '{dto.Matricula}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>([vehiculo]);
        }

        if (!string.IsNullOrWhiteSpace(dto.CategoriaSolicitada)) {
            var candidatos = await catalogoProvider.FindVehiculosActivosAsync(dto.CategoriaSolicitada);
            return candidatos.Count == 0
                ? Result.Failure<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>(
                    ReservaError.VehiculoNoDisponible($"No hay vehículos disponibles en la categoría '{dto.CategoriaSolicitada}'"))
                : Result.Success<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>(candidatos);
        }

        return Result.Failure<IReadOnlyList<VehiculoCatalogoInfo>, DomainError>(
            ValidationError.Create("Debe indicar VehiculoId, Matricula o CategoriaSolicitada"));
    }

    private async Task SincronizarEstadoVehiculoAsync(
        string vehiculoId, EstadoReserva nuevoEstado, string estadoActualVehiculo, Guid reservaId) {
        var tieneOtras = await reservaRepository.VehiculoTieneReservasVivasAsync(vehiculoId, excluirReservaId: reservaId);
        var nuevoEstadoVehiculo = ReservaEstadoServices.CalcularNuevoEstadoVehiculo(
            nuevoEstado, estadoActualVehiculo, tieneOtras);

        if (nuevoEstadoVehiculo is not null) {
            await catalogoProvider.ActualizarEstadoVehiculoAsync(vehiculoId, nuevoEstadoVehiculo);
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

    private async Task NotificarAltaAsync(Models.Reservas.Reserva reserva, VehiculoCatalogoInfo vehiculo, string categoriaPedida) {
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
            Lineas = MapearLineasEmail(reserva),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarRecogidaAsync(Models.Reservas.Reserva reserva, VehiculoCatalogoInfo? vehiculo) {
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
            VehiculoDescripcion = vehiculo is not null ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})" : reserva.VehiculoId,
            Matricula = vehiculo?.Matricula ?? reserva.VehiculoId,
            Color = vehiculo?.Color ?? string.Empty
        });
    }

    private async Task NotificarDevolucionAsync(Models.Reservas.Reserva reserva, VehiculoCatalogoInfo? vehiculo, int diasRetraso) {
        var oficina = await ObtenerOficinaAsync();
        var diasTotales = FechasReservaValidator.CalcularDias(reserva.FechaRecogida, reserva.FechaDevolucion) + diasRetraso;
        await emailNotifier.NotificarReservaDevueltaAsync(new ReservaDevueltaEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            FechaDevolucion = new DateTimeOffset(DateTime.SpecifyKind(reserva.FechaDevolucionReal ?? _reloj.GetUtcNow().UtcDateTime, DateTimeKind.Utc)),
            Dias = diasTotales,
            VehiculoDescripcion = vehiculo is not null ? $"{vehiculo.Descripcion} ({vehiculo.Matricula})" : reserva.VehiculoId,
            Lineas = MapearLineasEmail(reserva),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarCancelacionAsync(Models.Reservas.Reserva reserva) {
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
            Lineas = MapearLineasEmail(reserva),
            PrecioTotal = reserva.PrecioTotal
        });
    }

    private async Task NotificarReembolsoAsync(
        Models.Reservas.Reserva reserva, Models.Pagos.Pago pago, TipoReembolso tipo, decimal importeRetenido) {
        var oficina = await ObtenerOficinaAsync();
        await emailNotifier.NotificarReembolsoAsync(new ReembolsoEmail {
            CodigoReferencia = reserva.Codigo,
            ClienteNombre = $"{reserva.Cliente.Nombre} {reserva.Cliente.Apellidos}",
            ClienteEmail = reserva.Cliente.Email,
            OficinaNombre = oficina?.Nombre ?? "Oficina Central",
            OficinaDireccion = oficina?.Direccion ?? string.Empty,
            OficinaTelefono = oficina?.Telefono ?? string.Empty,
            OficinaHorario = oficina?.HorarioFormateado ?? string.Empty,
            Motivo = tipo,
            ImporteReembolsado = pago.ImporteReembolsado ?? 0m,
            ImporteRetenido = importeRetenido,
            MarcaTarjeta = pago.MarcaTarjeta,
            UltimosCuatroDigitos = pago.UltimosCuatroDigitos
        });
    }

    private static IReadOnlyList<LineaEmailDto> MapearLineasEmail(Models.Reservas.Reserva r) =>
        r.Lineas.Select(l => new LineaEmailDto(l.Concepto, l.Cantidad, l.PrecioUnitario, l.Subtotal)).ToList();

    private static string GenerarCodigo(DateTime ahoraUtc) =>
        $"RES-{ahoraUtc:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

    private static ReservaResponseDto MapearDto(Models.Reservas.Reserva r) => new(
        r.Id,
        r.Codigo,
        r.ClienteId,
        r.Cliente is not null ? $"{r.Cliente.Nombre} {r.Cliente.Apellidos}" : string.Empty,
        r.VehiculoId,
        r.TrabajadorId,
        r.FechaRecogida,
        r.FechaDevolucion,
        r.FechaDevolucionReal,
        r.ExpiraEn,
        r.Estado,
        r.PrecioTotal,
        r.Divisa,
        r.Observaciones,
        r.MotivoCancelacion,
        r.CreatedAt,
        r.Lineas.Select(l => new LineaReservaResponseDto(l.Id, l.Tipo, l.Concepto, l.Cantidad, l.PrecioUnitario, l.Subtotal)).ToList(),
        r.HistorialEstados.OrderBy(h => h.FechaCambio)
            .Select(h => new CambioEstadoResponseDto(h.EstadoAnterior, h.EstadoNuevo, h.RealizadoPorUsuarioId, h.Motivo, h.FechaCambio))
            .ToList());
}