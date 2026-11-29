using System.Buffers.Binary;
using System.Buffers.Text;
using ChessAscent.Api.Application.Games;

namespace ChessAscent.Api.Web.Games;

/// <summary>
/// The text form of a <see cref="GameListCursor"/>: the opaque string the API
/// sends as a page's next cursor, which a client passes back unchanged.
/// </summary>
internal static class GameListCursorText
{
    // Eight bytes of UTC ticks, then the sixteen bytes of the id.
    private const int TicksLength = sizeof(long);
    private const int EncodedLength = TicksLength + 16;

    /// <summary>The cursor as the URL-safe text the API sends.</summary>
    public static string Encode(this GameListCursor cursor)
    {
        Span<byte> bytes = stackalloc byte[EncodedLength];
        BinaryPrimitives.WriteInt64BigEndian(bytes, cursor.UpdatedAt.UtcTicks);
        cursor.Id.TryWriteBytes(bytes[TicksLength..], bigEndian: true, out _);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>Reads a cursor that <see cref="Encode"/> wrote.</summary>
    /// <returns>Whether <paramref name="text"/> is one; anything else, including any other length, is not.</returns>
    public static bool TryDecode(string text, out GameListCursor cursor)
    {
        cursor = default;

        // TryDecodeFromChars returns false only when the bytes do not fit,
        // and throws on text that is not base64url, so the text is checked
        // first.
        if (!Base64Url.IsValid(text, out var decodedLength) || decodedLength != EncodedLength)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[EncodedLength];
        Base64Url.DecodeFromChars(text, bytes);
        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
        if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        cursor = new GameListCursor(
            new DateTimeOffset(ticks, TimeSpan.Zero), new Guid(bytes[TicksLength..], bigEndian: true));
        return true;
    }
}
