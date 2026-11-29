using ChessAscent.Api.Application.Hints;
using ChessAscent.Api.Infrastructure.Engine;
using ChessAscent.Chess;

namespace ChessAscent.Api.Infrastructure.Hints;

/// <summary>
/// Hints from Fairy-Stockfish, a classical chess engine (Stockfish with
/// support for chess variants), run as the engine kind
/// <see cref="EngineKind"/> in the <see cref="EnginePool"/> at full strength.
/// </summary>
/// <remarks>
/// <para>
/// Fairy-Stockfish stops reading a move list at an illegal move without a
/// word, and can then answer for the wrong side; given some malformed
/// positions it crashes. So nothing it is sent or sends back is trusted
/// (see <see cref="LegalMoveSearch"/>): the game is rebuilt with the chess
/// rules before it is asked, a finished game is never sent, only the moves
/// the rules recorded are sent, and a reply that is not a legal move in the
/// position is an engine fault.
/// </para>
/// <para>
/// A process is shared by every request, and keeps whatever the previous
/// request set: options, and what its last search left in its hash table.
/// So each request sets one search thread, full strength and the number of
/// candidate lines, and clears the hash table, before it asks. At full strength and a fixed
/// depth the engine then gives the same move every time for the same game.
/// </para>
/// </remarks>
public sealed class FairyStockfishHintProvider(EnginePool pool, IChessRules rules, ILogger<FairyStockfishHintProvider> logger) : IHintProvider
{
    /// <summary>The engine kind, in the pool's configuration, that runs Fairy-Stockfish.</summary>
    /// <remarks>
    /// An underscore, not a hyphen: the kind is part of the names of
    /// environment variables such as <c>EnginePool__Kinds__fairy_stockfish__ExecutablePath</c>,
    /// and a shell cannot set a variable whose name has a hyphen.
    /// </remarks>
    public const string EngineKind = "fairy_stockfish";

    // Full strength: Skill Level at its maximum, 20, turns the engine's
    // deliberate mistakes off, and with UCI_LimitStrength off UCI_Elo is
    // ignored. A process another caller set to play weaker keeps that setting
    // until it is set back.
    private const string FullSkillLevel = "20";
    private const string NoStrengthLimit = "false";

    // Three candidate lines, though only the best is used: the engine
    // searches differently with each number, and three is the number its
    // hints were measured with. At depth 12 its best move then matched
    // Stockfish 19's at depth 22 on every one of 12 tactical test positions,
    // three of which the contract test in HintHostingTests keeps.
    private const string CandidateLines = "3";

    // One search thread. With more, the threads share the hash table in an
    // order the scheduler decides, and the same game can get a different
    // move; one thread is also the engine's default.
    private const string SearchThreads = "1";

    // A fixed depth, never a time: a time limit is used up in full whatever
    // the position, and makes the move depend on the machine's speed.
    private const int SearchDepth = 12;
    private static readonly SearchLimit HintSearch = SearchLimit.Depth(SearchDepth);

    /// <summary>The engine's name, in the log and in messages.</summary>
    internal const string EngineName = "Fairy-Stockfish";

    public async Task<HintReply> FindBestMoveAsync(IReadOnlyList<string> moves, CancellationToken cancellationToken)
    {
        return (await LegalMoveSearch.FindAsync(
            pool, kind: EngineKind, engineName: EngineName, role: "The hint engine", rules, moves, ConfigureAsync, HintSearch, logger, cancellationToken)) switch
        {
            EngineMove { Uci: var move } => new HintMove(move),
            InvalidMoveInHistory invalid => invalid,
            GameAlreadyOver over => over,
            EngineFailed { Reason: var reason } => new HintFailed(reason),
        };
    }

    private static async Task ConfigureAsync(UciEngine engine, CancellationToken cancellationToken)
    {
        await engine.SetOptionAsync("Threads", SearchThreads, cancellationToken);
        await engine.SetOptionAsync("UCI_LimitStrength", NoStrengthLimit, cancellationToken);
        await engine.SetOptionAsync("Skill Level", FullSkillLevel, cancellationToken);
        await engine.SetOptionAsync("MultiPV", CandidateLines, cancellationToken);

        // A button, so it has no value. It empties the hash table and the
        // search's move-ordering history, as ucinewgame would, so that the
        // previous request's search cannot change this one's move.
        await engine.SetOptionAsync("Clear Hash", value: null, cancellationToken);
    }
}
