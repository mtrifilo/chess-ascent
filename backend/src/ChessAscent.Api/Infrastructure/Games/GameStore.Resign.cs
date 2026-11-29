using System.Data;
using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

public sealed partial class GameStore
{
    /// <inheritdoc/>
    /// <remarks>
    /// Its update takes the game's row lock, as those of
    /// <see cref="AppendMovesAsync"/> and <see cref="CountHintAsync"/> do,
    /// and changes the game only while it is ongoing, so whichever of a
    /// resignation and an append reaches the row second waits for the first
    /// to commit and then finds what it saved. The game returned is read
    /// under the same row lock. Once the commit has been sent it is no longer
    /// cancelled, so a resignation that has happened is always reported as
    /// one.
    /// </remarks>
    public async Task<ResignResult> ResignAsync(string ownerId, Guid gameId, CancellationToken cancellationToken)
    {
        var now = Now();

        // One statement would be atomic without a transaction of its own,
        // but it would then run at the server's default isolation level.
        // READ COMMITTED is named for the reason AppendMovesAsync gives: a
        // resignation that waits for an append's row lock then checks its
        // WHERE against the row the append committed, rather than failing
        // with a serialization error.
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        // The result is an expression of the row, as CountHintAsync's count
        // is, which EF Core translates to CASE WHEN "PlayerSide" = 'White'
        // THEN 'BlackWins' ELSE 'WhiteWins' END. So the winner is decided
        // from the row this statement has locked and found ongoing, and no
        // earlier read of the game can be out of date. The update time is
        // read from the row too: `now` was taken before this statement
        // waited for any lock, so an append that saved meanwhile can have a
        // later time, which is kept rather than moved back.
        var updated = await database.Games
            .Where(g => g.Id == gameId && g.OwnerId == ownerId && g.Status == GameProgress.Ongoing)
            .ExecuteUpdateAsync(
                game => game
                    .SetProperty(g => g.Status, GameProgress.Finished)
                    .SetProperty(
                        g => g.Result,
                        g => g.PlayerSide == Side.White ? GameResult.BlackWins : GameResult.WhiteWins)
                    .SetProperty(g => g.EndReason, GameEndReason.Resignation)
                    .SetProperty(g => g.UpdatedAt, g => g.UpdatedAt > now ? g.UpdatedAt : now),
                cancellationToken);
        if (updated == 0)
        {
            // A game is never reopened, so one the player owns that the
            // update did not change is over. Only a game the player owns is
            // reported as finished, so this says nothing about anyone else's
            // games.
            var owned = await database.Games.AnyAsync(g => g.Id == gameId && g.OwnerId == ownerId, cancellationToken);
            return owned ? new GameFinished() : new GameNotFound();
        }

        // Read before the commit, while the row lock keeps out any move, so
        // the caller can answer with the game as resigned and has nothing
        // left to fail once the resignation is saved.
        var resigned = await LoadAsync(ownerId, gameId, cancellationToken)
            ?? throw new InvalidOperationException($"Game {gameId} was resigned but could not be read back.");

        // Not cancellable: a commit cancelled after the server has applied it
        // would report a resignation that happened as one that did not.
        await transaction.CommitAsync(CancellationToken.None);
        return new GameResigned(resigned);
    }
}
