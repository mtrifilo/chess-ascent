using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;
using Microsoft.EntityFrameworkCore;

namespace ChessAscent.Api.Infrastructure.Games;

public sealed partial class GameStore
{
    /// <summary>Creates an ongoing game with no moves.</summary>
    /// <param name="ownerId">The id of the account the game belongs to, which must exist.</param>
    /// <param name="playerSide">The side the player has.</param>
    /// <param name="opponent">Who plays the other side.</param>
    /// <param name="startingFen">The position to start from, which the chess interface has accepted.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public Task<SavedGame> CreateAsync(
        string ownerId, Side playerSide, Opponent opponent, string startingFen, CancellationToken cancellationToken) =>
        CreateAsync(ownerId, playerSide, opponent, startingFen, [], new Ongoing(), cancellationToken);

    /// <inheritdoc/>
    /// <remarks>One SaveChanges inserts the game and its moves in one transaction.</remarks>
    public async Task<SavedGame> CreateAsync(
        string ownerId,
        Side playerSide,
        Opponent opponent,
        string startingFen,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        ArgumentNullException.ThrowIfNull(opponent);
        ArgumentException.ThrowIfNullOrWhiteSpace(startingFen);
        RefuseBlankMoves(moves);

        // LEARN: A C# enum is a named integer, not a closed set of objects as
        // in Java: (Side)7 compiles and is a value of type Side. Enum.IsDefined
        // refuses such a value here, at the boundary, before its number would
        // be stored as text.
        if (!Enum.IsDefined(playerSide))
        {
            throw new ArgumentOutOfRangeException(nameof(playerSide), playerSide, "Not a side.");
        }

        RefuseUnsavedChanges();
        var (progress, result, endReason) = ToStoredOutcome(statusAfter);

        var now = Now();
        var game = new Game
        {
            Id = Guid.CreateVersion7(now),
            OwnerId = ownerId,
            PlayerSide = playerSide,
            OpponentKind = opponent.Kind,
            OpponentStrength = opponent.Strength,
            StartingFen = startingFen,
            Status = progress,
            Result = result,
            EndReason = endReason,
            CreatedAt = now,
            UpdatedAt = now,
        };
        var rows = MoveRows(game.Id, firstHalfMoveNumber: 1, moves);
        game.Moves.AddRange(rows);

        // LEARN: No transaction is begun here, and none is needed. JPA
        // flushes changes only inside a transaction, which Spring code gets
        // from @Transactional. EF Core's SaveChanges, called while no
        // transaction is open, begins one itself: it sends every insert it
        // has queued (the game, then its moves, ordered by the foreign key)
        // inside it and commits only if all of them succeed, so one
        // SaveChanges is all or nothing. An explicit transaction, as in
        // AppendMovesAsync, is for work that spans several round trips whose
        // results the code reads in between.
        database.Games.Add(game);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            // The context is the caller's for the rest of the request. Left
            // tracked, a row whose insert failed would be inserted again by
            // the caller's next SaveChanges. Detaching a move whose insert
            // failed also takes it out of game.Moves, so the loop runs over
            // a list of its own.
            Detach(rows);
            database.Entry(game).State = EntityState.Detached;
        }

        return ToSavedGame(game);
    }
}
