using ChessAscent.Chess;

namespace ChessAscent.Api.Domain.Games;

/// <summary>A game as it is saved, with its moves in the order they were played.</summary>
/// <param name="Id">The game's id.</param>
/// <param name="PlayerSide">The side the player has.</param>
/// <param name="Opponent">Who plays the other side.</param>
/// <param name="StartingFen">
/// The position the game started from. With the UCI form of
/// <paramref name="Moves"/>, this is what <see cref="IChessRules.Load"/>
/// rebuilds the current position from.
/// </param>
/// <param name="Status">Whether the game is still being played.</param>
/// <param name="Result">How the game ended; <c>null</c> while it is ongoing.</param>
/// <param name="EndReason">Why the game ended; <c>null</c> while it is ongoing.</param>
/// <param name="CreatedAt">When the game was created.</param>
/// <param name="UpdatedAt">When the game was created, last had a move saved, or was resigned.</param>
/// <param name="HintCount">The number of positions the player was given a hint in.</param>
/// <param name="Moves">
/// The moves, oldest first. When <paramref name="MovesNumberedInOrder"/>,
/// the move at index <c>i</c> has half-move number <c>i + 1</c>.
/// </param>
/// <param name="MovesNumberedInOrder">
/// Whether the saved half-move numbers run 1, 2, 3 and so on with no gap, as
/// the game store writes them. False only when something else wrote to the
/// Moves table; the moves are still in number order, but
/// <see cref="NextHalfMoveNumber"/> is then not the number the next move can
/// be saved at.
/// </param>
// LEARN: A record's generated Equals compares each component with its own
// Equals, which for a list is reference equality: two loads of the same game
// hold two different lists, so they are never == each other. A Java record
// would call List.equals and compare the moves. Compare saved games by their
// members (or the moves with SequenceEqual) instead.
public sealed record SavedGame(
    Guid Id,
    Side PlayerSide,
    Opponent Opponent,
    string StartingFen,
    GameProgress Status,
    GameResult? Result,
    GameEndReason? EndReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int HintCount,
    IReadOnlyList<PlayedMove> Moves,
    bool MovesNumberedInOrder)
{
    /// <summary>
    /// The half-move number the next move will have, which is the first
    /// half-move number to save the next moves at.
    /// </summary>
    public int NextHalfMoveNumber => Moves.Count + 1;
}
