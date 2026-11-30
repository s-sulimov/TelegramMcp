namespace Sulimov.TelegramMcp.Tools;

/// <summary>Encodes and decodes opaque search cursors.</summary>
internal static class CursorCodec
{
    /// <summary>Encodes a search identifier and page offset.</summary>
    public static string Encode(string searchId, int offset)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes($"{searchId}:{offset}");
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Decodes a search identifier and page offset.</summary>
    public static bool TryDecode(string cursor, out string searchId, out int offset)
    {
        searchId = "";
        offset = 0;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        var normalized = cursor.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + ((4 - normalized.Length % 4) % 4), '=');
        var bytes = new byte[normalized.Length / 4 * 3];
        if (!Convert.TryFromBase64String(normalized, bytes, out var bytesWritten))
        {
            return false;
        }

        var value = System.Text.Encoding.UTF8.GetString(bytes, 0, bytesWritten);
        var separator = value.LastIndexOf(':');
        if (separator <= 0 || !int.TryParse(value[(separator + 1)..], out var parsedOffset) || parsedOffset < 0)
        {
            return false;
        }

        searchId = value[..separator];
        offset = parsedOffset;
        return true;
    }
}
