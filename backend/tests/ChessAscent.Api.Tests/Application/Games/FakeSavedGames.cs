using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Tests.Application.Games;

/// <summary>
/// Saved games held in memory, for the use cases' tests: it records every
/// call it gets in <see cref="Events"/>, and answers as the test sets it up.
/// </summary>
/// <remarks>
/// Every call succeeds unless the test says otherwise: a create saves the
/// game, a load finds <see cref="Stored"/> (nothing when it is unset), a
/// list returns <see cref="Page"/>, an append saves the moves, a hint is
/// counted, and a resignation resigns <see cref="Stored"/>. So a test that a
/// path saves nothing checks <see cref="Events"/>, not the result.
/// </remarks>
/// <param name="events">
/// Where each call is written down by name, in order. A test that passes the
/// same list to its fake opponent sees the order of the calls to both.
/// </param>
internal sealed class FakeSavedGames(List<string>? events = null) : ISavedGames
{
    public const string Create = "create";
    public const string Load = "load";
    public const string List = "list";
    public const string Append = "append";
    public const string CountHint = "count hint";
    public const string Resign = "resign";

    /// <summary>The update time every resignation this answers by default saves.</summary>
    public static readonly DateTimeOffset ResignedAt = new(2026, 11, 28, 14, 0, 0, TimeSpan.Zero);

    /// <summary>The update time every append this answers by default saves.</summary>
    public static readonly DateTimeOffset AppendedAt = new(2026, 11, 28, 13, 0, 0, TimeSpan.Zero);

    /// <summary>The id of the account that owns <see cref="Stored"/>.</summary>
    public const string OwnerId = "owner-1";

    /// <summary>The id of every game this creates.</summary>
    public static readonly Guid CreatedId = Guid.Parse("01938a4c-0000-7000-8000-000000000001");

    /// <summary>The creation and update time of every game this creates.</summary>
    public static readonly DateTimeOffset CreatedAt = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Every call so far, by name, oldest first.</summary>
    public List<string> Events { get; } = events ?? [];

    /// <summary>The arguments of every call to <see cref="CreateAsync"/>, oldest first.</summary>
    public List<CreateCall> Created { get; } = [];

    /// <summary>
    /// The one game held, which belongs to <see cref="OwnerId"/>, or
    /// <c>null</c> for none. Only a load by that owner and with its id finds
    /// it, as a load of another account's game finds nothing.
    /// </summary>
    public SavedGame? Stored { get; set; }

    /// <summary>The page every call to <see cref="ListAsync"/> returns.</summary>
    public GameSummaryPage Page { get; set; } = new([], Next: null);

    /// <summary>The arguments of every call to <see cref="AppendMovesAsync"/>, oldest first.</summary>
    public List<AppendCall> Appended { get; } = [];

    /// <summary>
    /// Gives the answer to each append. Unless the test sets it, the moves are
    /// saved, at <see cref="AppendedAt"/>, with a hint count of 2 and the
    /// game ongoing.
    /// </summary>
    public Func<AppendCall, AppendResult> AppendAnswer { get; set; } =
        _ => new MovesAppended(AppendedAt, GameProgress.Ongoing, Result: null, EndReason: null, HintCount: 2);

    /// <summary>The arguments of every call to <see cref="CountHintAsync"/>, oldest first.</summary>
    public List<CountHintCall> HintsCounted { get; } = [];

    /// <summary>Gives the answer to each count of a hint. Unless the test sets it, the hint is counted.</summary>
    public Func<CountHintCall, HintCountResult> CountHintAnswer { get; set; } = _ => new HintCounted();

    /// <summary>The arguments of every call to <see cref="ResignAsync"/>, oldest first.</summary>
    public List<(string OwnerId, Guid GameId)> Resigned { get; } = [];

    /// <summary>
    /// Gives the answer to each resignation. Unless the test sets it,
    /// <see cref="Stored"/> is resigned: finished as a win for the other side,
    /// by resignation, at <see cref="ResignedAt"/>.
    /// </summary>
    public Func<(string OwnerId, Guid GameId), ResignResult>? ResignAnswer { get; set; }

    /// <summary>The arguments of every call to <see cref="ListAsync"/>, oldest first.</summary>
    public List<(string OwnerId, GameProgress Status, GameListCursor? After, int PageSize)> Listed { get; } = [];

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

    public Task<SavedGame?> LoadAsync(string ownerId, Guid gameId, CancellationToken cancellationToken)
    {
        Events.Add(Load);
        return Task.FromResult(ownerId == OwnerId && Stored?.Id == gameId ? Stored : null);
    }

    public Task<GameSummaryPage> ListAsync(
        string ownerId, GameProgress status, GameListCursor? after, int pageSize, CancellationToken cancellationToken)
    {
        Events.Add(List);
        Listed.Add((ownerId, status, after, pageSize));
        return Task.FromResult(Page);
    }

    public Task<AppendResult> AppendMovesAsync(
        string ownerId,
        Guid gameId,
        int firstHalfMoveNumber,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken)
    {
        Events.Add(Append);
        var call = new AppendCall(ownerId, gameId, firstHalfMoveNumber, [.. moves], statusAfter);
        Appended.Add(call);
        return Task.FromResult(AppendAnswer(call));
    }

    public Task<HintCountResult> CountHintAsync(
        string ownerId, Guid gameId, int halfMoveNumber, CancellationToken cancellationToken)
    {
        Events.Add(CountHint);
        var call = new CountHintCall(ownerId, gameId, halfMoveNumber);
        HintsCounted.Add(call);
        return Task.FromResult(CountHintAnswer(call));
    }

    public Task<ResignResult> ResignAsync(string ownerId, Guid gameId, CancellationToken cancellationToken)
    {
        Events.Add(Resign);
        Resigned.Add((ownerId, gameId));
        return Task.FromResult(ResignAnswer?.Invoke((ownerId, gameId)) ?? StoredAsResigned());
    }

    private ResignResult StoredAsResigned()
    {
        var stored = Stored ?? throw new InvalidOperationException("There is no stored game to resign.");
        return new GameResigned(stored with
        {
            Status = GameProgress.Finished,
            Result = stored.PlayerSide == Side.White ? GameResult.BlackWins : GameResult.WhiteWins,
            EndReason = GameEndReason.Resignation,
            UpdatedAt = ResignedAt,
        });
    }
}

/// <summary>One call to <see cref="FakeSavedGames.CreateAsync"/>.</summary>
internal sealed record CreateCall(
    string OwnerId,
    Side PlayerSide,
    Opponent Opponent,
    string StartingFen,
    IReadOnlyList<PlayedMove> Moves,
    GameStatus StatusAfter);

/// <summary>One call to <see cref="FakeSavedGames.AppendMovesAsync"/>.</summary>
internal sealed record AppendCall(
    string OwnerId, Guid GameId, int FirstHalfMoveNumber, IReadOnlyList<PlayedMove> Moves, GameStatus StatusAfter);

/// <summary>One call to <see cref="FakeSavedGames.CountHintAsync"/>.</summary>
internal sealed record CountHintCall(string OwnerId, Guid GameId, int HalfMoveNumber);

/// <summary>Saved games for the use cases' tests, built through the chess interface.</summary>
internal static class SavedGames
{
    /// <summary>The id of every game these build.</summary>
    public static readonly Guid GameId = Guid.Parse("01938a4c-0000-7000-8000-000000000002");

    private static readonly DateTimeOffset Created = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// An ongoing game from the standard starting position with these moves
    /// saved in it, numbered in order, as the store writes them.
    /// </summary>
    public static SavedGame Ongoing(Opponent opponent, Side playerSide, params string[] uciMoves)
    {
        var (moves, _) = GameData.Rules.NewGame().Play(uciMoves);
        return new SavedGame(
            GameId,
            playerSide,
            opponent,
            GameData.StartingFen,
            GameProgress.Ongoing,
            Result: null,
            EndReason: null,
            Created,
            Created.AddMinutes(uciMoves.Length),
            HintCount: 1,
            moves,
            MovesNumberedInOrder: true);
    }

    /// <summary>A game with these moves saved in it as they are, which the chess interface has not checked.</summary>
    public static SavedGame Unchecked(params PlayedMove[] moves) =>
        Ongoing(Opponent.None, Side.White) with { Moves = moves };
}
