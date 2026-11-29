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
    /// <exception cref="UnrebuildableGameException">
    /// The saved game is broken: its starting position is not a FEN the chess
    /// interface accepts, a saved move is refused, the half-move numbers have
    /// a gap, or the game is saved as ongoing but its moves end it. Every later move in such a game would be refused, and reloading
    /// would not change that. A game saved as finished on a board that is not
    /// over is not broken: a resignation ends a game the board knows nothing
    /// about.
    /// </exception>
    // The stored text is left out of the reason, since nothing bounds what a
    // broken row holds.
    public static IChessGame RebuildBoard(this SavedGame game, IChessRules rules)
    {
        if (!game.MovesNumberedInOrder)
        {
            throw new UnrebuildableGameException(game.Id, "its half-move numbers have a gap");
        }

        var board = rules.Load(game.StartingFen, [.. game.Moves.Select(move => move.Uci)]) switch
        {
            GameLoaded loaded => loaded.Game,
            InvalidStartingPosition => throw new UnrebuildableGameException(
                game.Id, "the starting position is not a FEN the chess interface accepts"),
            InvalidMoveInHistory invalid => throw new UnrebuildableGameException(
                game.Id, $"half-move {invalid.Index + 1} is {Describe(invalid.Rejection)}"),
        };

        if (game.Status == GameProgress.Ongoing && board.Status is not Ongoing)
        {
            throw new UnrebuildableGameException(game.Id, "it is saved as ongoing, but its moves end it");
        }

        return board;
    }

    private static string Describe(MoveRejection rejection) => rejection switch
    {
        IllegalMove => "illegal",
        MalformedMove => "not a UCI move",
        GameAlreadyOver => "after the end of the game",
    };
}

/// <summary>
/// A saved game that the chess interface cannot rebuild. What is stored is
/// broken, which is a fault on the server, not something the player did.
/// </summary>
/// <remarks>
/// It is an exception rather than a result value because no caller can do
/// anything about it except report it: <see cref="SavedGameBoards.RebuildBoard"/>
/// throws it, and the games endpoints' filter turns it into a 500 for every
/// endpoint of the games group.
/// </remarks>
internal sealed class UnrebuildableGameException(Guid gameId, string reason)
    : Exception($"Saved game {gameId} cannot be rebuilt: {reason}.")
{
    public Guid GameId { get; } = gameId;

    /// <summary>What the chess interface refused, without any of the stored text.</summary>
    public string Reason { get; } = reason;
}

/// <summary>
/// A computer game that cannot be played on, because what is saved, or what
/// the opponent answered about it, is wrong. It is a fault on the server, not
/// something the player did.
/// </summary>
/// <remarks>
/// The games endpoints' filter turns it into a 500, as it does
/// <see cref="UnrebuildableGameException"/>.
/// </remarks>
/// <param name="gameId">The game, or <c>null</c> for one that was being created and was not saved.</param>
/// <param name="reason">What is wrong, without any text the game or the opponent holds.</param>
internal sealed class ComputerGameFaultException(Guid? gameId, string reason)
    : Exception(gameId is { } id
        ? $"Computer game {id} cannot be played: {reason}."
        : $"A computer game cannot be started: {reason}.")
{
    public Guid? GameId { get; } = gameId;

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
/// saved.
/// </summary>
internal readonly record struct GameFault;

/// <summary>
/// The log lines for a game the server is at fault over, written where the
/// fault is found: by a use case that returns <see cref="GameFault"/>, or by
/// the games endpoints' filter when a handler throws one of the exceptions
/// above. None holds text that the game or an engine wrote.
/// </summary>
internal static partial class GameFaultLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Saved game {GameId} cannot be rebuilt: {Reason}.")]
    public static partial void LogUnrebuildable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Computer game {GameId} cannot be played: {Reason}.")]
    public static partial void LogUnplayable(ILogger logger, Guid gameId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "A computer game cannot be started: {Reason}.")]
    public static partial void LogUnstartable(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "No hint can be given in game {GameId}: {Reason}.")]
    public static partial void LogNoHint(ILogger logger, Guid gameId, string reason);
}
