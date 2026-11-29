namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Where a page of a player's games ends: the last activity time and id of
/// its last game. The next page holds the games that come after it in the
/// list's order, most recent activity first and then by id.
/// </summary>
/// <remarks>
/// It positions the next page among the caller's own games only, so a cursor
/// a client makes up shows nothing it could not list anyway.
/// </remarks>
/// <param name="UpdatedAt">The last game's last activity time, as the database holds it.</param>
/// <param name="Id">The last game's id.</param>
public readonly record struct GameListCursor(DateTimeOffset UpdatedAt, Guid Id);
