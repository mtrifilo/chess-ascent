using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <remarks>
/// <para>
/// The answers a hint request can get, so the game screen can react to each:
/// 200 with the hint; 400 with a validation problem under
/// <c>HalfMoveNumber</c> when that is missing, and a plain 400 problem when
/// the body cannot be read; 415 when its content type is not JSON; 401; 403
/// when a page on another origin started the request; 404 when the player
/// has no game with that id; 422 with <see cref="HintWithoutComputerDetail"/>
/// when nobody plays the other side, since only games against the computer
/// get hints; 409 with <see cref="HintGameFinishedDetail"/> when the game is
/// over; 409 with <see cref="HintConflictDetail"/> when the half-move number
/// is not the game's next one, or a move was saved while the hint was being
/// found; 500 when the game's saved form is broken, it is saved with the
/// computer to move, or what the hint engine answered means the server is
/// at fault; and 503 with <see cref="HintUnavailableDetail"/> when the hint
/// engine gave no move.
/// </para>
/// <para>
/// The answers follow a move's: both 409s mean the game is not where the
/// screen thought, and the screen loads it again; a 503 can be sent again
/// unchanged. The 422, like a move's, means the request can never succeed as
/// it is: a game without the computer never gets a hint. The computer's turn
/// is a 500 rather than a refusal the screen could act on, as it is for a
/// move: the computer's reply is saved with the player's move, so no request
/// finds a game on the computer's turn unless what is saved is broken.
/// </para>
/// <para>
/// A hint is never played, and is never stored. The game counts the
/// positions in which it gave one (see <see cref="ISavedGames.CountHintAsync"/>),
/// so asking again in the same position, after a reload or a double click,
/// gets the same answer and is not counted again. Only a 200 counts.
/// </para>
/// </remarks>
public static partial class GameEndpoints
{
    /// <summary>The detail of the 422 for a hint in a game in which nobody plays the other side.</summary>
    public const string HintWithoutComputerDetail = "Hints are given only in games against the computer.";

    /// <summary>The detail of the 409 for a hint in a game that is over.</summary>
    public const string HintGameFinishedDetail = "The game is over, so there is no hint to give.";

    /// <summary>
    /// The detail of the 409 for a hint whose half-move number is not the
    /// game's next one, or in a game in which a move was saved while the hint
    /// was being found.
    /// </summary>
    public const string HintConflictDetail =
        "No hint was given: the game is not where the request expected it, because a move was saved or the half-move number is not the game's next one. Load the game to see where it stands.";

    /// <summary>
    /// The detail of the 503 for a hint the hint engine did not find. Nothing
    /// was recorded, and the same request can be sent again.
    /// </summary>
    public const string HintUnavailableDetail =
        "No hint could be found this time, so nothing was recorded. Send the same request again to try once more.";

    /// <summary>
    /// The hint engine's best move in one of the signed-in player's games
    /// against the computer, on the player's turn, without playing it.
    /// </summary>
    private static async Task<Results<Ok<HintResponse>, ProblemHttpResult>> GiveHintAsync(
        Guid id,
        HintRequest request,
        ClaimsPrincipal principal,
        UserManager<IdentityUser> users,
        GiveHint giveHint,
        CancellationToken cancellationToken)
    {
        var playerId = PlayerId(principal, users);

        // Validation has refused a missing number.
        var halfMoveNumber = request.HalfMoveNumber!.Value;

        return (await giveHint.RunAsync(playerId, id, halfMoveNumber, cancellationToken)) switch
        {
            HintGiven given => TypedResults.Ok(new HintResponse(given.Move.From.ToString(), given.Move.To.ToString())),
            GameNotFound => NotFoundProblem(),
            HintWithoutComputer => TypedResults.Problem(
                HintWithoutComputerDetail, statusCode: StatusCodes.Status422UnprocessableEntity),
            GameFinished => HintFinishedProblem(),
            HalfMoveConflict => HintConflictProblem(),
            HintUnavailable => HintUnavailableProblem(),
            GameFault => ServerFaultProblem(),
        };
    }

    private static ProblemHttpResult HintFinishedProblem() =>
        TypedResults.Problem(HintGameFinishedDetail, statusCode: StatusCodes.Status409Conflict);

    private static ProblemHttpResult HintConflictProblem() =>
        TypedResults.Problem(HintConflictDetail, statusCode: StatusCodes.Status409Conflict);

    // 503 for the reason a move's is: the request was right, but the hint
    // engine gave no answer this time.
    private static ProblemHttpResult HintUnavailableProblem() =>
        TypedResults.Problem(HintUnavailableDetail, statusCode: StatusCodes.Status503ServiceUnavailable);
}
