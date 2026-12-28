namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>A successful response of the search tool, as an MCP client sees it.</summary>
/// <param name="TotalFound">The number of messages on all pages.</param>
/// <param name="Page">The position of the page.</param>
/// <param name="Messages">The messages of the page.</param>
/// <param name="Warnings">The chats whose search failed.</param>
/// <param name="SkippedChats">The chats that are not searched.</param>
/// <param name="Truncated">Whether older matches were dropped because of the match limit.</param>
/// <param name="Complete">Whether all chats were searched and nothing was dropped.</param>
internal sealed record SearchPage(
    int TotalFound,
    SearchPagePosition Page,
    SearchPageMessage[] Messages,
    string[] Warnings,
    string[] SkippedChats,
    bool Truncated,
    bool Complete)
{
    /// <summary>Gets the links to the messages of the page.</summary>
    internal string[] MessageLinks => [.. this.Messages.Select(message => message.Link)];
}
