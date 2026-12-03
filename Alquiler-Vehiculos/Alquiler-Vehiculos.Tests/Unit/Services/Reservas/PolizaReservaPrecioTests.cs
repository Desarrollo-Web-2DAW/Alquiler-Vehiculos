using Alquiler_Vehiculos.Enums;
using Alquiler_Vehiculos.Services.Reservas;
using FluentAssertions;

namespace Alquiler_Vehiculos.Tests.Unit.Services.Reservas;

[TestFixture]
[Category("Unit")]
public class PolizaReservaPrecioTests {
    [TestCase("Básica", 0, 150)]
    [TestCase("Cobertura ampliada", 7, 171)]
    public void Calcular_PolizaContratada_GeneraUnaSolaLineaConLosDiasDelAlquiler(string nombre, int tarifa, int total) {
        // Arrange
        var inicio = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
        var fin = inicio.AddDays(3);

        // Act
        var resultado = ReservaPrecioCalculator.Calcular(
            new DateOnly(1995, 5, 10), inicio, fin, "Vehículo", 50m, nombre, tarifa);

        // Assert
        resultado.IsSuccess.Should().BeTrue();
        var poliza = resultado.Value.Lineas.Where(l => l.Tipo == TipoLineaReserva.Poliza).Should().ContainSingle().Which;
        poliza.Concepto.Should().Be(nombre);
        poliza.Cantidad.Should().Be(3);
        poliza.PrecioUnitario.Should().Be(tarifa);
        poliza.Subtotal.Should().Be(3m * tarifa);
        resultado.Value.PrecioTotal.Should().Be(total);
        resultado.Value.PrecioTotal.Should().Be(resultado.Value.Lineas.Sum(l => l.Subtotal));
    }
}
