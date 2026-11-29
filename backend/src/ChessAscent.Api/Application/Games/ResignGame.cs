using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Ends one of a player's games by the player's resignation, as a win for the
/// other side, whoever's turn it is.
/// </summary>
internal sealed class ResignGame(ISavedGames savedGames, IChessRules rules, ILogger<ResignGame> logger)
{
    /// <summary>
    /// Resigns the game if it is still being played, and answers with the
    /// game as the resignation left it. Nothing is saved unless the result is
    /// <see cref="ResignationSaved"/>, with one exception: a game found
    /// broken only when it is read back with the resignation has been
    /// resigned, and the result is <see cref="GameFault"/>.
    /// </summary>
    /// <param name="playerId">The id of the account the game must belong to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="cancellationToken">
    /// Passed to the load and the resignation. A call it ends throws
    /// <see cref="OperationCanceledException"/> and has saved nothing; a
    /// resignation that completes despite it is reported as one.
    /// </param>
    public async Task<ResignGameResult> RunAsync(string playerId, Guid gameId, CancellationToken cancellationToken)
    {
        var game = await savedGames.LoadAsync(playerId, gameId, cancellationToken);
        if (game is null)
        {
            return new GameNotFound();
        }

        if (game.Status == GameProgress.Finished)
        {
            return new GameFinished();
        }

        // A game whose saved form is broken is refused before it is changed,
        // as a move in it is, so the answer never reports a fault for a
        // request that saved something, unless the game breaks between the
        // load and the resignation.
        return game.TryRebuildBoard(rules) switch
        {
            RebuiltBoard => await ResignAsync(playerId, game.Id, cancellationToken),
            UnrebuildableGame unrebuildable => GameFaultLog.Unrebuildable(logger, game.Id, unrebuildable.Reason),
        };
    }

    // The answer is the game the saved games read back with the resignation,
    // not the one loaded above, since another request may have saved a move
    // between the two. The game is ended only if it is still ongoing then, so
    // a move saved first that ended it leaves its own result standing (see
    // ISavedGames.ResignAsync).
    private async Task<ResignGameResult> ResignAsync(string playerId, Guid gameId, CancellationToken cancellationToken) =>
        await savedGames.ResignAsync(playerId, gameId, cancellationToken) switch
        {
            GameResigned resigned => WithBoard(resigned.Game),
            GameNotFound notFound => notFound,
            GameFinished finished => finished,
        };

    private ResignGameResult WithBoard(SavedGame resigned) =>
        resigned.TryRebuildBoard(rules) switch
        {
            RebuiltBoard rebuilt => new ResignationSaved(resigned, rebuilt.Board),
            UnrebuildableGame unrebuildable => GameFaultLog.Unrebuildable(logger, resigned.Id, unrebuildable.Reason),
        };
}

/// <summary>The outcome of <see cref="ResignGame.RunAsync"/>.</summary>
internal union ResignGameResult(ResignationSaved, GameNotFound, GameFinished, GameFault)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The game was ended by the player's resignation.</summary>
/// <param name="Game">The game as the resignation left it, finished as a win for the other side.</param>
/// <param name="Board">The game's board, rebuilt from what is saved.</param>
internal readonly record struct ResignationSaved(SavedGame Game, IChessGame Board);
