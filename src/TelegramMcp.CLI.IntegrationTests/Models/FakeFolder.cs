namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>A Telegram folder.</summary>
/// <param name="Title">The folder title.</param>
/// <param name="Chats">The chats explicitly added to the folder.</param>
internal sealed record FakeFolder(string Title, params FakeChat[] Chats);
