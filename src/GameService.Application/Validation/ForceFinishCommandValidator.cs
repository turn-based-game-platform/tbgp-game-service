using FluentValidation;
using TurnBasedGame.GameService.Application.Commands.ForceFinish;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class ForceFinishCommandValidator : AbstractValidator<ForceFinishCommand>
{
    public ForceFinishCommandValidator()
    {
        RuleFor(x => x.EndKind)
            .IsInEnum().WithMessage("End kind must be Aborted, Draw or Decided.");

        RuleFor(x => x.WinnerId)
            .NotNull().When(x => x.EndKind == GameEndKind.Decided)
            .WithMessage("A decided outcome needs the winner.");

        RuleFor(x => x.WinnerId)
            .Null().When(x => x.EndKind != GameEndKind.Decided)
            .WithMessage("Only a decided outcome names a winner.");
    }
}
