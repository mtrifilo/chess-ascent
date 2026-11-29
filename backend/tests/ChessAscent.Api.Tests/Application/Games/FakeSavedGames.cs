using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Tests.Application.Games;

/// <summary>
/// Saved games held in memory, for the use cases' tests: it records every
/// call it gets, and answers as the test sets it up. Any call the test has
/// not set up an answer for fails the test.
/// </summary>
/// <param name="events">
/// Where each call is written down by name, in order. A test that passes the
/// same list to its fake opponent sees the order of the calls to both.
/// </param>
internal sealed class FakeSavedGames(List<string>? events = null) : ISavedGames
{
    public const string Create = "create";

    /// <summary>The id of every game this creates.</summary>
    public static readonly Guid CreatedId = Guid.Parse("01938a4c-0000-7000-8000-000000000001");

    /// <summary>The creation and update time of every game this creates.</summary>
    public static readonly DateTimeOffset CreatedAt = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Every call so far, by name, oldest first.</summary>
    public List<string> Events { get; } = events ?? [];

    /// <summary>The arguments of every call to <see cref="CreateAsync"/>, oldest first.</summary>
    public List<CreateCall> Created { get; } = [];

    /// <summary>Records the call and returns the game as it would be saved.</summary>
    public Task<SavedGame> CreateAsync(
        string ownerId,
        Side playerSide,
        Opponent opponent,
        string startingFen,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken)
    {
        Events.Add(Create);
        Created.Add(new CreateCall(ownerId, playerSide, opponent, startingFen, [.. moves], statusAfter));
        return Task.FromResult(new SavedGame(
            CreatedId,
            playerSide,
            opponent,
            startingFen,
            statusAfter is Ongoing ? GameProgress.Ongoing : GameProgress.Finished,
            Result: null,
            EndReason: null,
            CreatedAt,
            CreatedAt,
            HintCount: 0,
            [.. moves],
            MovesNumberedInOrder: true));
    }

    public Task<SavedGame?> LoadAsync(string ownerId, Guid gameId, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The game was not expected to be loaded.");

    public Task<GameSummaryPage> ListAsync(
        string ownerId, GameProgress status, GameListCursor? after, int pageSize, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The games were not expected to be listed.");

    public Task<AppendResult> AppendMovesAsync(
        string ownerId,
        Guid gameId,
        int firstHalfMoveNumber,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No moves were expected to be saved.");
}

/// <summary>One call to <see cref="FakeSavedGames.CreateAsync"/>.</summary>
internal sealed record CreateCall(
    string OwnerId,
    Side PlayerSide,
    Opponent Opponent,
    string StartingFen,
    IReadOnlyList<PlayedMove> Moves,
    GameStatus StatusAfter);
