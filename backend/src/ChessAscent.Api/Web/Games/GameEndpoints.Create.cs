using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Domain.Opponents;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <remarks>
/// <para>
/// The answers creating a game can get: 201 with the game, which already
/// holds the computer's first move when the player has Black; 400 with a
/// validation problem when a field is missing, under
/// <c>Opponent.Strength</c> when the strength is not one the computer offers
/// or is given for an opponent of kind <c>none</c>, and a plain 400 problem
/// when the body cannot be read; 401; 403 when a page on another origin
/// started the request; 500 when what the computer answered means the server
/// is at fault (see <see cref="GameFault"/>); and 503 with <see cref="OpponentUnavailableDetail"/> when
/// the computer did not make its first move. In every case but 201 no game
/// is created.
/// </para>
/// </remarks>
public static partial class GameEndpoints
{
    // The key validation reports a strength's errors under: the property's
    // path in C#.
    private const string OpponentStrengthField = nameof(CreateGameRequest.Opponent) + "." + nameof(OpponentRequest.Strength);

    /// <summary>The validation message for a strength the computer does not play at.</summary>
    public static readonly string UnofferedStrengthMessage =
        $"The computer plays at one of these strengths: {string.Join(", ", OpponentStrengths.Offered)}.";

    /// <summary>The validation message for a strength given for an opponent of kind none.</summary>
    public const string StrengthWithoutComputerMessage =
        "Only the computer has a strength. Leave it out when the opponent is none.";

    /// <summary>
    /// Starts a game for the signed-in player from the standard starting
    /// position, with the computer's first move already played when the
    /// player has Black.
    /// </summary>
    // LEARN: Results<Created<GameResponse>, ValidationProblem,
    // ProblemHttpResult> says this handler returns exactly one of those three
    // results. It is a sealed generic class with an implicit conversion from
    // each of its type arguments, so each `return` hands back a plain Created,
    // ValidationProblem or ProblemHttpResult and the compiler wraps it, while
    // returning any other result type is a compile error. Spring's
    // ResponseEntity<?> would accept anything and say nothing. Most type
    // arguments also describe their own response to the OpenAPI generator
    // (201 with a GameResponse, 400 with validation errors), so the signature
    // is most of the documentation; see MapGameEndpoints for the rest.
    private static async Task<Results<Created<GameResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateGameRequest request,
        ClaimsPrincipal principal,
        UserManager<IdentityUser> users,
        CreateGame createGame,
        CancellationToken cancellationToken)
    {
        if (StrengthProblem(request.Opponent) is { } message)
        {
            return FieldProblem(OpponentStrengthField, message);
        }

        var playerId = PlayerId(principal, users);

        // Validation has refused a missing side and a missing kind, so both have values.
        var playerSide = request.PlayerSide!.Value;
        var opponent = ChosenOpponent(request.Opponent);

        return (await createGame.RunAsync(playerId, playerSide, opponent, cancellationToken)) switch
        {
            GameCreated created => TypedResults.Created(
                $"/games/{created.Game.Id}", GameMapping.ToResponse(created.Game, created.Board)),
            OpponentUnavailable => OpponentUnavailableProblem(),
            GameFault => ServerFaultProblem(),
        };
    }

    // A strength the computer does not offer, or one given for no computer,
    // is refused before any engine is asked.
    private static string? StrengthProblem(OpponentRequest opponent) => opponent switch
    {
        { Kind: OpponentKind.None, Strength: not null } => StrengthWithoutComputerMessage,
        { Kind: OpponentKind.Computer, Strength: int strength } when !OpponentStrengths.IsOffered(strength) => UnofferedStrengthMessage,
        _ => null,
    };

    // The JSON converter refuses numbers, and reads a comma-separated list of
    // names as the members combined bit by bit (see JsonServices). With
    // OpponentKind's two members, 0 and 1, every value it can produce is a
    // named member, so the unnamed-value check (CS8524, which the game
    // store's WinFor explains) is switched off here. A third member would make "computer,<new>" an
    // unnamed value that throws, and would need Enum.IsDefined refused with
    // 400 before this switch.
#pragma warning disable CS8524
    private static Opponent ChosenOpponent(OpponentRequest opponent) => opponent.Kind!.Value switch
    {
        OpponentKind.None => Opponent.None,
        OpponentKind.Computer => Opponent.Computer(opponent.Strength ?? OpponentRequest.DefaultStrength),
    };
#pragma warning restore CS8524
}
