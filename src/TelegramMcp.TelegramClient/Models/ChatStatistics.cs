namespace Sulimov.TelegramMcp.TelegramClient;

using TL;

/// <summary>Activity of one chat within a period.</summary>
/// <param name="Peer">Inspected chat.</param>
/// <param name="MessageCount">Number of messages.</param>
/// <param name="AverageLength">Average length of the message text.</param>
/// <param name="TotalViews">Total number of views.</param>
/// <param name="Activity">Activity level of the chat.</param>
public sealed record ChatStatistics(
    InputPeer Peer,
    int MessageCount,
    double AverageLength,
    int TotalViews,
    string Activity);
