using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <remarks>
/// <para>
/// Reading a game answers 200, 401, 404, or 500 when its saved form is
/// broken (see SavedGameBoards.TryRebuildBoard), a finished game included.
/// </para>
/// </remarks>
public static partial class GameEndpoints
{
    /// <summary>One of the signed-in player's games.</summary>
    private static async Task<Results<Ok<GameResponse>, ProblemHttpResult>> GetAsync(
        Guid id,
        ClaimsPrincipal principal,
        UserManager<IdentityUser> users,
        ReadGame readGame,
        CancellationToken cancellationToken) =>
        (await readGame.RunAsync(PlayerId(principal, users), id, cancellationToken)) switch
        {
            GameFound found => TypedResults.Ok(GameMapping.ToResponse(found.Game, found.Board)),
            GameNotFound => NotFoundProblem(),
            GameFault => ServerFaultProblem(),
        };
}
