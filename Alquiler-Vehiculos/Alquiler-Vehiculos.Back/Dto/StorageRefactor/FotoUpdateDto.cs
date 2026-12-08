using Alquiler_Vehiculos.Models.Storage;

namespace Alquiler_Vehiculos.Dto.StorageRefactor;

public record FotoUpdateDto(IFormFile? Archivo, string FolderName, Foto FotoAntigua);