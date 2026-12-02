using Alquiler_Vehiculos.Dto.Pagos;

namespace Alquiler_Vehiculos.Mappers.Pago;

public static class PagoMapper {
    public static PagoResponseDto ToDto(this Models.Pagos.Pago pago) => new(
        pago.Id,
        pago.ReservaId,
        pago.Importe,
        pago.ImporteReembolsado,
        pago.Divisa,
        pago.Estado,
        pago.Fecha,
        pago.MarcaTarjeta,
        pago.UltimosCuatroDigitos,
        pago.ReferenciaPasarela,
        pago.MotivoRechazo
        );
}