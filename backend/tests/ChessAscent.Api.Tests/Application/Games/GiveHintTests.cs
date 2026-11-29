using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Application.Hints;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Engine;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory and a hint provider
// whose answers each test writes. Both write their calls into one list, so a
// test sees the order of the steps: the load, the hint engine, and the count,
// with nothing held in between (the saved games have no call that holds
// anything).
public sealed class GiveHintTests
{
    private readonly List<string> _events = [];
    private readonly FakeSavedGames _savedGames;
    private readonly ListLogger<GiveHint> _logger = new();

    public GiveHintTests() => _savedGames = new FakeSavedGames(_events);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnThePlayersTurnTheEngineIsAskedAfterTheLoadAndTheHintIsCountedAfterIt()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4", "e7e5");
        var hints = RecordingHintProvider.Answering(_events, _ => new HintMove("g1f3"));

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 3, Cancellation);

        var given = result.Value.Should().BeOfType<HintGiven>().Subject;
        given.Move.Uci.Should().Be("g1f3");
        given.Move.From.ToString().Should().Be("g1");
        given.Move.To.ToString().Should().Be("f3");
        _events.Should().Equal(FakeSavedGames.Load, RecordingHintProvider.Asked, FakeSavedGames.CountHint);
        hints.Calls.Should().ContainSingle().Which.Should().Equal("e2e4", "e7e5");
        var count = _savedGames.HintsCounted.Should().ContainSingle().Subject;
        count.OwnerId.Should().Be(FakeSavedGames.OwnerId);
        count.GameId.Should().Be(game.Id);
        count.HalfMoveNumber.Should().Be(3);
        _logger.Entries.Should().BeEmpty();
    }

    // The computer's first move comes with the new game, so the hint is for
    // Black's reply to it, and the provider is given that move.
    [Fact]
    public async Task AsBlackTheHintIsForTheReplyToTheComputersFirstMove()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.Black, "e2e4");
        var hints = RecordingHintProvider.Answering(_events, _ => new HintMove("e7e5"));

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 2, Cancellation);

        result.Value.Should().BeOfType<HintGiven>().Which.Move.Uci.Should().Be("e7e5");
        hints.Calls.Should().ContainSingle().Which.Should().Equal("e2e4");
        _savedGames.HintsCounted.Should().ContainSingle().Which.HalfMoveNumber.Should().Be(2);
    }

    [Fact]
    public async Task AGameThatDoesNotExistIsNotFoundAndNothingElseIsAsked()
    {
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, Guid.NewGuid(), 1, Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AnotherPlayersGameIsNotFoundAndNothingElseIsAsked()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync("someone-else", game.Id, 1, Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _events.Should().Equal(FakeSavedGames.Load);
        hints.Calls.Should().BeEmpty();
    }

    // The opponent is checked before the status and the half-move number, so
    // a game without the computer is refused as one whatever else is true of it.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 5)]
    public async Task AGameWithNoOpponentIsRefusedFirstAndTheEngineIsNotAsked(bool finished, int halfMoveNumber)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White) with
        {
            Status = finished ? GameProgress.Finished : GameProgress.Ongoing,
        };
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, halfMoveNumber, Cancellation);

        result.Value.Should().BeOfType<HintWithoutComputer>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    // Saved moves the rules refuse, and a stale number: the saved status is
    // checked first.
    [Fact]
    public async Task AFinishedGameIsRefusedBeforeTheHalfMoveNumberOrItsSavedMovesAreChecked()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5")) with
        {
            Opponent = Opponent.Computer(800),
            Status = GameProgress.Finished,
            Result = GameResult.BlackWins,
            EndReason = GameEndReason.Resignation,
        };
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 7, Cancellation);

        result.Value.Should().BeOfType<GameFinished>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    // After e4 and e5 the next half-move is 3.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task AHintForAnotherHalfMoveThanTheNextIsRefusedBeforeTheEngineIsAsked(int halfMoveNumber)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4", "e7e5");
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, halfMoveNumber, Cancellation);

        result.Value.Should().BeOfType<HalfMoveConflict>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AStaleHalfMoveNumberIsRefusedBeforeABrokenSavedGameIsReplayed()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5")) with
        {
            Opponent = Opponent.Computer(800),
        };
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 1, Cancellation);

        result.Value.Should().BeOfType<HalfMoveConflict>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task ABrokenSavedGameIsAFaultAndIsLoggedWithItsId()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5")) with
        {
            Opponent = Opponent.Computer(800),
        };
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 2, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Saved game {game.Id} cannot be rebuilt: half-move 1 is illegal."));
    }

    // Saved as no request saves a computer game.
    [Theory]
    [InlineData("computer to move", "it is saved with the computer to move")]
    [InlineData("other start", "it does not start from the standard starting position")]
    public async Task AComputerGameTheComputerCannotPlayOnIsAFaultAndTheEngineIsNotAsked(string saved, string reason)
    {
        var game = _savedGames.Stored = saved == "computer to move"
            ? SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4")
            : SavedGames.Ongoing(Opponent.Computer(800), Side.White) with { StartingFen = "k7/8/8/8/8/8/8/KR6 w - - 0 1" };
        var hints = new FakeHintProvider();

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, game.NextHalfMoveNumber, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Computer game {game.Id} cannot be played: {reason}."));
    }

    // The reason is for the log, and the provider logs it itself; the result
    // carries none of it.
    [Fact]
    public async Task WhenTheEngineGivesNoHintNothingIsCountedOrLogged()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var hints = RecordingHintProvider.Answering(_events, _ => new HintFailed("secret-reason-for-the-log"));

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 1, Cancellation);

        result.Value.Should().BeOfType<HintUnavailable>();
        result.ToString().Should().NotContain("secret");
        _events.Should().Equal(FakeSavedGames.Load, RecordingHintProvider.Asked);
        _logger.Entries.Should().BeEmpty();
    }

    // The illegal move is one for Black when White is to move.
    public static TheoryData<string, string> FaultyHints => new()
    {
        { "illegal move", "the hint engine chose a move that is not legal in the position" },
        { "invalid history", "the hint engine refused half-move 1 of the game" },
        { "game over", "the hint engine found the game already over" },
    };

    [Theory]
    [MemberData(nameof(FaultyHints))]
    public async Task AHintThatMeansTheServerIsAtFaultCountsNothingAndIsLoggedWithTheGameId(string reply, string reason)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var hints = RecordingHintProvider.Answering(_events, _ => reply switch
        {
            "illegal move" => new HintMove("e7e5"),
            "invalid history" => new InvalidMoveInHistory(0, new IllegalMove("e2e4")),
            _ => new GameAlreadyOver(new Checkmate(Side.White)),
        });

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 1, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load, RecordingHintProvider.Asked);
        _logger.Entries.Should().Equal((LogLevel.Error, $"No hint can be given in game {game.Id}: {reason}."));
    }

    // The game moved on, or ended, or was not the player's, between the load
    // and the count: what the count found is the answer, and it counted nothing.
    public static TheoryData<string> RefusedCounts => new() { "not found", "finished", "conflict" };

    [Theory]
    [MemberData(nameof(RefusedCounts))]
    public async Task ACountTheSavedGamesRefuseIsAnsweredAsTheyAnswered(string refusal)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        _savedGames.CountHintAnswer = _ => refusal switch
        {
            "not found" => new GameNotFound(),
            "finished" => new GameFinished(),
            _ => new HalfMoveConflict(),
        };
        var hints = RecordingHintProvider.Answering(_events, _ => new HintMove("e2e4"));

        var result = await UseCase(hints).RunAsync(FakeSavedGames.OwnerId, game.Id, 1, Cancellation);

        result.Value.Should().BeOfType(refusal switch
        {
            "not found" => typeof(GameNotFound),
            "finished" => typeof(GameFinished),
            _ => typeof(HalfMoveConflict),
        });
        _events.Should().Equal(FakeSavedGames.Load, RecordingHintProvider.Asked, FakeSavedGames.CountHint);
    }

    private GiveHint UseCase(FakeHintProvider hints) => new(_savedGames, GameData.Rules, hints, _logger);
}
