using FluentValidation;
using Platform.Shared.Validation;
using TurnBasedGame.GameService.Application.Queries.GetSessionHistory;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Validation;

public sealed class GetSessionHistoryQueryValidator : AbstractValidator<GetSessionHistoryQuery>
{
    public GetSessionHistoryQueryValidator()
        => Include(new CursorPageRules<GetSessionHistoryQuery>(x => x.Page, GameLists.TurnSorts));
}
