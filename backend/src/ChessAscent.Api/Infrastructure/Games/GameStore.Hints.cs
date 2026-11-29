using System.Data;
using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

public sealed partial class GameStore
{
    /// <inheritdoc/>
    /// <remarks>
    /// The check and the count are the one step the interface promises
    /// because they are one transaction, whose update waits for any other
    /// transaction's lock on the game's row and, when it counts, holds that
    /// lock itself until the commit. Once the commit has been sent it is no
    /// longer cancelled, so a count that has happened is always reported as
    /// one.
    /// </remarks>
    public async Task<HintCountResult> CountHintAsync(
        string ownerId, Guid gameId, int halfMoveNumber, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(halfMoveNumber, 1);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // LEARN: The second SetProperty is given an expression of the row,
        // not a value, so the database computes the new count: the statement
        // is UPDATE "Games" SET "HintCount" = "HintCount" + 1 ... WHERE ....
        // The JPA habit would be load-modify-save: load the entity, increment
        // the field, and let the flush write the new number. Two requests
        // that both loaded a count of 2 would then both write 3, losing one,
        // unless the entity has a version that the update checks: @Version in
        // JPA, or in EF Core a property marked as a concurrency token
        // (IsConcurrencyToken(), or the [ConcurrencyCheck] attribute), which
        // makes SaveChanges add "AND <token> = <value as loaded>" to its
        // WHERE and throw DbUpdateConcurrencyException, EF Core's
        // OptimisticLockException, when no row matches. The caller would
        // then reload and try again. Here there is nothing to retry: the
        // conditions and the increment are read and written by one statement.
        // Under READ COMMITTED, which this transaction names because what
        // follows depends on it (see AppendMovesAsync), an UPDATE that has to
        // wait for another transaction's lock on the row checks its WHERE
        // again, against the row as that transaction left it, once the lock
        // is free. (Under REPEATABLE READ it would fail with a serialization
        // error once the other commits.)
        //
        // Moves are only ever added at the end of a game, so a position is
        // named by the number of the half-move to be played from it, and a
        // number at or below the last one counted has been counted (see
        // Game.LastHintedHalfMoveNumber). Of two requests for the same
        // position, the second waits at this statement for the first to
        // commit, then finds the number counted and changes nothing. When
        // the update does change the row, it also leaves the row locked
        // until the transaction ends, so no move can be saved before the
        // count of moves below. When it changes nothing, it usually takes no
        // lock; one that first waited for another transaction's lock may keep
        // the row locked though its re-check failed. Either way nothing is
        // written on that path, and the count below still sees every move
        // saved before it runs, which turns a repeat in a position the game
        // has left into a conflict.
        var counted = await database.Games
            .Where(g => g.Id == gameId
                && g.OwnerId == ownerId
                && g.Status == GameProgress.Ongoing
                && g.LastHintedHalfMoveNumber < halfMoveNumber)
            .ExecuteUpdateAsync(
                game => game
                    .SetProperty(g => g.LastHintedHalfMoveNumber, halfMoveNumber)
                    .SetProperty(g => g.HintCount, g => g.HintCount + 1),
                cancellationToken);
        if (counted == 0)
        {
            // Only a game the player owns is reported as finished, so this
            // says nothing about anyone else's games. An ongoing game that
            // the update left alone has this position counted already.
            var status = await database.Games
                .Where(g => g.Id == gameId && g.OwnerId == ownerId)
                .Select(g => (GameProgress?)g.Status)
                .SingleOrDefaultAsync(cancellationToken);
            if (status is not GameProgress.Ongoing)
            {
                return status is null ? new GameNotFound() : new GameFinished();
            }
        }

        // A move saved since the caller loaded the game means the hint is
        // for a position the game has left, so it is not counted. Disposing
        // the transaction without committing undoes the update above.
        if (!await IsAtHalfMoveAsync(gameId, halfMoveNumber, cancellationToken))
        {
            return new HalfMoveConflict();
        }

        // Not cancellable: a commit cancelled after the server has applied it
        // would report a count that happened as one that did not.
        await transaction.CommitAsync(CancellationToken.None);
        return new HintCounted();
    }
}
