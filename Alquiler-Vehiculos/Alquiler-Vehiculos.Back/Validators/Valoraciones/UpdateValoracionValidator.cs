using Alquiler_Vehiculos.Dto.Valoraciones;
using FluentValidation;

namespace Alquiler_Vehiculos.Validators.Valoraciones;

/// <summary>
/// Valida los datos de entrada para actualizar una valoración.
/// </summary>
/// <remarks>
/// Exige una puntuación entre 1 y 5 y un texto obligatorio
/// de entre 2 y 500 caracteres.
/// </remarks>
public class UpdateValoracionValidator : AbstractValidator<UpdateValoracionDto>
{
    /// <summary>
    /// Inicializa las reglas de validación de la puntuación
    /// y el texto de la valoración.
    /// </summary>
    public UpdateValoracionValidator()
    {
        RuleFor(v => v.Puntuacion)
            .InclusiveBetween(1, 5)
            .WithMessage("La puntuación debe estar comprendida entre 1 y 5.");

        RuleFor(v => v.Texto)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("El texto no puede estar vacío.")
            .MinimumLength(2)
            .WithMessage("El texto no puede tener menos de 2 caracteres.")
            .MaximumLength(500)
            .WithMessage("El texto no puede tener más de 500 caracteres.");
    }
}