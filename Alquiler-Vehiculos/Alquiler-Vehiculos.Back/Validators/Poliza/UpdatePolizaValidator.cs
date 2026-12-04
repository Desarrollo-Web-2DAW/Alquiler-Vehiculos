using Alquiler_Vehiculos.Dto.Poliza;
using FluentValidation;

namespace Alquiler_Vehiculos.Validators.Poliza;

/// <summary>
/// Valida los datos de entrada para actualizar una póliza.
/// </summary>
public class UpdatePolizaValidator : AbstractValidator<UpdatePolizaDto> {
    
    /// <summary>Define las reglas genéricas de actualización de una póliza.</summary>
    public UpdatePolizaValidator() {
        RuleFor(p => p.Nombre)
            .NotEmpty().WithMessage("El nombre no puede estar vacío.")
            .MaximumLength(100).WithMessage("El nombre no puede tener más de 100 caracteres.")
            .MinimumLength(2).WithMessage("El nombre no puede tener menos de 2 caracteres.");

        RuleFor(p => p.Descripcion)
            .NotEmpty().WithMessage("La descripción no puede estar vacía.")
            .MaximumLength(500).WithMessage("La descripción no puede tener más de 500 caracteres.");

        RuleFor(p => p.IncrementoDiario)
            .GreaterThanOrEqualTo(0).WithMessage("El incremento diario no puede ser negativo.");
    }
}