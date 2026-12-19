namespace Sulimov.TelegramMcp.CLI.IntegrationTests;

using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

/// <summary>
/// A running CLI in the MCP server mode with a connected MCP client. Everything that the server writes to stdout
/// is recorded, because the client ignores the lines that are not MCP messages.
/// </summary>
internal sealed class McpServerSession : IAsyncDisposable
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);

    // Without the version the client first probes the server with a short timeout, so a busy machine changes the messages.
    private static readonly McpClientOptions ClientOptions = new() { ProtocolVersion = "2025-11-25" };

    private readonly Process process;
    private readonly ConcurrentQueue<string> standardOutputLines = new();
    private readonly Pipe clientInput = new();
    private readonly Task standardOutputRecording;
    private readonly Task<string> standardError;

    private McpServerSession(Process process)
    {
        this.process = process;
        this.standardOutputRecording = this.RecordStandardOutputAsync();
        this.standardError = process.StandardError.ReadToEndAsync();
    }

    /// <summary>Gets the client connected to the server.</summary>
    internal McpClient Client { get; private set; } = null!;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (!this.process.HasExited)
        {
            this.process.Kill(entireProcessTree: true);
            await this.process.WaitForExitAsync();
        }

        await this.Client.DisposeAsync();
        this.process.Dispose();
    }

    /// <summary>Starts the server and connects the client.</summary>
    /// <param name="startInfo">The CLI process settings.</param>
    /// <returns>The session.</returns>
    internal static async Task<McpServerSession> StartAsync(ProcessStartInfo startInfo)
    {
        Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("The CLI process did not start.");
        McpServerSession session = new(process);
        StreamClientTransport transport = new(process.StandardInput.BaseStream, session.clientInput.Reader.AsStream());
        session.Client = await McpClient.CreateAsync(transport, ClientOptions).WaitAsync(OperationTimeout);
        return session;
    }

    /// <summary>Calls the search tool.</summary>
    /// <param name="arguments">The object with the tool arguments as properties.</param>
    /// <param name="cancellationToken">The token that cancels the call.</param>
    /// <returns>The response of the tool.</returns>
    internal async Task<CallToolResult> SearchAsync(object arguments, CancellationToken cancellationToken = default) =>
        await this.Client.CallToolAsync(
            "search_folder_messages",
            JsonSerializer.SerializeToElement(arguments).EnumerateObject().ToDictionary(argument => argument.Name, argument => (object?)argument.Value),
            cancellationToken: cancellationToken);

    /// <summary>Closes stdin, as an MCP client does to stop the server, and waits for the process to exit.</summary>
    /// <returns>The exit code and everything that the server wrote to stdout and stderr.</returns>
    internal async Task<CliRunResult> StopAsync()
    {
        this.process.StandardInput.Close();
        await this.process.WaitForExitAsync().WaitAsync(OperationTimeout);
        await this.standardOutputRecording;
        return new CliRunResult(
            this.process.ExitCode,
            string.Join(Environment.NewLine, this.standardOutputLines),
            await this.standardError);
    }

    private async Task RecordStandardOutputAsync()
    {
        while (await this.process.StandardOutput.ReadLineAsync() is { } line)
        {
            this.standardOutputLines.Enqueue(line);
            await this.clientInput.Writer.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
        }

        await this.clientInput.Writer.CompleteAsync();
    }
}
