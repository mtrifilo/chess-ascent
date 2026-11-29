using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Starts a game for a player from the standard starting position, with the
/// computer's first move already played when the player has Black.
/// </summary>
// LEARN: A use case: one class for one thing a player can do, with one
// public method, as a Spring @Service with a single method would be. Like a
// service it takes and returns plain values and knows nothing of HTTP; the
// status codes live in the endpoint that calls it (see GameEndpoints). The
// difference is in how it reports what happened. Each outcome the caller
// must answer differently is a case of a union (CreateGameResult), where a
// Spring service would usually return the game and throw for the rest,
// leaving a @ControllerAdvice to turn each exception into a status. The
// endpoint switches over the result, and the compiler refuses that switch
// until it has an arm for every case, so a case added here cannot reach the
// client unmapped, as a new exception can. What still throws is what no
// caller answers case by case: a bug, cancellation, and a failure of the
// outside world such as a database that cannot be reached, which the
// exception handler answers with a 500.
internal sealed class CreateGame(
    ISavedGames savedGames, IChessRules rules, IOpponent computer, ILogger<CreateGame> logger)
{
    /// <summary>
    /// Creates the game, after asking the computer for its first move when
    /// it has White. Nothing is saved unless the result is
    /// <see cref="GameCreated"/>.
    /// </summary>
    /// <param name="playerId">The id of the account the game is for.</param>
    /// <param name="playerSide">The side the player has.</param>
    /// <param name="opponent">Who plays the other side; a computer at a strength it offers.</param>
    /// <param name="cancellationToken">Ends the wait for the computer and the save; the call then throws <see cref="OperationCanceledException"/>.</param>
    public async Task<CreateGameResult> RunAsync(
        string playerId, Side playerSide, Opponent opponent, CancellationToken cancellationToken)
    {
        var board = rules.NewGame();
        var startingFen = board.Fen;

        // The computer's first move, when it has White, is asked for before
        // anything is saved, so a game is created with it or not at all.
        return (await computer.PlayComputerTurnAsync(opponent, playerSide, board, cancellationToken)) switch
        {
            MovePlayed first => await SaveAsync([first.Move]),
            NotComputersTurn => await SaveAsync([]),
            OpponentUnavailable unavailable => unavailable,
            OpponentFault fault => GameFaultLog.Unstartable(logger, fault.Reason),
        };

        // Saves the game with the moves played on the board, and the status
        // the board is left in.
        async Task<CreateGameResult> SaveAsync(IReadOnlyList<PlayedMove> moves) =>
            new GameCreated(
                await savedGames.CreateAsync(playerId, playerSide, opponent, startingFen, moves, board.Status, cancellationToken),
                board);
    }
}

/// <summary>The outcome of <see cref="CreateGame.RunAsync"/>.</summary>
internal union CreateGameResult(GameCreated, OpponentUnavailable, GameFault)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The game was created.</summary>
/// <param name="Game">The game as saved, with the computer's first move when it has White.</param>
/// <param name="Board">The game's board, with that move played.</param>
internal readonly record struct GameCreated(SavedGame Game, IChessGame Board);
