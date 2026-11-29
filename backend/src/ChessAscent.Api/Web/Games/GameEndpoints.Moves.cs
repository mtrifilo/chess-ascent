using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using ChessAscent.Chess;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <remarks>
/// <para>
/// The answers a move can get, so the game screen can react to each:
/// 200 with the game after the move, and after the computer's reply when it
/// has one; 400 with a validation problem under <c>Uci</c> when the text is
/// missing, longer than <see cref="PlayMoveRequest.UciLength"/> or not a UCI
/// move, or under <c>HalfMoveNumber</c> when that is missing, and a plain 400
/// problem when the body is missing, is not valid JSON, or is JSON of another
/// shape; 415 when its content type is not JSON; 401 when nobody is
/// signed in; 403 when a page on another origin started the request (see
/// CrossSiteRequests); 404 when the player has no game with that id; 409 with
/// <see cref="GameFinishedDetail"/> when the game is over; 409 with
/// <see cref="MoveConflictDetail"/> when the half-move number is not the
/// game's next one, or another request saved a move first; 422 when the move
/// is not legal in the position; 500 when the game is still being played but
/// its saved form is broken (see SavedGameBoards.TryRebuildBoard), or it is a
/// computer game that cannot be played on, because of what is saved or of
/// what the computer answered (see <see cref="GameFault"/>);
/// and 503 with
/// <see cref="OpponentUnavailableDetail"/> when the computer did not reply.
/// In every case but 200 nothing is saved, the player's move included.
/// </para>
/// <para>
/// Both 409s mean the game is no longer where the request found it, and the
/// screen answers both by loading the game again. A 503 means nothing has
/// changed, and the screen may send the same move, with the same half-move
/// number, again. Sending a move again is always safe: either it was not
/// saved and is played now, or it was, and its half-move number is taken
/// (409 with the conflict detail) or the game has ended (409 with the
/// finished detail). That is also every answer a double click's second
/// request can get.
/// </para>
/// </remarks>
public static partial class GameEndpoints
{
    /// <summary>The detail of the 422 for a well-formed move that is not legal in the position.</summary>
    public const string IllegalMoveDetail = "That move is not legal in this position.";

    /// <summary>
    /// The detail of the 409 for a move whose half-move number is not the
    /// game's next one, or that another request's move got to first.
    /// </summary>
    public const string MoveConflictDetail =
        "This move was not saved: the game is not where the request expected it, because another move was saved first or the half-move number is not the game's next one. Load the game to see where it stands.";

    /// <summary>The validation message for text that is not a move in UCI form.</summary>
    public const string MalformedMoveMessage = "Not a move in UCI form, such as e2e4 or e7e8q.";

    // The key validation reports the move's errors under: the property's
    // path in C#.
    private const string UciField = nameof(PlayMoveRequest.Uci);

    /// <summary>
    /// Plays one move in one of the signed-in player's games, then the
    /// computer's reply when it has the other side, and answers with the game
    /// after them.
    /// </summary>
    // LEARN: The CancellationToken parameter is bound to the request's
    // HttpContext.RequestAborted, which is cancelled when the client goes
    // away, for instance when the browser tab is closed. A Spring MVC
    // handler is given no such signal: a client that has gone is usually
    // noticed only when the response is written. Here the same token is
    // passed through the use case to every call that waits: the database
    // queries, the opponent, and through it the wait for a free engine
    // process and for the engine's answer on its standard output. A
    // cancelled request stops at whichever wait it has reached with an
    // OperationCanceledException, which skips the save; and if the
    // cancellation comes just after the computer has answered, the save
    // refuses to begin (see ISavedGames.AppendMovesAsync).
    private static async Task<Results<Ok<GameResponse>, ValidationProblem, ProblemHttpResult>> PlayMoveAsync(
        Guid id,
        PlayMoveRequest request,
        ClaimsPrincipal principal,
        UserManager<IdentityUser> users,
        PlayMove playMove,
        CancellationToken cancellationToken)
    {
        var playerId = PlayerId(principal, users);

        // Validation has refused a missing number.
        var halfMoveNumber = request.HalfMoveNumber!.Value;

        return (await playMove.RunAsync(playerId, id, request.Uci, halfMoveNumber, cancellationToken)) switch
        {
            MoveSaved saved => TypedResults.Ok(GameMapping.ToResponse(saved.Game, saved.Board)),
            GameNotFound => NotFoundProblem(),
            GameFinished => FinishedProblem(),
            HalfMoveConflict => ConflictProblem(),
            MalformedMove => FieldProblem(UciField, MalformedMoveMessage),
            IllegalMove => TypedResults.Problem(IllegalMoveDetail, statusCode: StatusCodes.Status422UnprocessableEntity),
            OpponentUnavailable => OpponentUnavailableProblem(),
            GameFault => ServerFaultProblem(),
        };
    }

    private static ProblemHttpResult ConflictProblem() =>
        TypedResults.Problem(MoveConflictDetail, statusCode: StatusCodes.Status409Conflict);
}
