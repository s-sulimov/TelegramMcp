# TelegramMcp

TelegramMcp is a local [MCP](https://modelcontextprotocol.io) server that lets an AI assistant search messages in the chats and channels of a Telegram folder. The assistant gets the text of the matching messages and links to them.

The server works on behalf of a regular Telegram user through [WTelegramClient](https://github.com/wiz0u/WTelegramClient), not as a bot. It only reads messages.

To install and use the program, follow the [user guide](src/TelegramMcp.CLI/USER_GUIDE.md).

## Documentation

| Document | What it is for |
|---|---|
| [User guide](src/TelegramMcp.CLI/USER_GUIDE.md) | Installing, signing in, connecting an AI application, limitations, troubleshooting |
| [Architecture](docs/ARCHITECTURE.md) | Projects, their boundaries, architecture rules, automated tests |
| [Specification](docs/SPEC.md) | The map of the feature specs: how the server behaves |
| [Code conventions](AGENTS.md) | Rules for developers and AI agents |

## Development

### Requirements

- Windows or Linux.
- The .NET SDK of the version in [global.json](global.json) and the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
- For manual testing, a Telegram account with an [API ID and hash](src/TelegramMcp.CLI/USER_GUIDE.md#2-get-your-telegram-api-id-and-hash).

### Build and test

Run the commands from the repository root:

```powershell
dotnet build src/TelegramMcp.slnx
dotnet test --solution src/TelegramMcp.slnx
```

The automated tests do not need a Telegram account.

### Run locally

1. Copy `src/TelegramMcp.CLI/appsettings.json` to `src/TelegramMcp.CLI/appsettings.Development.json` and fill in `ApiId`, `ApiHash` and `Phone`. Git ignores the new file. Never put credentials in `appsettings.json`: Git tracks it.
2. Sign in to Telegram. The process is described in the [user guide](src/TelegramMcp.CLI/USER_GUIDE.md#3-sign-in-to-telegram), but here only the `--auth` option is needed: the values come from the file. This creates `telegram.session` in the build output folder:

   ```powershell
   dotnet run --project src/TelegramMcp.CLI -- --auth
   ```

3. Connect the server to an MCP client. For VS Code, save this as `.vscode/mcp.json`:

   ```json
   {
     "servers": {
       "telegram": {
         "type": "stdio",
         "command": "${workspaceFolder}/src/TelegramMcp.CLI/bin/Debug/net10.0/TelegramMcp",
         "env": { "DOTNET_ENVIRONMENT": "Development" }
       }
     }
   }
   ```

`appsettings.Development.json` is read only in the Development environment, and its values override `appsettings.json`. `dotnet run` selects it automatically, and the configuration above sets it for the MCP client.

Stop the server before you build the project or sign in again: it holds the program and the session file open. Other settings and their sources are described in [Server runtime](docs/specs/server-runtime/spec.md#configuration-settings) and [Authorization](docs/specs/authorization/spec.md#starting).

> `telegram.session` gives full access to the account. Never share or commit it.
>
> The session file, the logs and `appsettings.Development.json` with your credentials are all inside the project folder, so make sure that other users of the computer cannot open it. On Windows, keep the project inside your user profile, not in a folder such as `C:\Projects`. On Linux, run `chmod 700 .` in the repository root.

### Publish

```powershell
dotnet publish src/TelegramMcp.CLI/TelegramMcp.CLI.csproj -o "$HOME/TelegramMcp"
```

The folder will contain:

- `TelegramMcp`: the program in a single file. It needs the .NET 10 Runtime.
- `appsettings.json`: the settings file with empty values.
- `README.md`: the [user guide](src/TelegramMcp.CLI/USER_GUIDE.md).

The program also keeps the Telegram session and the logs in this folder, so keep it inside your user profile and make sure that other users of the computer cannot open it. On Linux, run `chmod 700 "$HOME/TelegramMcp"`. Before you publish over an existing installation, stop the server and save your `appsettings.json`: it can be overwritten.

### Manual testing

The automated tests replace Telegram with a mock, so check the server by hand against a real account before merging a feature, before a release and after a WTelegramClient update. Make sure that the changed behavior matches its [spec](docs/SPEC.md), and that the log in the `logs` folder next to the program has no unexpected errors or secrets.

You can test through an MCP client, as described in [Run locally](#run-locally), or send messages to the server directly. For the second way, sign in, start the server and paste [JSON-RPC](https://www.jsonrpc.org/specification) messages into the console, each on one line:

```powershell
dotnet run --project src/TelegramMcp.CLI
```

1. Open the connection. These two messages always come first:

   ```json
   {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"manual-test","version":"1.0"}}}
   {"jsonrpc":"2.0","method":"notifications/initialized"}
   ```

2. Get the list of tools:

   ```json
   {"jsonrpc":"2.0","id":2,"method":"tools/list"}
   ```

3. Search for messages:

   ```json
   {"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"search_folder_messages","arguments":{"folder":"News","keywords":["release"],"from":"2026-01-01T00:00:00Z","to":"2026-01-31T23:59:59Z","pageSize":5}}}
   ```

4. Get the next page with the `nextCursor` value from the previous response:

   ```json
   {"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"search_folder_messages","arguments":{"cursor":"<nextCursor>"}}}
   ```

To stop the server, press Ctrl+C. All the parameters, the response and the errors are described in [Folder search contract](docs/specs/folder-search/contract.md).

## License

[Apache License 2.0](LICENSE)
