using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Infrastructure.Database;
using ChessAscent.Chess;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

/// <summary>
/// Saves players' games and their moves, ends a game by resignation, loads
/// games back, and lists a player's games.
/// </summary>
/// <remarks>
/// <para>
/// It is the <see cref="ISavedGames"/> the game use cases depend on, whose
/// documentation states what each of its operations promises: ownership is
/// part of every call, and the store records what it is given without
/// checking moves against the rules.
/// </para>
/// <para>
/// Scoped, like the <see cref="AppDbContext"/> it uses, and like it not safe
/// for concurrent calls: await each call before the next.
/// <see cref="AppendMovesAsync"/>, <see cref="CountHintAsync"/> and
/// <see cref="ResignAsync"/> begin and commit a transaction of their own, so
/// call them while the context has no transaction open; EF Core throws if it
/// already has one. And because SaveChanges saves everything a context
/// tracks, the writes that call it (creating a game and appending moves)
/// refuse to start while the context holds changes the caller has not saved,
/// rather than save them along with the game.
/// </para>
/// </remarks>
// LEARN: TimeProvider is .NET's counterpart of java.time.Clock: code asks it
// for the time instead of calling DateTimeOffset.UtcNow, so a test can supply
// one that returns whatever time it needs.
// LEARN: `partial` splits one class across files, as it does for the games
// endpoints: each operation of the store is in a file of its own
// (GameStore.Create.cs, .Load.cs, .List.cs, .Moves.cs, .Hints.cs and
// .Resign.cs), and this file declares the class with what it is built
// from and holds the helpers the operations share, which stay private to
// the class. In Java the helpers would have to be in the same file, or
// widened to package-private in a class of their own.
public sealed partial class GameStore(AppDbContext database, TimeProvider clock) : ISavedGames
{
    // Whether the game has exactly the moves before halfMoveNumber, so that
    // the next move played in it is that half-move. When the caller's
    // transaction holds the game's row lock, the answer stays true until the
    // transaction ends, since no other append can save a move before then.
    private async Task<bool> IsAtHalfMoveAsync(Guid gameId, int halfMoveNumber, CancellationToken cancellationToken) =>
        await database.Moves.CountAsync(m => m.GameId == gameId, cancellationToken) == halfMoveNumber - 1;

    private static List<Move> MoveRows(Guid gameId, int firstHalfMoveNumber, IReadOnlyList<PlayedMove> moves) =>
    [
        .. moves.Select((move, index) => new Move
        {
            GameId = gameId,
            HalfMoveNumber = firstHalfMoveNumber + index,
            Uci = move.Uci,
            San = move.San,
        }),
    ];

    private void Detach(List<Move> rows)
    {
        foreach (var row in rows)
        {
            database.Entry(row).State = EntityState.Detached;
        }
    }

    private static void RefuseBlankMoves(IReadOnlyList<PlayedMove> moves)
    {
        ArgumentNullException.ThrowIfNull(moves);
        foreach (var move in moves)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(move.Uci, nameof(moves));
            ArgumentException.ThrowIfNullOrWhiteSpace(move.San, nameof(moves));
        }
    }

    private void RefuseUnsavedChanges()
    {
        if (database.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException(
                "The context holds unsaved changes, which the game store's save would save too. Save or discard them first.");
        }
    }

    // PostgreSQL keeps timestamps to the microsecond and .NET to a tenth of
    // one, so the time is cut to what the database stores. A time this class
    // returns then equals the one a later load reads back.
    private DateTimeOffset Now()
    {
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    private static (GameProgress Progress, GameResult? Result, GameEndReason? EndReason) ToStoredOutcome(
        GameStatus boardStatus) =>
        boardStatus switch
        {
            Ongoing => (GameProgress.Ongoing, null, null),
            Checkmate checkmate => (GameProgress.Finished, WinFor(checkmate.Winner), GameEndReason.Checkmate),
            Stalemate => (GameProgress.Finished, GameResult.Draw, GameEndReason.Stalemate),
            Draw draw => (GameProgress.Finished, GameResult.Draw, ToEndReason(draw.Reason)),
        };

    // LEARN: Because an enum may hold any number of its underlying type, the
    // compiler checks a switch expression over one in two parts. Leaving out
    // a named member is warning CS8509, an error in this build, so a member
    // added to Side or DrawReason stops this file compiling until it is
    // mapped. Covering every named member but no unnamed number is CS8524.
    // A discard arm (`_ => ...`) would silence both, and with them the first
    // check, so CS8524 alone is switched off here: an unnamed number, which
    // the chess interface never produces, throws SwitchExpressionException.
#pragma warning disable CS8524
    private static GameResult WinFor(Side winner) => winner switch
    {
        Side.White => GameResult.WhiteWins,
        Side.Black => GameResult.BlackWins,
    };

    // Each draw reason is stored as the end reason of the same name, which a
    // test checks for every member.
    private static GameEndReason ToEndReason(DrawReason reason) => reason switch
    {
        DrawReason.ThreefoldRepetition => GameEndReason.ThreefoldRepetition,
        DrawReason.FiftyMoveRule => GameEndReason.FiftyMoveRule,
        DrawReason.DeadPosition => GameEndReason.DeadPosition,
    };
#pragma warning restore CS8524

    private static SavedGame ToSavedGame(Game game) => new(
        game.Id,
        game.PlayerSide,
        game.OpponentKind switch
        {
            OpponentKind.None => Opponent.None,
            OpponentKind.Computer => Opponent.Computer(
                game.OpponentStrength
                ?? throw new InvalidOperationException($"Game {game.Id} has a computer opponent with no strength.")),
            _ => throw new InvalidOperationException($"Game {game.Id} has an unknown opponent kind ({game.OpponentKind})."),
        },
        game.StartingFen,
        game.Status,
        game.Result,
        game.EndReason,
        game.CreatedAt,
        game.UpdatedAt,
        game.HintCount,
        [.. game.Moves.Select(move => new PlayedMove(move.Uci, move.San))],
        game.Moves.Select((move, index) => move.HalfMoveNumber == index + 1).All(inOrder => inOrder));
}
