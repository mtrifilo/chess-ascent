using ChessAscent.Api.Domain.Games;

namespace ChessAscent.Api.Application.Games;

/// <summary>A page of a player's ongoing or finished games, most recent activity first.</summary>
/// <remarks>
/// Listing has one outcome, a page, which is empty when there are no games,
/// so its result is the page itself rather than a union of one case.
/// </remarks>
internal sealed class ListGames(ISavedGames savedGames)
{
    /// <summary>The page of the player's games with <paramref name="status"/> that comes after <paramref name="after"/>.</summary>
    /// <param name="playerId">The id of the account whose games are listed.</param>
    /// <param name="status">Whether to list the ongoing games or the finished ones.</param>
    /// <param name="after">Where the previous page ended, or <c>null</c> for the first page.</param>
    /// <param name="pageSize">The most games the page holds, at least 1.</param>
    /// <param name="cancellationToken">Cancels the query; the call then throws <see cref="OperationCanceledException"/>.</param>
    public Task<GameSummaryPage> RunAsync(
        string playerId, GameProgress status, GameListCursor? after, int pageSize, CancellationToken cancellationToken) =>
        savedGames.ListAsync(playerId, status, after, pageSize, cancellationToken);
}
