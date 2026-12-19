namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Text.Json.Serialization;
using TL;

/// <summary>A failure of a Telegram call.</summary>
/// <param name="RpcCode">The code of the error returned by Telegram, or <see langword="null"/> for a network failure.</param>
/// <param name="Message">The error message.</param>
[method: JsonConstructor]
internal sealed record FakeFailure(int? RpcCode, string Message)
{
    /// <summary>Creates the exception thrown by the Telegram client.</summary>
    /// <returns>The exception.</returns>
    internal Exception CreateException() =>
        this.RpcCode is null ? new IOException(this.Message) : new RpcException(this.RpcCode.Value, this.Message);
}
