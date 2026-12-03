using Alquiler_Vehiculos.Dto.Catalogo_Vehiculos.Vehiculo;
using Alquiler_Vehiculos.Dto.Reserva.Extra;
using FluentValidation;

namespace Alquiler_Vehiculos.Validators.Extra;

/// <summary>
/// Valida los datos de entrada para crear un extra.
/// </summary>
public class CreateExtraValidator : AbstractValidator<CreateExtraDto>
{
    public CreateExtraValidator()
    {
        //NotEmpty ya cubre NotNull
        RuleFor(v => v.Nombre)
            .NotEmpty().WithMessage("El nombre es obligatorio.")
            .MinimumLength(2).WithMessage("El nombre debe tener al menos 2 caracteres.")
            .MaximumLength(100).WithMessage("El nombre no puede superar los 100 caracteres.");

        RuleFor(v => v.Descripción)
            .NotEmpty().WithMessage("La descripción es obligatoria.")
            .MinimumLength(2).WithMessage("La descripción debe tener al menos 2 caracteres.")
            .MaximumLength(300).WithMessage("La descripción no puede superar los 300 caracteres.");
    }
}