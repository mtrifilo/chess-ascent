using ChessAscent.Api.Application.Opponents;
using ChessAscent.Api.Tests.Web.Games;

namespace ChessAscent.Api.Tests.Application.Games;

/// <summary>Fake opponents that write each call into the list the fake saved games write theirs into.</summary>
internal static class RecordingOpponent
{
    /// <summary>What a call to the opponent writes into the list.</summary>
    public const string Asked = "opponent";

    /// <summary>
    /// An opponent that answers each call with <paramref name="reply"/>,
    /// after writing <see cref="Asked"/> into <paramref name="events"/>.
    /// </summary>
    public static FakeOpponent Answering(List<string> events, Func<OpponentCall, OpponentReply> reply) => new()
    {
        Answer = (call, _) =>
        {
            events.Add(Asked);
            return Task.FromResult(reply(call));
        },
    };
}
