using ChessAscent.Api.Application.Games;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Engine;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Games;
using ChessAscent.Chess;
using Microsoft.Extensions.Logging;

namespace ChessAscent.Api.Tests.Application.Games;

// The use case on its own, with saved games in memory.
public sealed class ResignGameTests
{
    private readonly FakeSavedGames _savedGames = new();
    private readonly ListLogger<ResignGame> _logger = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // After 1. e4 it is Black's turn, so White resigns on the other side's
    // turn and Black on its own.
    [Theory]
    [InlineData(Side.White, GameResult.BlackWins)]
    [InlineData(Side.Black, GameResult.WhiteWins)]
    public async Task AnOngoingGameIsResignedAfterTheLoadWhoeverIsToMove(Side playerSide, GameResult result)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, playerSide, "e2e4");

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        var resigned = outcome.Value.Should().BeOfType<ResignationSaved>().Subject;
        _savedGames.Events.Should().Equal(FakeSavedGames.Load, FakeSavedGames.Resign);
        _savedGames.Resigned.Should().Equal((FakeSavedGames.OwnerId, game.Id));
        resigned.Game.Status.Should().Be(GameProgress.Finished);
        resigned.Game.Result.Should().Be(result);
        resigned.Game.EndReason.Should().Be(GameEndReason.Resignation);
        resigned.Game.UpdatedAt.Should().Be(FakeSavedGames.ResignedAt);
        resigned.Board.History.Select(move => move.Uci).Should().Equal("e2e4");
        _logger.Entries.Should().BeEmpty();
    }

    // A move saved by another request between the load and the resignation
    // is in the game the saved games read back, and so in the answer.
    [Fact]
    public async Task TheAnswerIsTheGameAsTheResignationLeftItNotAsItWasLoaded()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4");
        var afterAnotherMove = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4", "e7e5") with
        {
            Status = GameProgress.Finished,
            Result = GameResult.BlackWins,
            EndReason = GameEndReason.Resignation,
        };
        _savedGames.ResignAnswer = _ => new GameResigned(afterAnotherMove);

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        var resigned = outcome.Value.Should().BeOfType<ResignationSaved>().Subject;
        resigned.Game.Should().BeSameAs(afterAnotherMove);
        resigned.Board.History.Select(move => move.Uci).Should().Equal("e2e4", "e7e5");
    }

    // Resigning asks no engine anything, so a computer game is resigned as
    // any other, whoever is to move in what is saved.
    [Fact]
    public async Task AComputerGameSavedWithTheComputerToMoveIsStillResigned()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.Computer(800), Side.White, "e2e4");

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        outcome.Value.Should().BeOfType<ResignationSaved>().Which.Game.Result.Should().Be(GameResult.BlackWins);
        _savedGames.Events.Should().Equal(FakeSavedGames.Load, FakeSavedGames.Resign);
        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AGameThatDoesNotExistIsNotFoundAndNothingIsResigned()
    {
        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, Guid.NewGuid(), Cancellation);

        outcome.Value.Should().BeOfType<GameNotFound>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
    }

    [Fact]
    public async Task AnotherPlayersGameIsNotFoundAndNothingIsResigned()
    {
        _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White);

        var outcome = await UseCase().RunAsync("someone-else", SavedGames.GameId, Cancellation);

        outcome.Value.Should().BeOfType<GameNotFound>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
    }

    // Saved moves the rules refuse: the saved status is checked first, so a
    // finished game is never replayed.
    [Fact]
    public async Task AFinishedGameIsRefusedBeforeItsSavedMovesAreReplayedAndNothingIsResigned()
    {
        var game = _savedGames.Stored = SavedGames.Unchecked(new PlayedMove("e2e5", "e5")) with
        {
            Status = GameProgress.Finished,
            Result = GameResult.WhiteWins,
            EndReason = GameEndReason.Checkmate,
        };

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        outcome.Value.Should().BeOfType<GameFinished>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().BeEmpty();
    }

    public static TheoryData<string, string> BrokenGames => new()
    {
        { "illegal", "half-move 1 is illegal" },
        { "gap", "its half-move numbers have a gap" },
        { "ongoing but over", "it is saved as ongoing, but its moves end it" },
    };

    [Theory]
    [MemberData(nameof(BrokenGames))]
    public async Task ABrokenOngoingGameIsAFaultLoggedWithItsIdAndIsNotResigned(string broken, string reason)
    {
        _savedGames.Stored = broken switch
        {
            "illegal" => SavedGames.Unchecked(new PlayedMove("e2e5", "e5")),
            "gap" => SavedGames.Ongoing(Opponent.None, Side.White, "e2e4") with { MovesNumberedInOrder = false },
            _ => SavedGames.Ongoing(Opponent.None, Side.White, GameRequests.FoolsMate),
        };

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, SavedGames.GameId, Cancellation);

        outcome.Value.Should().BeOfType<GameFault>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Saved game {SavedGames.GameId} cannot be rebuilt: {reason}."));
    }

    // The game ended, or stopped being the player's, between the load and the
    // resignation: what the saved games found is the answer.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AResignationTheSavedGamesRefuseIsAnsweredAsTheyAnswered(bool finished)
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4");
        _savedGames.ResignAnswer = _ => finished ? new GameFinished() : new GameNotFound();

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        outcome.Value.Should().BeOfType(finished ? typeof(GameFinished) : typeof(GameNotFound));
        _savedGames.Events.Should().Equal(FakeSavedGames.Load, FakeSavedGames.Resign);
        _logger.Entries.Should().BeEmpty();
    }

    // The game read back with the resignation is rebuilt for the answer; one
    // that is broken by then has been resigned, and is answered as a fault.
    [Fact]
    public async Task AGameReadBackBrokenAfterTheResignationIsAFaultLoggedWithItsId()
    {
        var game = _savedGames.Stored = SavedGames.Ongoing(Opponent.None, Side.White, "e2e4");
        _savedGames.ResignAnswer = _ => new GameResigned(game with
        {
            Status = GameProgress.Finished,
            Result = GameResult.BlackWins,
            EndReason = GameEndReason.Resignation,
            MovesNumberedInOrder = false,
        });

        var outcome = await UseCase().RunAsync(FakeSavedGames.OwnerId, game.Id, Cancellation);

        outcome.Value.Should().BeOfType<GameFault>();
        _savedGames.Events.Should().Equal(FakeSavedGames.Load, FakeSavedGames.Resign);
        _logger.Entries.Should().Equal((LogLevel.Error, $"Saved game {game.Id} cannot be rebuilt: its half-move numbers have a gap."));
    }

    private ResignGame UseCase() => new(_savedGames, GameData.Rules, _logger);
}
