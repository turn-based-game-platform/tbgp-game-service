using FluentValidation;
using TurnBasedGame.GameService.Application.Commands.Rollback;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class RollbackCommandValidator : AbstractValidator<RollbackCommand>
{
    public RollbackCommandValidator()
    {
        RuleFor(x => x.TargetStepNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Target step number must be non-negative.");
    }
}
