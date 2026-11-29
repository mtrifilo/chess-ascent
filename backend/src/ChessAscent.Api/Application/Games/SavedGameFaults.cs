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
/// Something on the server is wrong with the game: what is saved, or what the
/// computer answered about it. It is not something the player did, and
/// asking again does not help. The details have been logged, and nothing was
/// saved, apart from the one case <see cref="ResignGame.RunAsync"/> names.
/// </summary>
internal readonly record struct GameFault;

/// <summary>
/// The log lines for a game the server is at fault over, written by the use
/// case that finds the fault, through the methods that log and return
/// <see cref="GameFault"/>. None holds text that the game or an engine wrote.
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
    private static partial void LogUnrebuildable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Computer game {GameId} cannot be played: {Reason}.")]
    private static partial void LogUnplayable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "A computer game cannot be started: {Reason}.")]
    private static partial void LogUnstartable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "No hint can be given in game {GameId}: {Reason}.")]
    private static partial void LogNoHint(ILogger logger, Guid gameId, string reason);
}
