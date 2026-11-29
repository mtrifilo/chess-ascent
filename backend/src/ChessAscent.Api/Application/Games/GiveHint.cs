using ChessAscent.Api.Application.Hints;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Finds the hint engine's best move in one of a player's games against the
/// computer, on the player's turn, and counts the position as one the player
/// had a hint in. The move is never played and never stored.
/// </summary>
internal sealed class GiveHint(
    ISavedGames savedGames, IChessRules rules, IHintProvider hints, ILogger<GiveHint> logger)
{
    /// <summary>
    /// Finds the hint for the position before half-move
    /// <paramref name="halfMoveNumber"/> and counts it. Nothing is recorded
    /// unless the result is <see cref="HintGiven"/>; asking again in a
    /// position already counted gives the hint without counting it again.
    /// </summary>
    /// <param name="playerId">The id of the account the game must belong to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="halfMoveNumber">The half-move the hint is for, which must be the game's next one.</param>
    /// <param name="cancellationToken">
    /// Passed to the load, the hint engine and the count. A call it ends
    /// throws <see cref="OperationCanceledException"/> and has recorded
    /// nothing; a count that completes despite it is reported as
    /// <see cref="HintGiven"/>.
    /// </param>
    public async Task<GiveHintResult> RunAsync(
        string playerId, Guid gameId, int halfMoveNumber, CancellationToken cancellationToken)
    {
        var game = await savedGames.LoadAsync(playerId, gameId, cancellationToken);
        if (game is null)
        {
            return new GameNotFound();
        }

        if (game.Opponent.Kind is not OpponentKind.Computer)
        {
            return new HintWithoutComputer();
        }

        // The saved status decides, as it does for a move.
        if (game.Status == GameProgress.Finished)
        {
            return new GameFinished();
        }

        // Checked before the engine is asked, so a tab showing an older
        // position is never handed squares for the current one.
        if (halfMoveNumber != game.NextHalfMoveNumber)
        {
            return new HalfMoveConflict();
        }

        return game.TryRebuildBoard(rules) switch
        {
            RebuiltBoard rebuilt => await FindAndCountAsync(playerId, game, rebuilt.Board, cancellationToken),
            UnrebuildableGame unrebuildable => GameFaultLog.Unrebuildable(logger, game.Id, unrebuildable.Reason),
        };
    }

    // Only a position the chess rules have rebuilt goes to the engine, and
    // only the moves they recorded. A game saved with the computer to move,
    // or from another starting position, is broken, as it is for a move; the
    // hint engine, like the opponent, plays only from the standard starting
    // position.
    //
    // The engine is asked with nothing held, as the computer is for a move
    // (see PlayMove), and the count afterwards checks that the game is still
    // in the position the hint was found for.
    private async Task<GiveHintResult> FindAndCountAsync(
        string playerId, SavedGame game, IChessGame board, CancellationToken cancellationToken)
    {
        if (ComputerMoves.UnplayableReason(game, board, rules) is { } reason)
        {
            return GameFaultLog.Unplayable(logger, game.Id, reason);
        }

        return await hints.FindHintAsync(board, cancellationToken) switch
        {
            LegalMove hinted => await CountAsync(playerId, game, hinted, cancellationToken),
            HintUnavailable unavailable => unavailable,
            HintFault fault => GameFaultLog.NoHint(logger, game.Id, fault.Reason),
        };
    }

    // Counts the hint, and gives it only if the game is still in the
    // position it was found for.
    private async Task<GiveHintResult> CountAsync(
        string playerId, SavedGame game, LegalMove hinted, CancellationToken cancellationToken) =>
        await savedGames.CountHintAsync(playerId, game.Id, game.NextHalfMoveNumber, cancellationToken) switch
        {
            HintCounted => new HintGiven(hinted),
            GameNotFound notFound => notFound,
            GameFinished finished => finished,
            HalfMoveConflict conflict => conflict,
        };
}

/// <summary>The outcome of <see cref="GiveHint.RunAsync"/>.</summary>
/// <remarks>
/// <see cref="HalfMoveConflict"/> is a half-move number that is not the
/// game's next one, or a move saved while the hint was being found.
/// <see cref="HintUnavailable"/> means the hint engine gave no move this
/// time, and asking again may succeed.
/// </remarks>
internal union GiveHintResult(
    HintGiven, GameNotFound, HintWithoutComputer, GameFinished, HalfMoveConflict, HintUnavailable, GameFault)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The hint was found, and the position it is for is counted in the game's hint count.</summary>
/// <param name="Move">The hinted move, as the chess rules list it in the position.</param>
internal readonly record struct HintGiven(LegalMove Move);

/// <summary>
/// Nobody plays the other side in the game, and only games against the
/// computer get hints. Nothing was recorded.
/// </summary>
internal readonly record struct HintWithoutComputer;
