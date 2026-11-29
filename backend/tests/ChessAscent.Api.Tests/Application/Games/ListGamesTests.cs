using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory.
public sealed class ListGamesTests
{
    private readonly FakeSavedGames _savedGames = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(GameProgress.Ongoing)]
    [InlineData(GameProgress.Finished)]
    public async Task ThePlayersPageAfterTheCursorIsAskedForAndReturnedAsItIs(GameProgress status)
    {
        var cursor = new GameListCursor(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero), Guid.NewGuid());
        var summary = new GameSummary(
            Guid.NewGuid(), Side.Black, OpponentKind.Computer, 800, status, null, null, 3, 0, cursor.UpdatedAt.AddMinutes(-1));
        _savedGames.Page = new GameSummaryPage([summary], Next: new GameListCursor(summary.UpdatedAt, summary.Id));

        var page = await new ListGames(_savedGames).RunAsync(FakeSavedGames.OwnerId, status, cursor, 7, Cancellation);

        page.Should().BeSameAs(_savedGames.Page);
        _savedGames.Listed.Should().Equal((FakeSavedGames.OwnerId, status, cursor, 7));
    }

    [Fact]
    public async Task TheFirstPageIsAskedForWithNoCursor()
    {
        var page = await new ListGames(_savedGames).RunAsync(FakeSavedGames.OwnerId, GameProgress.Ongoing, after: null, 20, Cancellation);

        page.Games.Should().BeEmpty();
        _savedGames.Listed.Should().Equal((FakeSavedGames.OwnerId, GameProgress.Ongoing, null, 20));
    }
}
