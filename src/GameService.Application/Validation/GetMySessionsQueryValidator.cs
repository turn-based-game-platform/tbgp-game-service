using FluentValidation;
using Platform.Shared.Validation;
using TurnBasedGame.GameService.Application.Queries.GetMySessions;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class GetMySessionsQueryValidator : AbstractValidator<GetMySessionsQuery>
{
    public GetMySessionsQueryValidator()
    {
        Include(new CursorPageRules<GetMySessionsQuery>(x => x.Page, GameLists.MySessionSorts));

        // A bare number binds to the enum whether it names a member or not.
        RuleFor(x => x.Status).IsInEnum();
    }
}
