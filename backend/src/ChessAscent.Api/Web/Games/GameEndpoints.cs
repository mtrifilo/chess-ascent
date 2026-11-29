using System.Security.Claims;
using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ChessAscent.Api.Web.Games;

/// <summary>
/// Listing games, creating a game, reading it, playing a move in it, and
/// resigning it, for the signed-in player's own games only. Against the computer, one request plays the
/// player's move and the computer's reply.
/// </summary>
/// <remarks>
/// <para>
/// Each endpoint is in a file of its own, named after what it does
/// (GameEndpoints.List.cs, .Create.cs, .Read.cs, .Moves.cs, .Resign.cs and
/// .Hints.cs), whose remarks list the answers it can get. This file maps the
/// routes and holds what the handlers share.
/// </para>
/// </remarks>
// LEARN: `partial` lets one class be written across several files, which the
// compiler joins into a single class: each endpoint lives in a file of its
// own, such as GameEndpoints.Hints.cs, and shares this file's private
// helpers, such as PlayerId and NotFoundProblem, without making them visible
// to the rest of the project. Java has no counterpart; a Java class is one
// file, and sharing private helpers between two classes means widening them
// to package-private.
public static partial class GameEndpoints
{
    /// <summary>The detail of the 404 for a game that does not exist or belongs to another player.</summary>
    public const string GameNotFoundDetail = "There is no game with this id.";

    /// <summary>The detail of the 409 for a move in a game that is over.</summary>
    public const string GameFinishedDetail = "The game is over, so no more moves can be played.";

    /// <summary>
    /// The detail of the 503 for a game the computer did not create, or a
    /// move it did not reply to. Nothing was saved, and the same request can
    /// be sent again.
    /// </summary>
    public const string OpponentUnavailableDetail =
        "The computer did not make its move, so nothing was saved. Send the same request again to try once more.";

    // The keys validation reports errors under: each property's path in C#.
    private const string OpponentStrengthField = nameof(CreateGameRequest.Opponent) + "." + nameof(OpponentRequest.Strength);
    private const string UciField = nameof(PlayMoveRequest.Uci);

    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // LEARN: Settings made on a route group apply to every endpoint
        // mapped on it, now or later. RequireAuthorization here does what
        // .requestMatchers("/games/**").authenticated() does in a Spring
        // SecurityFilterChain: no endpoint below runs for a caller who is not
        // signed in, and one added later cannot forget the rule. The
        // authorization middleware answers 401 before the handler or any
        // filter runs. AddEndpointFilter wraps each endpoint's handler in
        // SavedGameFaultFilter, and ProducesProblem adds the 401 to each
        // endpoint's entry in the OpenAPI document.
        var games = endpoints.MapGroup("/games")
            .RequireAuthorization()
            .AddEndpointFilter<SavedGameFaultFilter>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // The document learns 200, 201 and 400 from each handler's return
        // type. The rest are declared here: ProblemHttpResult carries its
        // status as a value, so its type says nothing about which statuses
        // a handler uses. 403 is the refusal of cross-site requests, which
        // comes from middleware (see CrossSiteRequests) and applies to every
        // POST.
        games.MapGet("", ListAsync)
            .AddOpenApiOperationTransformer(DescribeStatusAsGameProgress);
        games.MapPost("", CreateAsync)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        // LEARN: {id:guid} is a route constraint: the route matches only when
        // that segment parses as a GUID, so /games/abc is an unknown path
        // (404) rather than a request whose id failed to bind (400). In
        // Spring MVC, /games/{id} with a UUID parameter matches /games/abc and
        // then fails the conversion with 400; only a regular expression for
        // the whole UUID in the path pattern makes it a 404. The handler's
        // parameter of the same name receives the parsed Guid.
        games.MapGet("/{id:guid}", GetAsync)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError);
        games.MapPost("/{id:guid}/moves", PlayMoveAsync)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        games.MapPost("/{id:guid}/resign", ResignAsync)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // The handler never returns the 400 itself: validation refuses a
        // body without a half-move number before the handler runs.
        games.MapPost("/{id:guid}/hints", GiveHintAsync)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }

    // A computer game the computer cannot play on is broken, as it is for a
    // move (see ComputerMoves.UnplayableReason).
    private static void RefuseUnplayableComputerGame(SavedGame game, IChessGame board, IChessRules rules)
    {
        if (ComputerMoves.UnplayableReason(game, board, rules) is { } reason)
        {
            throw new ComputerGameFaultException(game.Id, reason);
        }
    }

    // The group requires a signed-in player, and the session cookie Identity
    // issues always carries the account id, so a missing one is a bug here
    // rather than something to answer.
    private static string PlayerId(ClaimsPrincipal principal, UserManager<IdentityUser> users) =>
        users.GetUserId(principal)
        ?? throw new InvalidOperationException("The signed-in player's session carries no account id.");

    // A validation problem in the shape AddValidation gives its own: one
    // message under one field.
    private static ValidationProblem FieldProblem(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static ProblemHttpResult NotFoundProblem() =>
        TypedResults.Problem(GameNotFoundDetail, statusCode: StatusCodes.Status404NotFound);

    private static ProblemHttpResult FinishedProblem() =>
        TypedResults.Problem(GameFinishedDetail, statusCode: StatusCodes.Status409Conflict);

    // The details are in the log, written where the fault was found, and
    // the answer says nothing of them. SavedGameFaultFilter answers with it
    // too.
    internal static ProblemHttpResult ServerFaultProblem() =>
        TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError);

    // 503 rather than another 4xx or 5xx: the request was right and the
    // server is not broken, but a service it depends on gave no answer this
    // time, and the same request may succeed when sent again.
    private static ProblemHttpResult OpponentUnavailableProblem() =>
        TypedResults.Problem(OpponentUnavailableDetail, statusCode: StatusCodes.Status503ServiceUnavailable);
}
