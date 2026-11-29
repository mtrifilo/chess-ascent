using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Starts a game for a player from the standard starting position, with the
/// computer's first move already played when the player has Black.
/// </summary>
// LEARN: A use case: one class for one thing a player can do, with one
// public method, as a Spring @Service with a single method would be. Two
// differences in how it answers. It takes and returns plain values and
// knows nothing of HTTP, so the status codes live in the endpoint that
// calls it (see GameEndpoints). And it reports each outcome the caller must
// deal with as a case of a union (CreateGameResult), where a Spring service
// would usually return the game and throw for the rest, leaving a
// @ControllerAdvice to turn each exception into a status. The endpoint
// switches over the result, and the compiler refuses that switch until it
// has an arm for every case, so a case added here cannot reach the client
// unmapped, as a new exception can. Exceptions are left for bugs and for
// cancellation.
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
            MovePlayed first => await SaveAsync(playerId, playerSide, opponent, startingFen, board, [first.Move], cancellationToken),
            NotComputersTurn => await SaveAsync(playerId, playerSide, opponent, startingFen, board, [], cancellationToken),
            OpponentUnavailable unavailable => unavailable,
            OpponentFault fault => Unstartable(fault.Reason),
        };
    }

    private async Task<CreateGameResult> SaveAsync(
        string playerId,
        Side playerSide,
        Opponent opponent,
        string startingFen,
        IChessGame board,
        IReadOnlyList<PlayedMove> moves,
        CancellationToken cancellationToken) =>
        new GameCreated(
            await savedGames.CreateAsync(playerId, playerSide, opponent, startingFen, moves, board.Status, cancellationToken),
            board);

    private GameFault Unstartable(string reason)
    {
        GameFaultLog.LogUnstartable(logger, reason);
        return new GameFault();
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
