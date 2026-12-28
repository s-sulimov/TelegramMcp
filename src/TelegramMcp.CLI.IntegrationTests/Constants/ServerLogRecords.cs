namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

/// <summary>The log records that the server writes after a tool call.</summary>
internal static class ServerLogRecords
{
    /// <summary>The record about a successful search.</summary>
    internal const string SearchSucceeded = "[INF] ToolCallCompleted \"search_folder_messages\" completed. IsError = false.";

    /// <summary>The record about a search that returned an error.</summary>
    internal const string SearchReturnedError = "[INF] ToolCallCompleted \"search_folder_messages\" completed. IsError = true.";

    /// <summary>The record about a search stopped by the client.</summary>
    internal const string SearchCanceled = "[INF] TelegramSearchCanceled Telegram search was canceled.";
}
