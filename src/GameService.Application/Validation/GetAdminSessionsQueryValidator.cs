using FluentValidation;
using Platform.Shared.Validation;
using TurnBasedGame.GameService.Application.Queries.GetAdminSessions;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class GetAdminSessionsQueryValidator : AbstractValidator<GetAdminSessionsQuery>
{
    public GetAdminSessionsQueryValidator()
    {
        Include(new OffsetPageRules<GetAdminSessionsQuery>(x => x.Page, GameLists.AdminSessionSorts));

        // A bare number binds to the enum whether it names a member or not.
        RuleFor(x => x.Status).IsInEnum();
    }
}
