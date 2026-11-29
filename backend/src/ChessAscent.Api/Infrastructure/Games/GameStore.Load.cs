using ChessAscent.Api.Domain.Games;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

public sealed partial class GameStore
{
    /// <inheritdoc/>
    /// <remarks>One query, which begins no transaction of its own and tracks nothing it reads.</remarks>
    public async Task<SavedGame?> LoadAsync(string ownerId, Guid gameId, CancellationToken cancellationToken)
    {
        // LEARN: AsNoTracking turns off EF Core's counterpart of Hibernate's
        // session cache for this query. By default a DbContext, like a
        // Hibernate Session, keeps every entity it loads in its change
        // tracker, with a snapshot of the loaded values, so that it can
        // return the same object for the same row and write any changes at
        // the next SaveChanges (Hibernate's dirty checking at flush). A
        // read that only maps rows to a SavedGame needs none of that, so it
        // skips the snapshot and the bookkeeping, and nothing it returns can
        // be saved by accident later in the request. Hibernate's nearest
        // equivalents are a read-only query hint or a StatelessSession;
        // unlike @Transactional(readOnly = true), this is set per query.
        //
        // LEARN: Include loads the related rows in the same query, like JPQL's
        // JOIN FETCH. Without it Moves would simply stay empty: EF Core
        // does no lazy loading unless it is switched on, so there is no
        // LazyInitializationException to meet, only missing data. The OrderBy
        // inside Include sorts the collection in SQL.
        var game = await database.Games
            .AsNoTracking()
            .Include(g => g.Moves.OrderBy(m => m.HalfMoveNumber))
            .SingleOrDefaultAsync(g => g.Id == gameId && g.OwnerId == ownerId, cancellationToken);

        return game is null ? null : ToSavedGame(game);
    }
}
