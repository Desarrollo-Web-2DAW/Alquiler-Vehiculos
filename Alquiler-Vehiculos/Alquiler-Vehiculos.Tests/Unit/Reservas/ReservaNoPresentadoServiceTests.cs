using Alquiler_Vehiculos.Dto.Reservas;
using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Errors.Common;
using Alquiler_Vehiculos.Models.Reservas;
using Alquiler_Vehiculos.Models.Usuarios.Clientes;
using Alquiler_Vehiculos.Repositories.Reservas;
using Alquiler_Vehiculos.Services.Reservas;
using Alquiler_Vehiculos.Tests.Unit.Cache;
using CSharpFunctionalExtensions;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Alquiler_Vehiculos.Tests.Unit.Reservas;

/// <summary>
/// Pruebas unitarias de <see cref="ReservaNoPresentadoService"/> (RF-39, CU-13).
/// </summary>
[TestFixture]
[Category("Unit")]
public class ReservaNoPresentadoServiceTests {
    private static readonly DateTime Ahora = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task ProcesarNoPresentadosAsync_ConfirmadasSuperadas24h_MarcaNoPresentado() {
        var repo = new Mock<IReservaRepository>();
        var reservaSvc = new Mock<IReservaService>();
        var reloj = new FakeTimeProvider(new DateTimeOffset(Ahora));
        var clienteId = Guid.NewGuid();
        var reserva = new Reserva {
            Id = Guid.NewGuid(),
            Codigo = "RES-NP-1",
            ClienteId = clienteId,
            Cliente = new Cliente {
                Id = clienteId,
                Nombre = "Ana",
                Apellidos = "García",
                Email = "ana@test.local",
                Telefono = "600111222",
                FechaNacimiento = new DateOnly(1990, 5, 10),
                Dni = "12345678Z",
                Activo = true
            },
            VehiculoId = "veh-1",
            FechaRecogida = Ahora.AddHours(-30),
            FechaDevolucion = Ahora.AddDays(2),
            Estado = EstadoReserva.Confirmada,
            PrecioTotal = 150m
        };

        repo.Setup(r => r.FindConfirmadasNoPresentadasAsync(Ahora.AddHours(-24))).ReturnsAsync([reserva]);
        reservaSvc.Setup(s => s.MarcarNoPresentadoAsync(reserva.Id, null))
            .ReturnsAsync(Result.Success<ReservaResponseDto, DomainError>(new ReservaResponseDto(
                reserva.Id, reserva.Codigo, reserva.ClienteId, "Ana García", "veh-1", null,
                reserva.FechaRecogida, reserva.FechaDevolucion, null, null, EstadoReserva.NoPresentado,
                150m, "EUR", null, null, Ahora, [], [])));

        var sut = new ReservaNoPresentadoService(
            repo.Object, reservaSvc.Object, reloj, NullLogger<ReservaNoPresentadoService>.Instance);

        var procesadas = await sut.ProcesarNoPresentadosAsync();

        procesadas.Should().Be(1);
        reservaSvc.Verify(s => s.MarcarNoPresentadoAsync(reserva.Id, null), Times.Once);
    }
}
