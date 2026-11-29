using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory and an opponent whose
// answers each test writes: no host, no database and no engine.
public sealed class CreateGameTests
{
    private const string PlayerId = "player-1";
    private const string OpponentAsked = "opponent";

    private readonly List<string> _events = [];
    private readonly FakeSavedGames _savedGames;
    private readonly ListLogger<CreateGame> _logger = new();

    public CreateGameTests() => _savedGames = new FakeSavedGames(_events);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AsWhiteAgainstTheComputerTheGameIsCreatedWithNoMovesWithoutAskingTheComputer()
    {
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(PlayerId, Side.White, Opponent.Computer(1000), Cancellation);

        var created = result.Value.Should().BeOfType<GameCreated>().Subject;
        computer.Calls.Should().BeEmpty();
        var saved = _savedGames.Created.Should().ContainSingle().Subject;
        saved.OwnerId.Should().Be(PlayerId);
        saved.PlayerSide.Should().Be(Side.White);
        saved.Opponent.Should().Be(Opponent.Computer(1000));
        saved.StartingFen.Should().Be(GameData.StartingFen);
        saved.Moves.Should().BeEmpty();
        saved.StatusAfter.Value.Should().Be(new Ongoing());
        created.Game.Id.Should().Be(FakeSavedGames.CreatedId);
        created.Board.Fen.Should().Be(GameData.StartingFen);
        created.Board.History.Should().BeEmpty();
    }

    [Fact]
    public async Task AsBlackAgainstTheComputerItsFirstMoveIsAskedForBeforeTheGameIsSavedWithIt()
    {
        var computer = Answering(_ => new OpponentMove("e2e4"));

        var result = await UseCase(computer).RunAsync(PlayerId, Side.Black, Opponent.Computer(1000), Cancellation);

        var created = result.Value.Should().BeOfType<GameCreated>().Subject;
        _events.Should().Equal(OpponentAsked, FakeSavedGames.Create);
        computer.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new OpponentCall([], 1000));
        var saved = _savedGames.Created.Should().ContainSingle().Subject;
        saved.StartingFen.Should().Be(GameData.StartingFen);
        saved.Moves.Should().Equal(new PlayedMove("e2e4", "e4"));
        saved.StatusAfter.Value.Should().Be(new Ongoing());
        created.Game.Moves.Should().Equal(new PlayedMove("e2e4", "e4"));
        created.Board.History.Select(move => move.Uci).Should().Equal("e2e4");
    }

    [Theory]
    [InlineData(Side.White)]
    [InlineData(Side.Black)]
    public async Task WithNobodyOnTheOtherSideTheGameIsCreatedWithNoMoves(Side playerSide)
    {
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(PlayerId, playerSide, Opponent.None, Cancellation);

        result.Value.Should().BeOfType<GameCreated>();
        computer.Calls.Should().BeEmpty();
        _savedGames.Created.Should().ContainSingle().Which.Moves.Should().BeEmpty();
    }

    [Fact]
    public async Task WhenTheComputerGivesNoFirstMoveNothingIsCreated()
    {
        var computer = Answering(_ => new OpponentFailed("the engine is not running"));

        var result = await UseCase(computer).RunAsync(PlayerId, Side.Black, Opponent.Computer(800), Cancellation);

        result.Value.Should().BeOfType<OpponentUnavailable>();
        _events.Should().Equal(OpponentAsked);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AFirstMoveThatMeansTheServerIsAtFaultCreatesNothingAndIsLogged()
    {
        // A move for Black, when White moves first.
        var computer = Answering(_ => new OpponentMove("e7e5"));

        var result = await UseCase(computer).RunAsync(PlayerId, Side.Black, Opponent.Computer(800), Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(OpponentAsked);
        _logger.Entries.Should().Equal(
            (LogLevel.Error, "A computer game cannot be started: it chose a move that is not legal in the position."));
    }

    private CreateGame UseCase(FakeOpponent computer) => new(_savedGames, GameData.Rules, computer, _logger);

    // An opponent that writes its calls into the same list as the saved games.
    private FakeOpponent Answering(Func<OpponentCall, OpponentReply> reply) => new()
    {
        Answer = (call, _) =>
        {
            _events.Add(OpponentAsked);
            return Task.FromResult(reply(call));
        },
    };
}
