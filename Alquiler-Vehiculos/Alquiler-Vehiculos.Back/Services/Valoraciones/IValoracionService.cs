using Alquiler_Vehiculos.Dto.Valoraciones;
using Alquiler_Vehiculos.Errors.Common;
using CSharpFunctionalExtensions;

namespace Alquiler_Vehiculos.Services.Valoraciones;

public interface IValoracionService
{
    Task<Result<ValoracionDto, DomainError>> Create(
        CreateValoracionDto item,
        Guid clienteId);

    Task<Result<ValoracionDto, DomainError>> Update(
        UpdateValoracionDto item,
        Guid key,
        Guid clienteId);

    Task<Result<bool, DomainError>> Delete(
        Guid key,
        Guid clienteId);
}
