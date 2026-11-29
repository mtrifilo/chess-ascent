using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Where players' games are kept: what the game use cases need from it, and
/// nothing about how it is done.
/// </summary>
/// <remarks>
/// <para>
/// Ownership is part of every call: each method takes the id of the account
/// the game belongs to, and a game that belongs to another account behaves
/// exactly as one that does not exist.
/// </para>
/// <para>
/// It records what it is given and does not check moves against the rules:
/// the caller rebuilds the game from what <see cref="LoadAsync"/> returns
/// (see <see cref="SavedGameBoards.TryRebuildBoard"/>), plays the moves on
/// it, and saves the moves and the status that produced.
/// </para>
/// <para>
/// One instance serves one request, and is not safe for concurrent calls:
/// await each call before the next.
/// </para>
/// </remarks>
// LEARN: Dependency inversion as C# writes it. This interface belongs to
// Application/, the code that uses it, and is written in its terms; the
// class that implements it, the game store in Infrastructure/, depends on
// Application/ to do so, and is chosen in one line of the registration code
// at start-up (see GameServices). A Spring @Service that depends on a
// repository interface is the same idea, but there the interface usually
// sits beside its implementation in the repository package, or is a Spring
// Data interface whose implementation Spring generates and finds by
// scanning. Here nothing is generated or scanned: the container hands a use
// case whatever was registered for ISavedGames, and the use case cannot
// tell which class that is. So a test can pass a hand-written fake to a use
// case's constructor without starting the container or a database.
public interface ISavedGames
{
    /// <summary>
    /// Creates a game with the moves already played in it, such as the
    /// computer's first move when it has White, and its status after them.
    /// The game and its moves are saved together or not at all.
    /// </summary>
    /// <param name="ownerId">The id of the account the game belongs to, which must exist.</param>
    /// <param name="playerSide">The side the player has.</param>
    /// <param name="opponent">Who plays the other side.</param>
    /// <param name="startingFen">The position to start from, which the chess interface has accepted.</param>
    /// <param name="moves">The moves played from <paramref name="startingFen"/>, oldest first; may be empty.</param>
    /// <param name="statusAfter">The game's status after the last move, as the chess interface reported it.</param>
    /// <param name="cancellationToken">Cancels the save, which then saves nothing.</param>
    /// <returns>The game as saved.</returns>
    Task<SavedGame> CreateAsync(
        string ownerId,
        Side playerSide,
        Opponent opponent,
        string startingFen,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken);

    /// <summary>Loads a game with its moves, taking no lock.</summary>
    /// <returns>
    /// The game, or <c>null</c> when no game with <paramref name="gameId"/>
    /// belongs to <paramref name="ownerId"/>, whether because there is none
    /// or because it is someone else's.
    /// </returns>
    Task<SavedGame?> LoadAsync(string ownerId, Guid gameId, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the games that belong to <paramref name="ownerId"/> and
    /// have <paramref name="status"/>, most recent activity first, and by id
    /// among games with the same last activity time.
    /// </summary>
    /// <param name="ownerId">The id of the account whose games are listed.</param>
    /// <param name="status">Whether to list the ongoing games or the finished ones.</param>
    /// <param name="after">
    /// Where the previous page ended, or <c>null</c> for the first page. The
    /// page holds the games that come after it in the list's order as they
    /// stand now.
    /// </param>
    /// <param name="pageSize">The most games the page holds, at least 1.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    Task<GameSummaryPage> ListAsync(
        string ownerId, GameProgress status, GameListCursor? after, int pageSize, CancellationToken cancellationToken);

    /// <summary>
    /// Saves one or more moves at the end of a game, and the game's status
    /// after the last of them, all at once or not at all, provided the game
    /// is still where the caller found it.
    /// </summary>
    /// <param name="ownerId">The id of the account the game belongs to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="firstHalfMoveNumber">
    /// The half-move number of the first move: the
    /// <see cref="SavedGame.NextHalfMoveNumber"/> of the game the caller loaded
    /// and played them on.
    /// </param>
    /// <param name="moves">The moves in the order they were played, such as the player's move and the computer's reply.</param>
    /// <param name="statusAfter">The game's status after the last move, as the chess interface reported it.</param>
    /// <param name="cancellationToken">
    /// Cancels the save, which then saves nothing. A save that has happened
    /// is always reported as one.
    /// </param>
    /// <returns>
    /// <see cref="MovesAppended"/>; <see cref="GameNotFound"/> when no game
    /// with <paramref name="gameId"/> belongs to <paramref name="ownerId"/>;
    /// <see cref="GameFinished"/> when the game is over;
    /// or <see cref="HalfMoveConflict"/> when the game does not have exactly
    /// <c><paramref name="firstHalfMoveNumber"/> - 1</c> moves, or one of the
    /// new numbers is already taken. In the last three cases nothing is saved.
    /// </returns>
    /// <remarks>
    /// The check of the game and the save are one step that no other append
    /// to the same game can come between, so of two appends made from the
    /// same loaded game, at most one is saved; an append that returns without
    /// saving gets one of the other results above, as the game stands when it
    /// is checked. Nothing is held between <see cref="LoadAsync"/> and this call.
    /// </remarks>
    Task<AppendResult> AppendMovesAsync(
        string ownerId,
        Guid gameId,
        int firstHalfMoveNumber,
        IReadOnlyList<PlayedMove> moves,
        GameStatus statusAfter,
        CancellationToken cancellationToken);

    /// <summary>
    /// Counts a hint in the position before half-move
    /// <paramref name="halfMoveNumber"/>, unless that position has been
    /// counted already, provided the game is still in that position. Nothing
    /// else about the game changes, its update time included.
    /// </summary>
    /// <param name="ownerId">The id of the account the game belongs to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="halfMoveNumber">
    /// The half-move the hint is for: the
    /// <see cref="SavedGame.NextHalfMoveNumber"/> of the game the caller loaded
    /// and found the hint in.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the count, which then changes nothing. A count that has
    /// happened is always reported as one.
    /// </param>
    /// <returns>
    /// <see cref="HintCounted"/>, also when an earlier call counted the same
    /// position; <see cref="GameNotFound"/> when no game with
    /// <paramref name="gameId"/> belongs to <paramref name="ownerId"/>;
    /// <see cref="GameFinished"/> when the game is over; or
    /// <see cref="HalfMoveConflict"/> when the game does not have exactly
    /// <c><paramref name="halfMoveNumber"/> - 1</c> moves. In the last three
    /// cases nothing is changed.
    /// </returns>
    /// <remarks>
    /// The check of the game and the count are one step that no other count
    /// or append to the same game can come between, so two counts in the same
    /// position at once count it once, and a count that finds a move saved
    /// since the caller loaded the game counts nothing. Nothing is held
    /// between <see cref="LoadAsync"/> and this call.
    /// </remarks>
    Task<HintCountResult> CountHintAsync(string ownerId, Guid gameId, int halfMoveNumber, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a game that is still being played as a loss for the player's
    /// side, by resignation. Nothing else about the game changes: its moves
    /// and its hint count stay as they are.
    /// </summary>
    /// <param name="ownerId">The id of the account the game belongs to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="cancellationToken">
    /// Cancels the resignation, which then changes nothing. A resignation
    /// that has happened is always reported as one.
    /// </param>
    /// <returns>
    /// <see cref="GameResigned"/> with the game as the resignation left it;
    /// <see cref="GameNotFound"/> when no game with <paramref name="gameId"/>
    /// belongs to <paramref name="ownerId"/>; or <see cref="GameFinished"/>
    /// when the game is already over. In the last two cases nothing is
    /// changed.
    /// </returns>
    /// <remarks>
    /// A resignation and an append to the same game run one after the other,
    /// and whichever comes second finds what the first saved: an append after
    /// a resignation finds the game over and saves nothing; a resignation
    /// after an append ends the game with that append's moves in it, unless
    /// they ended it first. The game is finished once, by one of them, and
    /// never reopened. The game returned is read in the same step as the
    /// resignation, so no move saved after it appears in it. Nothing is held
    /// between <see cref="LoadAsync"/> and this call.
    /// </remarks>
    Task<ResignResult> ResignAsync(string ownerId, Guid gameId, CancellationToken cancellationToken);
}
