using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>Rebuilds a saved game's board, refusing a saved game that is broken.</summary>
internal static class SavedGameBoards
{
    /// <summary>
    /// The board for <paramref name="game"/>: its starting position with
    /// every saved move played, through the same checks as live play.
    /// </summary>
    /// <returns>
    /// <see cref="RebuiltBoard"/> with the board; or
    /// <see cref="UnrebuildableGame"/> when the saved game is broken: its
    /// starting position is not a FEN the chess interface accepts, a saved
    /// move is refused, the half-move numbers have a gap, or the game is saved
    /// as ongoing but its moves end it. Every later move in such a game would
    /// be refused, and reloading would not change that. A game saved as
    /// finished on a board that is not over is not broken: a resignation ends
    /// a game the board knows nothing about.
    /// </returns>
    // The stored text is left out of the reason, since nothing bounds what a
    // broken row holds.
    public static BoardRebuild TryRebuildBoard(this SavedGame game, IChessRules rules)
    {
        if (!game.MovesNumberedInOrder)
        {
            return new UnrebuildableGame("its half-move numbers have a gap");
        }

        return rules.Load(game.StartingFen, [.. game.Moves.Select(move => move.Uci)]) switch
        {
            GameLoaded loaded => CheckedAgainstSavedStatus(game, loaded.Game),
            InvalidStartingPosition => new UnrebuildableGame("the starting position is not a FEN the chess interface accepts"),
            InvalidMoveInHistory invalid => new UnrebuildableGame($"half-move {invalid.Index + 1} is {Describe(invalid.Rejection)}"),
        };
    }

    /// <summary>
    /// The board for <paramref name="game"/>, as <see cref="TryRebuildBoard"/>
    /// rebuilds it, for a caller that answers a broken game by throwing.
    /// </summary>
    /// <exception cref="UnrebuildableGameException">
    /// The saved game is broken, for one of the reasons <see cref="TryRebuildBoard"/> lists.
    /// </exception>
    public static IChessGame RebuildBoard(this SavedGame game, IChessRules rules) =>
        game.TryRebuildBoard(rules) switch
        {
            RebuiltBoard rebuilt => rebuilt.Board,
            UnrebuildableGame unrebuildable => throw new UnrebuildableGameException(game.Id, unrebuildable.Reason),
        };

    private static BoardRebuild CheckedAgainstSavedStatus(SavedGame game, IChessGame board) =>
        game.Status == GameProgress.Ongoing && board.Status is not Ongoing
            ? new UnrebuildableGame("it is saved as ongoing, but its moves end it")
            : new RebuiltBoard(board);

    private static string Describe(MoveRejection rejection) => rejection switch
    {
        IllegalMove => "illegal",
        MalformedMove => "not a UCI move",
        GameAlreadyOver => "after the end of the game",
    };
}

/// <summary>The outcome of <see cref="SavedGameBoards.TryRebuildBoard"/>.</summary>
internal union BoardRebuild(RebuiltBoard, UnrebuildableGame)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The saved game's board, rebuilt.</summary>
/// <param name="Board">The board, with every saved move played.</param>
internal readonly record struct RebuiltBoard(IChessGame Board);

/// <summary>
/// The saved game is broken, so the chess interface cannot rebuild it. That
/// is a fault on the server, not something the player did.
/// </summary>
/// <param name="Reason">What the chess interface refused, without any of the stored text.</param>
internal readonly record struct UnrebuildableGame(string Reason);

/// <summary>
/// A saved game that the chess interface cannot rebuild. What is stored is
/// broken, which is a fault on the server, not something the player did.
/// </summary>
/// <remarks>
/// <see cref="SavedGameBoards.RebuildBoard"/> throws it, for a caller that
/// can do nothing about a broken game except report it, and the games
/// endpoints' filter turns it into a 500. The use cases take
/// <see cref="UnrebuildableGame"/> from <see cref="SavedGameBoards.TryRebuildBoard"/>
/// instead, and answer with <see cref="GameFault"/>.
/// </remarks>
internal sealed class UnrebuildableGameException(Guid gameId, string reason)
    : Exception($"Saved game {gameId} cannot be rebuilt: {reason}.")
{
    public Guid GameId { get; } = gameId;

    /// <summary>What the chess interface refused, without any of the stored text.</summary>
    public string Reason { get; } = reason;
}

/// <summary>
/// A computer game saved in a state the computer cannot play on. It is a
/// fault on the server, not something the player did.
/// </summary>
/// <remarks>
/// An endpoint that answers such a game by throwing throws it (see
/// <see cref="ComputerMoves.UnplayableReason"/>), and the games endpoints'
/// filter turns it into a 500, as it does
/// <see cref="UnrebuildableGameException"/>. The use cases answer the same
/// game, and a faulty answer from the opponent, with <see cref="GameFault"/>
/// instead.
/// </remarks>
/// <param name="gameId">The game.</param>
/// <param name="reason">What is wrong, without any text the game or the opponent holds.</param>
internal sealed class ComputerGameFaultException(Guid gameId, string reason)
    : Exception($"Computer game {gameId} cannot be played: {reason}.")
{
    public Guid GameId { get; } = gameId;

    public string Reason { get; } = reason;
}

/// <summary>
/// What the hint engine answered about a game means the server is at fault:
/// the engine is broken, or the game it was given is wrong. Not something the
/// player did.
/// </summary>
/// <remarks>
/// The games endpoints' filter turns it into a 500, as it does
/// <see cref="UnrebuildableGameException"/>.
/// </remarks>
/// <param name="gameId">The game the hint was for.</param>
/// <param name="reason">What is wrong, without any text the game or the engine holds.</param>
internal sealed class HintFaultException(Guid gameId, string reason)
    : Exception($"No hint can be given in game {gameId}: {reason}.")
{
    public Guid GameId { get; } = gameId;

    public string Reason { get; } = reason;
}

/// <summary>
/// Something on the server is wrong with the game: what is saved, or what the
/// computer answered about it. It is not something the player did, and
/// asking again does not help. The details have been logged, and nothing was
/// saved, apart from the one case <see cref="ResignGame.RunAsync"/> names.
/// </summary>
internal readonly record struct GameFault;

/// <summary>
/// The log lines for a game the server is at fault over, written where the
/// fault is found: by a use case, through the methods that log and return
/// <see cref="GameFault"/>, or by the games endpoints' filter when a handler
/// throws one of the exceptions above. None holds text that the game or an
/// engine wrote.
/// </summary>
internal static partial class GameFaultLog
{
    /// <summary>Logs a saved game that cannot be rebuilt, and returns the fault to answer with.</summary>
    public static GameFault Unrebuildable(ILogger logger, Guid gameId, string reason)
    {
        LogUnrebuildable(logger, gameId, reason);
        return new GameFault();
    }

    /// <summary>Logs a computer game the computer cannot play on, and returns the fault to answer with.</summary>
    public static GameFault Unplayable(ILogger logger, Guid gameId, string reason)
    {
        LogUnplayable(logger, gameId, reason);
        return new GameFault();
    }

    /// <summary>Logs a computer game that cannot be started, and returns the fault to answer with.</summary>
    public static GameFault Unstartable(ILogger logger, string reason)
    {
        LogUnstartable(logger, reason);
        return new GameFault();
    }

    /// <summary>Logs a game the hint engine's answer gives no hint in, and returns the fault to answer with.</summary>
    public static GameFault NoHint(ILogger logger, Guid gameId, string reason)
    {
        LogNoHint(logger, gameId, reason);
        return new GameFault();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Saved game {GameId} cannot be rebuilt: {Reason}.")]
    public static partial void LogUnrebuildable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Computer game {GameId} cannot be played: {Reason}.")]
    public static partial void LogUnplayable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "A computer game cannot be started: {Reason}.")]
    public static partial void LogUnstartable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "No hint can be given in game {GameId}: {Reason}.")]
    public static partial void LogNoHint(ILogger logger, Guid gameId, string reason);
}
