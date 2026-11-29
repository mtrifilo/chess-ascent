using ChessAscent.Api.Application.Hints;
using ChessAscent.Api.Tests.Web.Games;

namespace ChessAscent.Api.Tests.Application.Games;

/// <summary>Fake hint providers that write each call into the list the fake saved games write theirs into.</summary>
internal static class RecordingHintProvider
{
    /// <summary>What a call to the hint provider writes into the list.</summary>
    public const string Asked = "hint engine";

    /// <summary>
    /// A hint provider that answers each call with <paramref name="reply"/>,
    /// after writing <see cref="Asked"/> into <paramref name="events"/>.
    /// </summary>
    public static FakeHintProvider Answering(List<string> events, Func<IReadOnlyList<string>, HintReply> reply) => new()
    {
        Answer = (moves, _) =>
        {
            events.Add(Asked);
            return Task.FromResult(reply(moves));
        },
    };
}
