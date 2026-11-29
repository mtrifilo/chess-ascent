using System.Data;
using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Infrastructure.Database;
using ChessAscent.Chess;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

public sealed partial class GameStore
{
    /// <inheritdoc/>
    /// <remarks>
    /// The check and the save are the one step the interface promises
    /// because they are one transaction that holds the game's row lock from
    /// its first statement to its commit. Once the commit has been sent it is
    /// no longer cancelled, so a save that has happened is always reported as
    /// one.
    /// </remarks>
    public async Task<AppendResult> AppendMovesAsync(
        string ownerId,
        Guid gameId,
        int firstHalfMoveNumber,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(firstHalfMoveNumber, 1);
        RefuseBlankMoves(moves);
        if (moves.Count == 0)
        {
            throw new ArgumentException("There are no moves to append.", nameof(moves));
        }

        RefuseUnsavedChanges();
        var (progress, result, endReason) = ToStoredOutcome(statusAfter);
        var now = Now();

        // LEARN: An explicit transaction. Spring's @Transactional opens and
        // commits one around a method through a proxy; EF Core has no
        // declarative transactions, so the method holds the transaction as
        // an object. `await using` disposes it at the end of the method, and
        // disposing a transaction that was never committed rolls it back, so
        // every early return below, and any exception, undoes whatever ran
        // inside it. A lone SaveChangesAsync is already atomic (it opens a
        // transaction of its own); one is needed here because the work is
        // several round trips: the update, the count and the insert.
        //
        // LEARN: The isolation level is an argument here, where Spring takes
        // it as @Transactional(isolation = Isolation.READ_COMMITTED). Npgsql
        // already begins every transaction at READ COMMITTED when none is
        // given; unlike Spring's Isolation.DEFAULT, it does not defer to the
        // server's default_transaction_isolation. The level is written out
        // because what follows depends on it: a second append that waits for
        // this one's row lock then checks its WHERE against the committed
        // row, and its count sees the committed moves. Under REPEATABLE READ
        // the waiting append would instead fail with a serialization error
        // once this one commits, answered as a 500.
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // LEARN: ExecuteUpdateAsync sends one UPDATE ... WHERE straight to
        // the database, like a JPQL bulk update with executeUpdate(): it loads
        // nothing, bypasses the change tracker, and returns the number of rows
        // it changed. Here that number checks ownership and that the game is
        // still being played; a finished game is never reopened.
        //
        // The update also locks the game's row until the transaction ends,
        // so appends to one game run one at a time from here on: a second
        // append waits at this statement until this one commits or rolls
        // back, and the count below then sees the moves this one saved.
        // Reading the game does not wait: in PostgreSQL a row lock blocks
        // only writes and other locking reads, not a plain SELECT.
        var updated = await database.Games
            .Where(g => g.Id == gameId && g.OwnerId == ownerId && g.Status == GameProgress.Ongoing)
            .ExecuteUpdateAsync(
                game => game
                    .SetProperty(g => g.Status, progress)
                    .SetProperty(g => g.Result, result)
                    .SetProperty(g => g.EndReason, endReason)
                    .SetProperty(g => g.UpdatedAt, now),
                cancellationToken);
        if (updated == 0)
        {
            // Only a game the player owns is reported as finished, so this
            // says nothing about anyone else's games.
            var owned = await database.Games.AnyAsync(g => g.Id == gameId && g.OwnerId == ownerId, cancellationToken);
            return owned ? new GameFinished() : new GameNotFound();
        }

        // The new moves must follow the saved ones with no gap: a gap would
        // break the rule that the move at index i is half-move i + 1, and
        // every later append would then be refused. Counting under the row
        // lock also answers a move submitted twice before it reaches the
        // insert.
        if (!await IsAtHalfMoveAsync(gameId, firstHalfMoveNumber, cancellationToken))
        {
            return new HalfMoveConflict();
        }

        // Read under the row lock, so it is the count the commit leaves: a
        // hint may have been counted in this position after the caller
        // loaded the game, and none can be counted before the commit.
        var hintCount = await database.Games
            .Where(g => g.Id == gameId)
            .Select(g => g.HintCount)
            .SingleAsync(cancellationToken);

        var rows = MoveRows(gameId, firstHalfMoveNumber, moves);
        database.Moves.AddRange(rows);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, MoveConfiguration.KeyName))
        {
            // The key of Moves is (game, half-move number), so a row already
            // holds one of these numbers even though the count matched: the
            // saved numbers have a gap that this store did not write. The
            // key still refuses the duplicate. Reloading may not help such a
            // game, since the number it would append at can be the taken one.
            //
            // Inside a transaction the caller began, SaveChanges sets a
            // savepoint and rolls back only to it on failure, so the update
            // above is still in effect here. Returning without committing
            // is what discards it.
            return new HalfMoveConflict();
        }
        finally
        {
            Detach(rows);
        }

        // Not cancellable: a commit cancelled after the server has applied it
        // would report a save that happened as one that did not.
        await transaction.CommitAsync(CancellationToken.None);
        return new MovesAppended(now, progress, result, endReason, hintCount);
    }
}
