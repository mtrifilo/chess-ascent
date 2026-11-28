using System.Net;
using System.Text.Json.Nodes;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Api.Tests.Infrastructure.Engine;
using ChessAscent.Api.Tests.Infrastructure.Games;
using ChessAscent.Api.Tests.Web.Accounts;
using ChessAscent.Api.Web.Games;
using ChessAscent.Api.Web.Security;
using ChessAscent.Chess;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using static ChessAscent.Api.Tests.Web.Games.GameRequests;
using AccountData = ChessAscent.Api.Tests.Web.Accounts.Accounts;

namespace ChessAscent.Api.Tests.Web.Games;

// Each test's HttpClient keeps the cookies the API sets, as a browser would,
// so a client that registered is that player's browser. Every game a test
// reads belongs to an account the test registered itself.
public sealed class GameEndpointsTests(ApiFactory factory, PostgresFixture postgres) : IClassFixture<ApiFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("white", Side.White)]
    [InlineData("black", Side.Black)]
    public async Task CreateStartsAGameFromTheStartingPositionThatReadsBackTheSame(string playerSide, Side expected)
    {
        using var client = await SignedInClientAsync();

        using var response = await client.PostGameAsync(playerSide);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.ReadGameAsync();
        response.Headers.Location.Should().Be(new Uri($"/games/{created.Id}", UriKind.Relative));
        created.PlayerSide.Should().Be(expected);
        created.Opponent.Should().Be(new OpponentResponse(OpponentKind.None, null));
        created.Fen.Should().Be(GameData.StartingFen);
        created.SideToMove.Should().Be(Side.White);
        created.Status.Should().Be(GameProgress.Ongoing);
        created.Result.Should().BeNull();
        created.EndReason.Should().BeNull();
        created.Moves.Should().BeEmpty();
        created.LegalMoves.Keys.Should().Equal("a2", "b1", "b2", "c2", "d2", "e2", "f2", "g1", "g2", "h2");
        created.LegalMoves["e2"].Should().Equal("e3", "e4");
        created.LegalMoves["g1"].Should().Equal("f3", "h3");
        created.LegalMoves.Values.Sum(squares => squares.Count).Should().Be(20);
        created.Promotions.Should().BeEmpty();
        created.LegalMovesWithNotation.Should().HaveCount(20);
        created.LegalMovesWithNotation.Should().Contain(
            [new LegalMoveResponse("e2e4", "e4"), new LegalMoveResponse("g1f3", "Nf3")]);
        (await client.ReadGameAsync(created.Id)).Should().BeEquivalentTo(created, InStrictOrder);
    }

    // After 1. e4 e5 2. Nf3 d6 3. d4 Nf6, the bishop on f1 gives check from
    // b5, and both knights can reach d2. The list holds every move the board
    // lists, each once, in UCI order, with the notation the move list will
    // show once it is played.
    [Fact]
    public async Task EachLegalMoveIsListedWithItsNotationChecksAndDisambiguationIncluded()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        var position = await client.PlayAsync(game.Id, "e2e4", "e7e5", "g1f3", "d7d6", "d2d4", "g8f6");
        var check = await client.PlayAsync(game.Id, "f1b5");

        var listed = position.LegalMovesWithNotation;
        listed.Select(move => move.Uci).Should().BeInAscendingOrder(StringComparer.Ordinal).And.OnlyHaveUniqueItems();
        listed.Select(move => move.Uci).Should().BeEquivalentTo(
            position.LegalMoves.SelectMany(entry => entry.Value.Select(to => entry.Key + to)));
        listed.Should().Contain(
            [
                new LegalMoveResponse("f1b5", "Bb5+"),
                new LegalMoveResponse("b1d2", "Nbd2"),
                new LegalMoveResponse("f3d2", "Nfd2"),
                new LegalMoveResponse("d4e5", "dxe5"),
            ]);
        check.Moves.Notation().Last().Should().Be((7, "f1b5", "Bb5+"));
    }

    // The wire format itself, which the front end's generated types describe:
    // camel-case names, enumerations by name, and absent values as null.
    [Fact]
    public async Task TheGameIsWrittenWithCamelCaseNamesAndEnumerationsByName()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync("black");

        using var response = await client.PostMoveAsync(game.Id, "e2e4", 1);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();

        body.Select(property => property.Key).Should().Equal(
            "id", "playerSide", "opponent", "fen", "sideToMove", "status", "result", "endReason",
            "moves", "legalMoves", "promotions", "legalMovesWithNotation", "hintCount", "lastActivityAt");
        body["id"]!.GetValue<string>().Should().Be(game.Id.ToString());
        body["playerSide"]!.GetValue<string>().Should().Be("black");
        body["opponent"]!.ToJsonString().Should().Be("""{"kind":"none","strength":null}""");
        body["sideToMove"]!.GetValue<string>().Should().Be("black");
        body["status"]!.GetValue<string>().Should().Be("ongoing");
        body["result"].Should().BeNull();
        body["endReason"].Should().BeNull();
        body["moves"]!.ToJsonString().Should().Be(
            """[{"halfMoveNumber":1,"uci":"e2e4","san":"e4","fen":"rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1"}]""");
        body["legalMoves"]!["g8"]!.ToJsonString().Should().Be("""["f6","h6"]""");
        body["legalMovesWithNotation"]![0]!.ToJsonString().Should().Be("""{"uci":"a7a5","san":"a5"}""");
        body["hintCount"]!.ToJsonString().Should().Be("0");
    }

    [Fact]
    public async Task FoolsMateEndsTheGameWithAWinForBlackByCheckmate()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        var mated = await client.PlayAsync(game.Id, GameRequests.FoolsMate);

        mated.Status.Should().Be(GameProgress.Finished);
        mated.Result.Should().Be(GameResult.BlackWins);
        mated.EndReason.Should().Be(GameEndReason.Checkmate);
        mated.SideToMove.Should().Be(Side.White);
        mated.Fen.Should().Be("rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3");
        mated.Moves.Notation().Should().Equal(
            (1, "f2f3", "f3"),
            (2, "e7e5", "e5"),
            (3, "g2g4", "g4"),
            (4, "d8h4", "Qh4#"));
        mated.LegalMoves.Should().BeEmpty();
        mated.Promotions.Should().BeEmpty();
        mated.LegalMovesWithNotation.Should().BeEmpty();
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(mated, InStrictOrder);
    }

    // The front end's replay tests use the API's answer for this game, saved
    // in the file below, which also holds the game's only list of its moves:
    // an en passant capture, castling on each side, a promotion and an
    // under-promotion, every kind of move that moves a second piece, takes
    // one from another square or changes one. Played again here, the answer
    // must still be the file's, apart from the game's id and time, and each
    // position must be the chess interface's own for the game up to that move.
    [Fact]
    public async Task EachMoveGivesThePositionAfterIt()
    {
        var saved = JsonNode.Parse(await File.ReadAllTextAsync(SpecialMovesGamePath, Cancellation))!.AsObject();
        string[] uciMoves = [.. saved["moves"]!.AsArray().Select(move => move!["uci"]!.GetValue<string>())];
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        var mated = await client.PlayAsync(game.Id, uciMoves);
        using var response = await client.GetGameAsync(game.Id);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation))!.AsObject();
        var read = await client.ReadGameAsync(game.Id);

        read.Moves.Select(move => move.San).Should().Contain(["exf6", "O-O-O", "O-O", "gxh8=Q", "bxa1=N"]);
        read.Moves.Select(move => move.Fen).Should().Equal(PositionsAfterEachMove(uciMoves));
        read.Moves[^1].Fen.Should().Be(read.Fen);
        read.Status.Should().Be(GameProgress.Finished);
        mated.Should().BeEquivalentTo(read, InStrictOrder);
        foreach (var varying in (string[])["id", "lastActivityAt"])
        {
            saved.Remove(varying);
            body.Remove(varying);
        }

        JsonNode.DeepEquals(body, saved).Should().BeTrue(
            "the API's answer should match {0}; if the change to it is intended, save the new answer there", SpecialMovesGamePath);
    }

    private static string SpecialMovesGamePath => Path.Combine(
        SetUpScripts.RepositoryRoot, "frontend", "features", "replay", "special-moves-game.json");

    [Fact]
    public async Task EachMoveAnswersWithTheGameAsItThenReads()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        var afterFirst = await client.PlayAsync(game.Id, "e2e4");
        var readAfterFirst = await client.ReadGameAsync(game.Id);
        var afterSecond = await client.PlayAsync(game.Id, "c7c5");
        var readAfterSecond = await client.ReadGameAsync(game.Id);

        afterFirst.Should().BeEquivalentTo(readAfterFirst, InStrictOrder);
        afterFirst.SideToMove.Should().Be(Side.Black);
        afterFirst.LegalMoves["b8"].Should().Equal("a6", "c6");
        afterSecond.Should().BeEquivalentTo(readAfterSecond, InStrictOrder);
        afterSecond.Moves.Select(move => move.San).Should().Equal("e4", "c5");
    }

    public static TheoryData<string, string, GameResult, GameEndReason> Draws => new()
    {
        // Rb2 makes the hundredth half-move without a capture or a pawn move.
        { "k7/8/8/8/8/8/8/KR6 w - - 99 60", "b1b2", GameResult.Draw, GameEndReason.FiftyMoveRule },
        // Kxb2 leaves the two kings alone.
        { "k7/8/8/8/8/8/1r6/K7 w - - 0 1", "a1b2", GameResult.Draw, GameEndReason.DeadPosition },
        // Qb6 leaves Black's king no move, and it is not in check.
        { "k7/8/8/1Q6/8/8/8/K7 w - - 0 1", "b5b6", GameResult.Draw, GameEndReason.Stalemate },
    };

    // The API starts every game from the standard position, so these
    // positions are created through the store, as the game's owner.
    [Theory]
    [MemberData(nameof(Draws))]
    public async Task ADrawEndsTheGameAndSaysWhichRuleEndedIt(
        string startingFen, string uci, GameResult result, GameEndReason endReason)
    {
        var email = AccountData.NewEmail();
        using var client = factory.CreateClient();
        await client.RegisterNewAsync(email);
        var ownerId = await factory.AccountIdAsync(email);
        var game = await factory.CreateGameAsync(ownerId, startingFen: startingFen);

        var drawn = await client.PlayAsync(game.Id, uci);

        drawn.Status.Should().Be(GameProgress.Finished);
        drawn.Result.Should().Be(result);
        drawn.EndReason.Should().Be(endReason);
        drawn.LegalMoves.Should().BeEmpty();
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(drawn, InStrictOrder);
    }

    [Fact]
    public async Task ThreefoldRepetitionEndsTheGameAsADraw()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        // The knights go out and back twice, so the starting position occurs
        // for the third time after the eighth half-move.
        var drawn = await client.PlayAsync(
            game.Id, "g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8");

        drawn.Status.Should().Be(GameProgress.Finished);
        drawn.Result.Should().Be(GameResult.Draw);
        drawn.EndReason.Should().Be(GameEndReason.ThreefoldRepetition);
        drawn.Moves.Should().HaveCount(8);
        drawn.LegalMoves.Should().BeEmpty();
    }

    // After a4 b5 axb5 a6 bxa6 Bb7 axb7 Nc6, White's pawn on b7 can take the
    // rook on a8 or advance to b8, and either way must say what it becomes.
    [Fact]
    public async Task APawnThatCanPromoteIsListedWithThePiecesItMayBecome()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        var beforePromotion = await client.PlayAsync(
            game.Id, "a2a4", "b7b5", "a4b5", "a7a6", "b5a6", "c8b7", "a6b7", "b8c6");
        using var withoutPiece = await client.PostMoveAsync(game.Id, "b7a8", 9);
        var promoted = await client.PlayAsync(game.Id, "b7a8n");

        PromotionPiece[] everyPiece = [PromotionPiece.Queen, PromotionPiece.Rook, PromotionPiece.Bishop, PromotionPiece.Knight];
        beforePromotion.LegalMoves["b7"].Should().Equal("a8", "b8");
        beforePromotion.Promotions.Should().BeEquivalentTo(
            [new PromotionResponse("b7", "a8", everyPiece), new PromotionResponse("b7", "b8", everyPiece)],
            options => options.WithStrictOrdering());
        beforePromotion.LegalMovesWithNotation.Where(move => move.Uci.StartsWith("b7", StringComparison.Ordinal)).Should().Equal(
            new LegalMoveResponse("b7a8b", "bxa8=B"),
            new LegalMoveResponse("b7a8n", "bxa8=N"),
            new LegalMoveResponse("b7a8q", "bxa8=Q"),
            new LegalMoveResponse("b7a8r", "bxa8=R"),
            new LegalMoveResponse("b7b8b", "b8=B"),
            new LegalMoveResponse("b7b8n", "b8=N"),
            new LegalMoveResponse("b7b8q", "b8=Q"),
            new LegalMoveResponse("b7b8r", "b8=R"));
        withoutPiece.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        promoted.Moves.Notation().Last().Should().Be((9, "b7a8n", "bxa8=N"));
        promoted.Promotions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("e2e5")]
    [InlineData("e7e5")]
    [InlineData("e1g1")]
    [InlineData("e2e4q")]
    public async Task AnIllegalMoveIsRefusedWith422AndLeavesTheGameUnchanged(string uci)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var response = await client.PostMoveAsync(game.Id, uci, 1);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.IllegalMoveDetail);
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(game, InStrictOrder);
    }

    // Too long, which validation refuses before the chess interface reads
    // it, or the right length but not a move in UCI form.
    [Theory]
    [InlineData("e2e4qq")]
    [InlineData("e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4e2e4")]
    [InlineData("E2E4")]
    [InlineData("e2e9")]
    [InlineData("e2e4x")]
    [InlineData("e2e2")]
    [InlineData("e2")]
    [InlineData(" e2e4")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task AMalformedMoveIsRefusedWith400UnderTheUciFieldAndLeavesTheGameUnchanged(string? uci)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var response = await client.PostMoveAsync(game.Id, uci, 1);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync<HttpValidationProblemDetails>();
        problem.Errors.Keys.Should().Equal(nameof(PlayMoveRequest.Uci));
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(game, InStrictOrder);
    }

    [Theory]
    [InlineData("""{"uci":"e2e4"}""")]
    [InlineData("""{"uci":"e2e4","halfMoveNumber":null}""")]
    public async Task AMoveWithoutAHalfMoveNumberIsRefusedWith400UnderThatFieldAndSavesNothing(string body)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var response = await client.PostAsync($"/games/{game.Id}/moves", JsonBody(body), Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync<HttpValidationProblemDetails>();
        problem.Errors.Keys.Should().Equal(nameof(PlayMoveRequest.HalfMoveNumber));
        (await client.ReadGameAsync(game.Id)).Moves.Should().BeEmpty();
    }

    [Fact]
    public async Task TextOfTheRightLengthThatIsNotAMoveGetsTheMalformedMoveMessage()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var response = await client.PostMoveAsync(game.Id, "zz99", 1);

        var problem = await response.ReadProblemAsync<HttpValidationProblemDetails>();
        problem.Errors[nameof(PlayMoveRequest.Uci)].Should().Equal(GameEndpoints.MalformedMoveMessage);
    }

    // Whatever the move: one that would have been legal, the mating move
    // again, and text that is not a move at all.
    [Theory]
    [InlineData("a2a3")]
    [InlineData("d8h4")]
    [InlineData("zz99")]
    public async Task AMoveAfterTheGameHasEndedIsRefusedWith409AndSavesNothing(string uci)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        var mated = await client.PlayAsync(game.Id, GameRequests.FoolsMate);

        using var response = await client.PostMoveAsync(game.Id, uci, 5);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.GameFinishedDetail);
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(mated, InStrictOrder);
    }

    // The second of two identical moves sent one after the other, as a
    // double click sends them: by then its half-move number is taken.
    [Fact]
    public async Task AMoveSentTwiceInARowIsSavedOnceAndRefusedOnce()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var first = await client.PostMoveAsync(game.Id, "e2e4", 1);
        using var second = await client.PostMoveAsync(game.Id, "e2e4", 1);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.MoveConflictDetail);
        (await client.ReadGameAsync(game.Id)).Moves.Notation().Should().Equal((1, "e2e4", "e4"));
    }

    // After e4, e7e5 is legal as the next move, half-move 2. Sent with any
    // other number it is refused before it is played.
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(int.MaxValue)]
    public async Task AMoveForAnotherHalfMoveThanTheNextIsRefusedWith409BeforeItIsPlayed(int halfMoveNumber)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        var afterE4 = await client.PlayAsync(game.Id, "e2e4");

        using var response = await client.PostMoveAsync(game.Id, "e7e5", halfMoveNumber);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.MoveConflictDetail);
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(afterE4, InStrictOrder);
    }

    // A move the client means for a game that has since moved on is refused
    // even when it would be legal where the game now stands.
    [Fact]
    public async Task AMoveFromAnOlderPositionThatIsLegalNowIsStillRefused()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        var afterTwo = await client.PlayAsync(game.Id, "e2e4", "e7e5");

        // Meant as White's first move, and legal for White now too.
        using var response = await client.PostMoveAsync(game.Id, "d2d4", 1);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await client.ReadGameAsync(game.Id)).Should().BeEquivalentTo(afterTwo, InStrictOrder);
    }

    // The mating move sent twice: the first ends the game, so the second is
    // a move in a finished game.
    [Fact]
    public async Task AMatingMoveSentTwiceInARowIsSavedOnceAndTheSecondFindsTheGameOver()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        await client.PlayAsync(game.Id, GameRequests.FoolsMate[..3]);

        using var first = await client.PostMoveAsync(game.Id, "d8h4", 4);
        using var second = await client.PostMoveAsync(game.Id, "d8h4", 4);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.GameFinishedDetail);
        (await client.ReadGameAsync(game.Id)).Moves.Should().HaveCount(4);
    }

    [Fact]
    public async Task AnotherPlayersGameIsNotFoundJustLikeAGameThatDoesNotExist()
    {
        using var owner = await SignedInClientAsync();
        var game = await owner.CreateGameAsync();
        using var otherPlayer = await SignedInClientAsync();
        var unknownId = Guid.CreateVersion7();

        using var readOthers = await otherPlayer.GetGameAsync(game.Id);
        using var readUnknown = await otherPlayer.GetGameAsync(unknownId);
        using var moveInOthers = await otherPlayer.PostMoveAsync(game.Id, "e2e4", 1);
        using var moveInUnknown = await otherPlayer.PostMoveAsync(unknownId, "e2e4", 1);

        foreach (var response in new[] { readOthers, readUnknown, moveInOthers, moveInUnknown })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await response.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.GameNotFoundDetail);
        }

        (await readOthers.ComparableBodyAsync()).Should().Be(await readUnknown.ComparableBodyAsync());
        (await moveInOthers.ComparableBodyAsync()).Should().Be(await moveInUnknown.ComparableBodyAsync());
        (await owner.ReadGameAsync(game.Id)).Should().BeEquivalentTo(game, InStrictOrder);
    }

    // Validation runs before the game is looked up, so a move too long to be
    // one says nothing about whether the game exists.
    [Fact]
    public async Task AnOverlongMoveGetsTheSameAnswerWhetherOrNotTheGameIsThePlayers()
    {
        using var owner = await SignedInClientAsync();
        var game = await owner.CreateGameAsync();
        using var otherPlayer = await SignedInClientAsync();

        using var inOwnGame = await owner.PostMoveAsync(game.Id, "e2e4qq", 1);
        using var inOthersGame = await otherPlayer.PostMoveAsync(game.Id, "e2e4qq", 1);

        inOwnGame.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await inOthersGame.ComparableBodyAsync()).Should().Be(await inOwnGame.ComparableBodyAsync());
    }

    [Fact]
    public async Task SignedOutRequestsAre401AndChangeNothing()
    {
        using var owner = await SignedInClientAsync();
        var game = await owner.CreateGameAsync();
        using var signedOut = factory.CreateClient(new() { AllowAutoRedirect = false });

        using var create = await signedOut.PostGameAsync();
        using var read = await signedOut.GetGameAsync(game.Id);
        using var move = await signedOut.PostMoveAsync(game.Id, "e2e4", 1);

        foreach (var response in new[] { create, read, move })
        {
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            response.Headers.Location.Should().BeNull();
            await response.ReadProblemAsync();
        }

        (await owner.ReadGameAsync(game.Id)).Should().BeEquivalentTo(game, InStrictOrder);
    }

    // Sign-out deletes the cookie from this browser only: a copy taken
    // earlier stays valid until it expires (see AccountServices).
    [Fact]
    public async Task SigningOutEndsThisBrowsersAccessToThePlayersGames()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        using (var signOut = await client.SignOutAsync())
        {
            signOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        using var read = await client.GetGameAsync(game.Id);

        read.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // The refusal of cross-site requests applies to every POST, so a page on
    // another site cannot play a move in the player's game with their cookie.
    [Fact]
    public async Task AMoveStartedByAnotherSiteIsRefusedAndSavesNothing()
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();

        using var forged = new HttpRequestMessage(HttpMethod.Post, $"/games/{game.Id}/moves")
        {
            Content = JsonContent.Create(new { uci = "e2e4", halfMoveNumber = 1 }),
        };
        forged.Headers.Add("Sec-Fetch-Site", "cross-site");
        forged.Headers.TryAddWithoutValidation(HeaderNames.Origin, "https://attacker.example").Should().BeTrue();
        using var response = await client.SendAsync(forged, Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ReadProblemAsync()).Detail.Should().Be(CrossSiteRequests.RefusedDetail);
        (await client.ReadGameAsync(game.Id)).Moves.Should().BeEmpty();
    }

    public static TheoryData<string, string[]> MissingFields => new()
    {
        { "{}", ["PlayerSide", "Opponent"] },
        { """{"playerSide":null,"opponent":null}""", ["PlayerSide", "Opponent"] },
        { """{"playerSide":"white","opponent":{}}""", ["Opponent.Kind"] },
        { """{"playerSide":"white","opponent":{"kind":null}}""", ["Opponent.Kind"] },
    };

    [Theory]
    [MemberData(nameof(MissingFields))]
    public async Task CreateReportsMissingFieldsByName(string body, string[] fields)
    {
        using var client = await SignedInClientAsync();

        using var response = await client.PostAsync("/games", JsonBody(body), Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync<HttpValidationProblemDetails>();
        problem.Errors.Keys.Should().BeEquivalentTo(fields);
    }

    // A number, even one that names a member, is refused, as is a word that
    // names no member. (Reading is looser than the document in other ways;
    // see JsonServices.)
    [Theory]
    [InlineData("""{"playerSide":"purple","opponent":{"kind":"none"}}""")]
    [InlineData("""{"playerSide":0,"opponent":{"kind":"none"}}""")]
    [InlineData("""{"playerSide":"white","opponent":{"kind":0}}""")]
    [InlineData("""{"playerSide":"white","opponent":"none"}""")]
    public async Task CreateRefusesValuesThatAreNotNamesOfTheirEnumeration(string body)
    {
        using var client = await SignedInClientAsync();

        using var response = await client.PostAsync("/games", JsonBody(body), Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await response.ReadProblemAsync();
    }

    // Moves written straight to the table, as something other than the
    // store might write them, each leaving a game that cannot be played on.
    // Each row written is one saved move, so the next half-move number is
    // one more than the rows.
    public static TheoryData<string, int, string> BrokenSavedGames => new()
    {
        {
            """INSERT INTO "Moves" ("GameId", "HalfMoveNumber", "Uci", "San") VALUES (@id, 1, 'e2e5', 'e5')""",
            1,
            "half-move 1 is illegal"
        },
        {
            """INSERT INTO "Moves" ("GameId", "HalfMoveNumber", "Uci", "San") VALUES (@id, 2, 'e2e4', 'e4')""",
            1,
            "its half-move numbers have a gap"
        },
        {
            // Fool's mate, with the game's status left as ongoing.
            """
            INSERT INTO "Moves" ("GameId", "HalfMoveNumber", "Uci", "San")
            VALUES (@id, 1, 'f2f3', 'f3'), (@id, 2, 'e7e5', 'e5'), (@id, 3, 'g2g4', 'g4'), (@id, 4, 'd8h4', 'Qh4#')
            """,
            4,
            "it is saved as ongoing, but its moves end it"
        },
    };

    [Theory]
    [MemberData(nameof(BrokenSavedGames))]
    public async Task ABrokenSavedGameAnswers500AndIsLoggedWithItsIdAndLeftAsItIs(string sql, int rows, string reason)
    {
        var logs = new CapturingLoggerProvider();
        using var logged = factory.WithWebHostBuilder(host => host.ConfigureLogging(logging => logging
            .AddProvider(logs)
            .AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Trace)));
        using var client = logged.CreateClient();
        var email = AccountData.NewEmail();
        await client.RegisterNewAsync(email);
        var game = await client.CreateGameAsync();
        (await postgres.ExecuteAsync(sql, game.Id)).Should().Be(rows);
        var ownerId = await factory.AccountIdAsync(email);
        var before = await factory.LoadGameAsync(ownerId, game.Id);

        using var read = await client.GetGameAsync(game.Id);
        using var move = await client.PostMoveAsync(game.Id, "e2e4", rows + 1);

        foreach (var response in new[] { read, move })
        {
            response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
            (await response.ReadProblemAsync()).Detail.Should().BeNull();
        }

        logs.Messages.Where(message => message.StartsWith("Saved game", StringComparison.Ordinal))
            .Should().Equal(Enumerable.Repeat($"Saved game {game.Id} cannot be rebuilt: {reason}.", 2));
        (await factory.LoadGameAsync(ownerId, game.Id)).Should().BeEquivalentTo(before);
    }

    // A move is refused as finished before the saved moves are replayed, so
    // a finished game whose saved form is broken gets the finished answer;
    // reading it replays the moves and finds the fault.
    [Fact]
    public async Task AFinishedGameWhoseSavedFormIsBrokenRefusesAMoveAsFinishedAndFailsToRead()
    {
        var logs = new CapturingLoggerProvider();
        using var logged = factory.WithWebHostBuilder(host => host.ConfigureLogging(logging => logging
            .AddProvider(logs)
            .AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Trace)));
        using var client = logged.CreateClient();
        await client.RegisterNewAsync(AccountData.NewEmail());
        var game = await client.CreateGameAsync();
        (await postgres.ExecuteAsync(
            """
            INSERT INTO "Moves" ("GameId", "HalfMoveNumber", "Uci", "San") VALUES (@id, 1, 'e2e5', 'e5');
            UPDATE "Games" SET "Status" = 'Finished', "Result" = 'WhiteWins', "EndReason" = 'Resignation' WHERE "Id" = @id;
            """,
            game.Id)).Should().Be(2);

        using var move = await client.PostMoveAsync(game.Id, "e2e4", 2);
        using var read = await client.GetGameAsync(game.Id);

        move.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await move.ReadProblemAsync()).Detail.Should().Be(GameEndpoints.GameFinishedDetail);
        read.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await read.ReadProblemAsync()).Detail.Should().BeNull();
        logs.Messages.Where(message => message.StartsWith("Saved game", StringComparison.Ordinal))
            .Should().Equal($"Saved game {game.Id} cannot be rebuilt: half-move 1 is illegal.");
    }

    // Bodies the move endpoint cannot bind at all, as its remarks list them.
    public static TheoryData<string?, string, HttpStatusCode> UnboundBodies => new()
    {
        { null, "", HttpStatusCode.BadRequest },
        { "application/json", "{", HttpStatusCode.BadRequest },
        { "application/json", """{"uci":5,"halfMoveNumber":1}""", HttpStatusCode.BadRequest },
        { "application/json", """{"uci":"e2e4","halfMoveNumber":"1"}""", HttpStatusCode.BadRequest },
        { "application/json", """{"uci":"e2e4","halfMoveNumber":1.5}""", HttpStatusCode.BadRequest },
        { "text/plain", """{"uci":"e2e4","halfMoveNumber":1}""", HttpStatusCode.UnsupportedMediaType },
    };

    [Theory]
    [MemberData(nameof(UnboundBodies))]
    public async Task AMoveBodyThatCannotBeBoundIsRefusedAndSavesNothing(string? contentType, string body, HttpStatusCode status)
    {
        using var client = await SignedInClientAsync();
        var game = await client.CreateGameAsync();
        using var content = new StringContent(body);
        content.Headers.ContentType = contentType is null ? null : new(contentType);

        using var response = await client.PostAsync($"/games/{game.Id}/moves", content, Cancellation);

        response.StatusCode.Should().Be(status);
        (await client.ReadGameAsync(game.Id)).Moves.Should().BeEmpty();
    }

    // The id must be a GUID for the route to match at all, so anything else
    // is an unknown path, signed in or not, and says nothing about any game.
    [Fact]
    public async Task AnIdThatIsNotAGuidIsAnUnknownPath()
    {
        using var client = await SignedInClientAsync();

        using var read = await client.GetAsync("/games/not-a-guid", Cancellation);
        using var move = await client.PostAsJsonAsync("/games/not-a-guid/moves", new { uci = "e2e4", halfMoveNumber = 1 }, Cancellation);

        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        move.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<HttpClient> SignedInClientAsync()
    {
        var client = factory.CreateClient();
        await client.RegisterNewAsync(AccountData.NewEmail());
        return client;
    }

    // The chess interface's position after each of the moves, played one by
    // one from the start.
    private static List<string> PositionsAfterEachMove(string[] uciMoves)
    {
        var board = GameData.Rules.NewGame();
        var positions = new List<string>();
        foreach (var uci in uciMoves)
        {
            board.Play(uci);
            positions.Add(board.Fen);
        }

        return positions;
    }
}
