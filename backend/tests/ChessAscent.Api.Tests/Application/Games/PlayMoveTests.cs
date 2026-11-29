using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory and an opponent whose
// answers each test writes. The saved games and the opponent write their
// calls into one list, so a test sees the order of the steps: the load, the
// computer's reply, and the save, with nothing held in between (the saved
// games have no call that holds anything).
public sealed class PlayMoveTests
{
    private const string OpponentAsked = "opponent";

    private readonly List<string> _events = [];
    private readonly FakeSavedGames _savedGames;
    private readonly ListLogger<PlayMove> _logger = new();

    public PlayMoveTests() => _savedGames = new FakeSavedGames(_events);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AgainstNobodyTheMoveIsSavedAloneAndTheAnswerIsTheGameAsSaved()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4");
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e7e5", 2, Cancellation);

        var saved = result.Value.Should().BeOfType<MoveSaved>().Subject;
        _events.Should().Equal(FakeSavedGames.Load, FakeSavedGames.Append);
        computer.Calls.Should().BeEmpty();
        var append = _savedGames.Appended.Should().ContainSingle().Subject;
        append.OwnerId.Should().Be(FakeSavedGames.OwnerId);
        append.GameId.Should().Be(game.Id);
        append.FirstHalfMoveNumber.Should().Be(2);
        append.Moves.Should().Equal(new PlayedMove("e7e5", "e5"));
        append.StatusAfter.Value.Should().Be(new Ongoing());
        saved.Game.Moves.Should().Equal(new PlayedMove("e2e4", "e4"), new PlayedMove("e7e5", "e5"));
        saved.Game.UpdatedAt.Should().Be(FakeSavedGames.AppendedAt);
        saved.Game.HintCount.Should().Be(2);
        saved.Game.CreatedAt.Should().Be(game.CreatedAt);
        saved.Board.History.Select(move => move.Uci).Should().Equal("e2e4", "e7e5");
    }

    [Fact]
    public async Task AgainstTheComputerItIsAskedAfterTheLoadAndBeforeTheSaveAndBothMovesAreSavedTogether()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(1200), Side.White);
        var computer = Answering(_ => new OpponentMove("e7e5"));

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e4", 1, Cancellation);

        var saved = result.Value.Should().BeOfType<MoveSaved>().Subject;
        _events.Should().Equal(FakeSavedGames.Load, OpponentAsked, FakeSavedGames.Append);
        computer.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(new OpponentCall(["e2e4"], 1200));
        var append = _savedGames.Appended.Should().ContainSingle().Subject;
        append.FirstHalfMoveNumber.Should().Be(1);
        append.Moves.Should().Equal(new PlayedMove("e2e4", "e4"), new PlayedMove("e7e5", "e5"));
        saved.Board.History.Select(move => move.Uci).Should().Equal("e2e4", "e7e5");
    }

    // Fool's mate, played by the player as Black: the game is over, so the
    // computer has no reply to make.
    [Fact]
    public async Task AMoveThatEndsTheGameIsSavedWithTheEndWithoutAskingTheComputer()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.Black, "f2f3", "e7e5", "g2g4");
        _savedGames.AppendAnswer = _ =>
            new MovesAppended(FakeSavedGames.AppendedAt, GameProgress.Finished, GameResult.BlackWins, GameEndReason.Checkmate, 0);
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "d8h4", 4, Cancellation);

        var saved = result.Value.Should().BeOfType<MoveSaved>().Subject;
        computer.Calls.Should().BeEmpty();
        _savedGames.Appended.Should().ContainSingle().Which.StatusAfter.Value.Should().Be(new Checkmate(Side.Black));
        saved.Game.Status.Should().Be(GameProgress.Finished);
        saved.Game.Result.Should().Be(GameResult.BlackWins);
        saved.Game.EndReason.Should().Be(GameEndReason.Checkmate);
    }

    [Fact]
    public async Task AGameThatDoesNotExistIsNotFoundAndNothingElseIsAsked()
    {
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, Guid.NewGuid(), "e2e4", 1, Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AnotherPlayersGameIsNotFoundAndNothingElseIsAsked()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync("someone-else", game.Id, "e2e4", 1, Cancellation);

        result.Value.Should().BeOfType<GameNotFound>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AFinishedGameRefusesTheMoveBeforeItsSavedMovesAreReplayed()
    {
        // Saved moves the rules refuse: the saved status is checked first.
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5")) with
        {
            Status = GameProgress.Finished,
            Result = GameResult.WhiteWins,
            EndReason = GameEndReason.Resignation,
        };
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e4", 2, Cancellation);

        result.Value.Should().BeOfType<GameFinished>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    // A stale number is refused before any rule is checked, so an illegal
    // move, and a broken saved game, get the conflict too, and the computer
    // is not asked.
    [Theory]
    [InlineData("g1f3", 1)]
    [InlineData("g1f3", 2)]
    [InlineData("g1f3", 4)]
    [InlineData("e2e5", 2)]
    public async Task AStaleHalfMoveNumberIsRefusedBeforeTheMoveIsCheckedOrTheComputerAsked(string uci, int halfMoveNumber)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4", "e7e5");
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, uci, halfMoveNumber, Cancellation);

        result.Value.Should().BeOfType<HalfMoveConflict>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AStaleHalfMoveNumberIsRefusedBeforeABrokenSavedGameIsReplayed()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5"));
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e7e5", 1, Cancellation);

        result.Value.Should().BeOfType<HalfMoveConflict>();
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AnIllegalMoveIsRefusedWithNothingSavedAndTheComputerNotAsked()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e5", 1, Cancellation);

        result.Value.Should().BeOfType<IllegalMove>().Which.Uci.Should().Be("e2e5");
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task TextThatIsNotAMoveIsRefusedWithNothingSavedAndTheComputerNotAsked()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "zz9", 1, Cancellation);

        result.Value.Should().BeOfType<MalformedMove>();
        _events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task WhenTheComputerGivesNoReplyNothingIsSaved()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var computer = Answering(_ => new OpponentFailed("the engine is not running"));

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e4", 1, Cancellation);

        result.Value.Should().BeOfType<OpponentUnavailable>();
        _events.Should().Equal(FakeSavedGames.Load, OpponentAsked);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AReplyThatMeansTheServerIsAtFaultSavesNothingAndIsLoggedWithTheGameId()
    {
        // A move for White, after the player's move as White.
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        var computer = Answering(_ => new OpponentMove("d2d4"));

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e4", 1, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load, OpponentAsked);
        _logger.Entries.Should().Equal(
            (LogLevel.Error, $"Computer game {game.Id} cannot be played: it chose a move that is not legal in the position."));
    }

    [Fact]
    public async Task ABrokenSavedGameIsAFaultAndIsLoggedWithItsId()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5"));
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e7e5", 2, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Saved game {game.Id} cannot be rebuilt: half-move 1 is illegal."));
    }

    // Saved as no request saves a computer game, so the player's move is not
    // played for the computer's side.
    [Theory]
    [InlineData("computer to move", "it is saved with the computer to move")]
    [InlineData("other start", "it does not start from the standard starting position")]
    public async Task AComputerGameTheComputerCannotPlayOnIsAFaultAndTheComputerIsNotAsked(string saved, string reason)
    {
        var game = _savedGames.Stored = saved == "computer to move"
            ? SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4")
            : SavedGames.Ongoing(Opponent.Computer(800), Side.White) with { StartingFen = "k7/8/8/8/8/8/8/KR6 w - - 0 1" };
        var computer = new FakeOpponent();

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, saved == "computer to move" ? "e7e5" : "b1b2", game.NextHalfMoveNumber, Cancellation);

        result.Value.Should().BeOfType<GameFault>();
        _events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Computer game {game.Id} cannot be played: {reason}."));
    }

    // The game moved on, or ended, or was not the player's, between the load
    // and the save: what the save found is the answer, and it saved nothing.
    public static TheoryData<string> RefusedSaves => new() { "not found", "finished", "conflict" };

    [Theory]
    [MemberData(nameof(RefusedSaves))]
    public async Task ASaveTheSavedGamesRefuseIsAnsweredAsTheyAnswered(string refusal)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White);
        _savedGames.AppendAnswer = _ => refusal switch
        {
            "not found" => new GameNotFound(),
            "finished" => new GameFinished(),
            _ => new HalfMoveConflict(),
        };
        var computer = Answering(_ => new OpponentMove("e7e5"));

        var result = await UseCase(computer).RunAsync(FakeSavedGames.OwnerId, game.Id, "e2e4", 1, Cancellation);

        result.Value.Should().BeOfType(refusal switch
        {
            "not found" => typeof(GameNotFound),
            "finished" => typeof(GameFinished),
            _ => typeof(HalfMoveConflict),
        });
        _events.Should().Equal(FakeSavedGames.Load, OpponentAsked, FakeSavedGames.Append);
    }

    private PlayMove UseCase(FakeOpponent computer) => new(_savedGames, GameData.Rules, computer, _logger);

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
