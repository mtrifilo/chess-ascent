using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Infrastructure.Games;

namespace ChessAscent.Api.Application.Games;

/// <summary>The outcome of <see cref="ISavedGames.AppendMovesAsync"/>.</summary>
public union AppendResult(MovesAppended, GameNotFound, GameFinished, HalfMoveConflict)
{
    // A union's own ToString names only the union type; the case is what a
    // log line or a test failure needs.
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The moves were saved, and the game's status and update time with them.</summary>
/// <param name="UpdatedAt">The game's new update time.</param>
/// <param name="Status">The game's progress as saved.</param>
/// <param name="Result">The game's result as saved; <c>null</c> while it is ongoing.</param>
/// <param name="EndReason">Why the game ended, as saved; <c>null</c> while it is ongoing.</param>
/// <param name="HintCount">
/// The game's hint count when the moves were saved, which a hint counted
/// since the caller loaded the game has raised.
/// </param>
public readonly record struct MovesAppended(
    DateTimeOffset UpdatedAt, GameProgress Status, GameResult? Result, GameEndReason? EndReason, int HintCount);

/// <summary>The outcome of <see cref="ISavedGames.CountHintAsync"/>.</summary>
public union HintCountResult(HintCounted, GameNotFound, GameFinished, HalfMoveConflict)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>
/// The game is at the position the hint is for, and that position is counted
/// in its hint count, by this call or by an earlier one.
/// </summary>
public readonly record struct HintCounted;

/// <summary>The outcome of <see cref="GameStore.ResignAsync"/>.</summary>
public union ResignResult(GameResigned, GameNotFound, GameFinished)
{
    // As for AppendResult: the case is what a log line or a test failure needs.
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The game was ended by the player's resignation.</summary>
/// <param name="Game">The game as the resignation left it.</param>
public readonly record struct GameResigned(SavedGame Game);

/// <summary>
/// No game with that id belongs to that player: either there is none, or it
/// is someone else's. The two are deliberately the same answer. Nothing was
/// saved.
/// </summary>
public readonly record struct GameNotFound;

/// <summary>
/// The game is over, so no move can be added, no hint is counted, it cannot
/// be resigned, and its result stands. Nothing was saved.
/// </summary>
/// <remarks>
/// Not named GameAlreadyOver, which is the chess interface's own case for a
/// move played on a finished board.
/// </remarks>
public readonly record struct GameFinished;

/// <summary>
/// The new moves do not follow the saved ones, or the hint is not for the
/// position the game is in. Nothing was saved.
/// </summary>
/// <remarks>
/// Usually the game does not have exactly one move fewer than the half-move
/// number given, so it is not the game the caller played the moves on or
/// found the hint for: another request saved a move first, or this one was
/// submitted twice.
/// Loading the game again shows where it stands. The other cause is a saved
/// move list with a gap in its numbers, which the game store never writes: an
/// append can then land in the gap, or meet a number that is already taken,
/// and reloading does not clear that.
/// </remarks>
public readonly record struct HalfMoveConflict;

/// <summary>One page of a player's games, and where the next one starts.</summary>
/// <param name="Games">The games, most recent activity first.</param>
/// <param name="Next">Where the next page starts; <c>null</c> when this is the last page.</param>
public sealed record GameSummaryPage(IReadOnlyList<GameSummary> Games, GameListCursor? Next);
