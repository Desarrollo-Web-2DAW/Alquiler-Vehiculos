using Alquiler_Vehiculos.Dto.Reservas.Extra;
using FluentValidation;

namespace Alquiler_Vehiculos.Validators.Reservas.Extra;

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

        RuleFor(v => v.PrecioBaseDia)
            .GreaterThan(0)
            .WithMessage("El precio debe ser mayor que cero.")
            .LessThanOrEqualTo(99999999.99m)
            .WithMessage("El precio supera el máximo permitido.");
    }
}