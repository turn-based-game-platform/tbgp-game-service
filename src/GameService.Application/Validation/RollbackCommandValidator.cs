using FluentValidation;
using TurnBasedGame.GameService.Application.Commands.Rollback;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class RollbackCommandValidator : AbstractValidator<RollbackCommand>
{
    public RollbackCommandValidator()
    {
        RuleFor(x => x.TargetStepNumber)
            .GreaterThanOrEqualTo(GameSession.StartStepNumber).WithMessage("The target step is before the game began.");
    }
}
