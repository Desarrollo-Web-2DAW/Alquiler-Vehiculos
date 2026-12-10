using Alquiler_Vehiculos.Dto.Pagos;
using Alquiler_Vehiculos.Models.Pagos;

namespace Alquiler_Vehiculos.Mappers.Pagos;

public static class PagoMapper {
    public static PagoResponseDto ToDto(this Pago pago) => new(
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
