using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Domain.Games;
using ChessAscent.Chess;

namespace ChessAscent.Api.Application.Games;

/// <summary>
/// Plays one move in one of a player's games, then the computer's reply when
/// it has the other side, and saves them together.
/// </summary>
internal sealed class PlayMove(ISavedGames savedGames, IChessRules rules, IOpponent computer, ILogger<PlayMove> logger)
{
    /// <summary>
    /// Plays <paramref name="uci"/> as half-move <paramref name="halfMoveNumber"/>,
    /// asks the computer for its reply when it has one to make, and saves
    /// both. Nothing is saved, the player's move included, unless the result
    /// is <see cref="MoveSaved"/>.
    /// </summary>
    /// <param name="playerId">The id of the account the game must belong to.</param>
    /// <param name="gameId">The game.</param>
    /// <param name="uci">The player's move as sent, which the chess rules read.</param>
    /// <param name="halfMoveNumber">The half-move number the player's move is meant to have.</param>
    /// <param name="cancellationToken">
    /// Ends whichever wait the call has reached (the load, the computer, the
    /// save); the call then throws <see cref="OperationCanceledException"/>
    /// and nothing is saved.
    /// </param>
    public async Task<PlayMoveResult> RunAsync(
        string playerId, Guid gameId, string uci, int halfMoveNumber, CancellationToken cancellationToken)
    {
        var game = await savedGames.LoadAsync(playerId, gameId, cancellationToken);
        if (game is null)
        {
            return new GameNotFound();
        }

        // The saved status decides, because a game can end in ways the
        // rebuilt board does not see, such as a resignation.
        if (game.Status == GameProgress.Finished)
        {
            return new GameFinished();
        }

        // A move meant for another point in the game, such as one sent again
        // after it was saved, or from a tab showing an older position, is
        // refused before it is played, even where it would be legal.
        if (halfMoveNumber != game.NextHalfMoveNumber)
        {
            return new HalfMoveConflict();
        }

        return game.TryRebuildBoard(rules) switch
        {
            RebuiltBoard rebuilt => await PlayOnAsync(playerId, game, rebuilt.Board, uci, cancellationToken),
            UnrebuildableGame unrebuildable => Unrebuildable(game.Id, unrebuildable.Reason),
        };
    }

    private async Task<PlayMoveResult> PlayOnAsync(
        string playerId, SavedGame game, IChessGame board, string uci, CancellationToken cancellationToken)
    {
        if (game.Opponent.Kind is OpponentKind.Computer
            && ComputerMoves.UnplayableReason(game, board, rules) is { } reason)
        {
            return Unplayable(game.Id, reason);
        }

        return board.TryPlay(uci) switch
        {
            MovePlayed played => await ReplyAndSaveAsync(playerId, game, board, played, cancellationToken),
            MalformedMove malformed => malformed,
            IllegalMove illegal => illegal,
            // TryRebuildBoard refuses a game saved as ongoing whose board is
            // over, so this does not happen; it gets the answer a finished
            // game gets.
            GameAlreadyOver => new GameFinished(),
        };
    }

    // Asks the computer for its reply when it has one to make, and saves the
    // player's move with it.
    //
    // LEARN: Two requests can play in one game at once: a double click, or
    // two tabs. JPA offers two ways to keep them from both saving. The
    // pessimistic way locks the row when the game is read
    // (LockModeType.PESSIMISTIC_WRITE, SELECT ... FOR UPDATE) and holds the
    // lock until the save commits. The optimistic way reads without a lock
    // and has the save check that the row has not changed since (@Version,
    // with an OptimisticLockException when it has). Here the request is
    // optimistic: the game is loaded with no transaction and no lock, the
    // computer is asked, and only then does AppendMovesAsync take the row
    // lock, for the few milliseconds of its own transaction, and check that
    // the game still has the number of moves this request found. The
    // half-move number plays the part of @Version. A lock held from the load
    // would keep a database connection and transaction open while the engine
    // thinks, and make every other move in this game wait for the engine; a
    // slow or dead engine would hold it until the engine timed out. (Reading
    // the game would not wait: in PostgreSQL a row lock blocks only writes
    // and other locking reads, not a plain SELECT.) A move posted again after
    // the first was saved is refused before the computer is asked, by its
    // half-move number. Two posts of the same move that overlap both ask the
    // computer; the second to reach the lock finds the first's moves saved,
    // and is refused with HalfMoveConflict.
    private async Task<PlayMoveResult> ReplyAndSaveAsync(
        string playerId, SavedGame game, IChessGame board, MovePlayed played, CancellationToken cancellationToken) =>
        // There is no reply to make when the player's move ended the game,
        // or when nobody plays the other side.
        (await computer.PlayComputerTurnAsync(game.Opponent, game.PlayerSide, board, cancellationToken)) switch
        {
            MovePlayed reply => await SaveAsync(playerId, game, board, [played.Move, reply.Move], cancellationToken),
            NotComputersTurn => await SaveAsync(playerId, game, board, [played.Move], cancellationToken),
            OpponentUnavailable unavailable => unavailable,
            OpponentFault fault => Unplayable(game.Id, fault.Reason),
        };

    // Saves the moves, which have been played on the board, with the status
    // the board is left in, in one transaction, and answers with the game as
    // saved, built from what this request played rather than read back, so a
    // move another request saves just after this one does not appear in this
    // answer. The hint count is the one the save read under its lock, since
    // a hint can be counted in this position while the computer thinks.
    private async Task<PlayMoveResult> SaveAsync(
        string playerId,
        SavedGame game,
        IChessGame board,
        IReadOnlyList<PlayedMove> moves,
        CancellationToken cancellationToken) =>
        (await savedGames.AppendMovesAsync(
            playerId, game.Id, game.NextHalfMoveNumber, moves, board.Status, cancellationToken)) switch
        {
            MovesAppended saved => new MoveSaved(WithMoves(game, moves, saved), board),
            GameNotFound notFound => notFound,
            GameFinished finished => finished,
            HalfMoveConflict conflict => conflict,
        };

    // The game as the store has just saved it.
    private static SavedGame WithMoves(SavedGame game, IReadOnlyList<PlayedMove> moves, MovesAppended saved) =>
        game with
        {
            Status = saved.Status,
            Result = saved.Result,
            EndReason = saved.EndReason,
            UpdatedAt = saved.UpdatedAt,
            HintCount = saved.HintCount,
            Moves = [.. game.Moves, .. moves],
        };

    private GameFault Unrebuildable(Guid gameId, string reason)
    {
        GameFaultLog.LogUnrebuildable(logger, gameId, reason);
        return new GameFault();
    }

    private GameFault Unplayable(Guid gameId, string reason)
    {
        GameFaultLog.LogUnplayable(logger, gameId, reason);
        return new GameFault();
    }
}

/// <summary>The outcome of <see cref="PlayMove.RunAsync"/>.</summary>
/// <remarks>
/// <see cref="HalfMoveConflict"/> is a half-move number that is not the
/// game's next one, or a move another request saved first.
/// <see cref="MalformedMove"/> and <see cref="IllegalMove"/> are the chess
/// rules' own cases: text that is not a move, and a move that is not legal
/// in the position.
/// </remarks>
internal union PlayMoveResult(
    MoveSaved, GameNotFound, GameFinished, HalfMoveConflict, IllegalMove, MalformedMove, OpponentUnavailable, GameFault)
{
    public override string ToString() => Value?.ToString() ?? "(no case)";
}

/// <summary>The player's move was saved, and the computer's reply with it when it has one.</summary>
/// <param name="Game">The game as saved.</param>
/// <param name="Board">The game's board, with those moves played.</param>
internal readonly record struct MoveSaved(SavedGame Game, IChessGame Board);
