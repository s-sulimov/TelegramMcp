namespace Sulimov.TelegramMcp.TelegramClient;

using System.Text.RegularExpressions;

/// <summary>Converts found messages to export formats.</summary>
public static class MessageExportHelper
{
    /// <summary>Selects messages without duplicates.</summary>
    /// <param name="messages">Found messages.</param>
    /// <returns>The unique messages.</returns>
    public static IReadOnlyList<FoundMessage> SelectUnique(IReadOnlyList<FoundMessage> messages)
    {
        List<string> texts = [];
        List<FoundMessage> result = [];
        foreach (FoundMessage message in messages)
        {
            if (!texts.Contains(message.Text))
            {
                texts.Add(message.Text);
                result.Add(message);
            }
        }

        return result;
    }

    /// <summary>Selects messages whose text matches a pattern.</summary>
    /// <param name="messages">Found messages.</param>
    /// <param name="pattern">Regular expression.</param>
    /// <returns>The matching messages.</returns>
    public static IReadOnlyList<FoundMessage> SelectMatching(IReadOnlyList<FoundMessage> messages, string pattern) =>
        [.. messages.Where(message => new Regex(pattern, RegexOptions.Compiled).IsMatch(message.Text))];

    /// <summary>Converts messages to CSV.</summary>
    /// <param name="messages">Messages to convert.</param>
    /// <returns>The CSV text.</returns>
    public static string ConvertToCsv(IReadOnlyList<FoundMessage> messages)
    {
        var csv = "link;chat;date;text\n";
        foreach (FoundMessage message in messages)
        {
            csv += $"{message.Link};{message.ChatTitle};{message.Date};{message.Text}\n";
        }

        return csv;
    }

    /// <summary>Converts messages to an HTML page.</summary>
    /// <param name="messages">Messages to convert.</param>
    /// <returns>The HTML text.</returns>
    public static string ConvertToHtml(IReadOnlyList<FoundMessage> messages)
    {
        IEnumerable<string> rows = messages.Select(message => $"<li><a href=\"{message.Link}\">{message.ChatTitle}</a> {message.Text}</li>");
        return $"<ul>{string.Concat(rows)}</ul>";
    }
}
