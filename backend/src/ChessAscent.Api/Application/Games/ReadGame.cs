using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>One of a player's games, with its board rebuilt from what is saved.</summary>
internal sealed class ReadGame(ISavedGames savedGames, IChessRules rules, ILogger<ReadGame> logger)
{
    /// <summary>Loads the game and rebuilds its board, a finished game included. It changes nothing.</summary>
    /// <param name="playerId">The id of the account the game must belong to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="cancellationToken">Cancels the load; the call then throws <see cref="OperationCanceledException"/>.</param>
    public async Task<ReadGameResult> RunAsync(string playerId, Guid gameId, CancellationToken cancellationToken)
    {
        var game = await savedGames.LoadAsync(playerId, gameId, cancellationToken);
        if (game is null)
        {
            return new GameNotFound();
        }

        return game.TryRebuildBoard(rules) switch
        {
            RebuiltBoard rebuilt => new GameFound(game, rebuilt.Board),
            UnrebuildableGame unrebuildable => Unrebuildable(game.Id, unrebuildable.Reason),
        };
    }

    private GameFault Unrebuildable(Guid gameId, string reason)
    {
        GameFaultLog.LogUnrebuildable(logger, gameId, reason);
        return new GameFault();
    }
}

/// <summary>The outcome of <see cref="ReadGame.RunAsync"/>.</summary>
internal union ReadGameResult(GameFound, GameNotFound, GameFault)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The game was found.</summary>
/// <param name="Game">The game as saved.</param>
/// <param name="Board">The game's board, rebuilt from what is saved.</param>
internal readonly record struct GameFound(SavedGame Game, IChessGame Board);
