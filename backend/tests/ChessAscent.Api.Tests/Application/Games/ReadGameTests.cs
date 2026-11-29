using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Engine;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory.
public sealed class ReadGameTests
{
    private readonly FakeSavedGames _savedGames = new();
    private readonly ListLogger<ReadGame> _logger = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnOwnGameIsFoundWithItsBoardRebuilt()
    {
        _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4", "e7e5");
        var expected = GameData.Rules.NewGame();
        expected.Play("e2e4", "e7e5");

        var result = await UseCase().RunAsync(FakeSavedGames.OwnerId, SavedGames.GameId, Cancellation);

        var found = result.Value.Should().BeOfType<GameFound>().Subject;
        found.Game.Should().BeSameAs(_savedGames.Stored);
        found.Board.Fen.Should().Be(expected.Fen);
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    // A resignation ends a game the board knows nothing about.
    [Fact]
    public async Task AFinishedGameIsFoundThoughItsBoardIsNotOver()
    {
        _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4") with
        {
            Status = GameProgress.Finished,
            Result = GameResult.BlackWins,
            EndReason = GameEndReason.Resignation,
        };

        var result = await UseCase().RunAsync(FakeSavedGames.OwnerId, SavedGames.GameId, Cancellation);

        result.Value.Should().BeOfType<GameFound>().Which.Board.Status.Value.Should().Be(new Ongoing());
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AnotherPlayersGameIsNotFound()
    {
        _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White);

        var result = await UseCase().RunAsync("someone-else", SavedGames.GameId, Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AGameThatDoesNotExistIsNotFound()
    {
        var result = await UseCase().RunAsync(FakeSavedGames.OwnerId, Guid.NewGuid(), Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
    }

    public static TheoryData<string, string> BrokenGames => new()
    {
        { "illegal", "half-move 1 is illegal" },
        { "gap", "its half-move numbers have a gap" },
        { "ongoing but over", "it is saved as ongoing, but its moves end it" },
    };

    [Theory]
    [MemberData(nameof(BrokenGames))]
    public async Task ABrokenSavedGameIsAFaultAndIsLoggedWithItsId(string broken, string reason)
    {
        _savedGames.Stored = broken switch
        {
            "illegal" => SavedGames.Unchecked(new PlayedMove("e2e5", "e5")),
            "gap" => SavedGames.Ongoing(Opponent.None, Side.White, "e2e4") with { MovesNumberedInOrder = false },
            _ => SavedGames.Ongoing(Opponent.None, Side.White, GameRequests.FoolsMate),
        };

        var result = await UseCase().RunAsync(FakeSavedGames.OwnerId, SavedGames.GameId, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Saved game {SavedGames.GameId} cannot be rebuilt: {reason}."));
    }

    private ReadGame UseCase() => new(_savedGames, GameData.Rules, _logger);
}
