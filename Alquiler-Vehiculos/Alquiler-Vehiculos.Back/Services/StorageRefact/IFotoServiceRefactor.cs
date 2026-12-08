using Alquiler_Vehiculos.Dto.StorageRefactor;
using Alquiler_Vehiculos.Models.Storage;
using Alquiler_Vehiculos.Repositories.Common;
using Alquiler_Vehiculos.Services.Common;

namespace Alquiler_Vehiculos.Services.StorageRefact;

public interface IFotoServiceRefactor : ICrudService<FotoCreateDto, FotoUpdateDto, Foto, string>
{
    
}