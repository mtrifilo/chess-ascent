using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <remarks>
/// <para>
/// Resigning a game takes no body and answers 200 with the game as reading
/// it then gives, finished as a win for the other side; 401; 403 when a
/// page on another origin started the request; 404 when the player has no
/// game with that id; 409 with <see cref="GameFinishedDetail"/> when the
/// game is already over, however it ended; and 500 when the game is still
/// being played but its saved form is broken. In every case but 200 nothing
/// is saved, apart from the 500 for a game found broken only when it is read
/// back after the resignation (see <see cref="ResignGame.RunAsync"/>). It
/// works whoever's turn it is, so it takes no half-move number,
/// and resigning again is safe: the second request gets the 409. How a
/// resignation and a move sent at the same moment are ordered is in
/// <see cref="ISavedGames.ResignAsync"/>.
/// </para>
/// </remarks>
public static partial class GameEndpoints
{
    /// <summary>
    /// Resigns one of the signed-in player's games: it ends as a win for the
    /// other side, by resignation, whoever's turn it is, and the answer is the
    /// game as reading it then gives.
    /// </summary>
    private static async Task<Results<Ok<GameResponse>, ProblemHttpResult>> ResignAsync(
        Guid id,
        ClaimsPrincipal principal,
        UserManager<IdentityUser> users,
        ResignGame resignGame,
        CancellationToken cancellationToken) =>
        (await resignGame.RunAsync(PlayerId(principal, users), id, cancellationToken)) switch
        {
            ResignationSaved resigned => TypedResults.Ok(GameMapping.ToResponse(resigned.Game, resigned.Board)),
            GameNotFound => NotFoundProblem(),
            GameFinished => FinishedProblem(),
            GameFault => ServerFaultProblem(),
        };
}
