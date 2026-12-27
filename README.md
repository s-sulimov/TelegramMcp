# TelegramMcp

An [MCP](https://modelcontextprotocol.io) server for Telegram. It reads messages from explicitly added or pinned chats and channels
in a specific Telegram folder, and exposes them to MCP clients. Chats included only by folder rules are not searched.
The Telegram access is built on top of
[WTelegramClient](https://github.com/wiz0u/WTelegramClient), which works as a regular user account (MTProto), not as a bot.

The stdio MCP server and authorization command-line utility are available.

## Authorization workflow

### 1. Get an application on the Telegram site

Create a Telegram application and obtain the **api_id** and **api_hash** by following the official [manual](https://core.telegram.org/api/obtaining_api_id). Keep these values secret.

### 2. Authenticate with the command-line utility

Run the utility with the `--auth` flag, passing the application credentials and the account phone number
in international format:

```powershell
dotnet run --project src\TelegramMcp.CLI -- --auth --api-id <api_id> --api-hash <api_hash> --phone +12025550156
```

or with the built executable:

```powershell
TelegramMcp --auth --api-id <api_id> --api-hash <api_hash> --phone +12025550156
```

The values can also be provided via the environment variables `Telegram__ApiId`, `Telegram__ApiHash`
and `Telegram__Phone`.

The values can also be stored in a JSON file. Which file to use depends on where you run the utility:

- **In the repository**, copy `src\TelegramMcp.CLI\appsettings.json` to
  `src\TelegramMcp.CLI\appsettings.Development.json` and fill in the values there. This file is ignored
  by Git, copied to the Debug build output only, and not included when publishing. Never put credentials
  in the repository's `appsettings.json`: it is tracked by Git and must keep its empty defaults.
- **In a separate folder outside the repository**, for example with a published build, you can fill in
  the values directly in the `appsettings.json` next to the executable.

`appsettings.Development.json` is read only in the Development environment. The `dotnet run` launch profile
selects it automatically. Running the executable directly does not use the launch profile; it uses
the Production environment unless configured otherwise.

Command-line arguments override environment variables, and both override the JSON configuration.

Then:

1. Telegram sends a verification code to your account (another Telegram client, or SMS). Enter it when prompted.
2. If two-step verification is enabled for the account, enter the password when prompted.
3. On success the utility prints `Authorized as <user>.` and exits with code `0`. Any failure exits with a non-zero code.

### 3. Further authorization uses the session file

The authentication is performed **only once**. On success WTelegramClient saves the session
(including the negotiated authorization keys) to the `telegram.session` file next to the executable.

All subsequent runs are authorized by reading this file — no verification code or password is requested again.
To switch to another account or to start over, delete `telegram.session` and repeat the authentication.

> The session file grants full access to the account. Never share or commit it.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build the project
- A Telegram account and an application created at [my.telegram.org](https://my.telegram.org)

NuGet package versions are managed centrally in `Directory.Packages.props`; the test project SDK version is in `global.json`.

## Publishing

Run this command from the repository root:

```powershell
dotnet publish .\src\TelegramMcp.CLI\TelegramMcp.CLI.csproj
```

On 64-bit Windows (x64), the files are in `src\TelegramMcp.CLI\bin\Release\net10.0\win-x64\publish\`:

- `TelegramMcp.exe`
- `appsettings.json`
- `README.md`, the [user guide](src/TelegramMcp.CLI/USER_GUIDE.md)

On other platforms, the folder has the platform name instead of `win-x64`.

To publish to a different folder, add `-o`:

```powershell
dotnet publish .\src\TelegramMcp.CLI\TelegramMcp.CLI.csproj -o "$env:LOCALAPPDATA\TelegramMcp"
```

The .NET 10 Runtime must be installed on the machine that runs the executable; the SDK is not needed there.

`telegram.session` and `logs\` are created next to the executable, so the folder must be writable. Use a folder inside the user profile: the session gives full access to the account, and other users can read folders such as `C:\Tools`.
To update the server, stop it and publish to the same folder again. The session and logs are kept,
but `appsettings.json` can be overwritten, so it is safer to set the credentials through environment variables.

## MCP server

Start the stdio MCP server with:

```powershell
dotnet run --project src\TelegramMcp.CLI
```

Or run the published `TelegramMcp.exe` executable (see [Publishing](#publishing)). Configure the Telegram application
through `Telegram__ApiId` and `Telegram__ApiHash`. The phone number is needed only for `--auth`.
The server reads the same `telegram.session` file used by `--auth`.

To fetch the next page, call `search_folder_messages` with the previous response's
`nextCursor`. All other arguments are ignored: the original `pageSize` and `maxTextLength`
apply to every page. When `maxTextLength` is set, text is truncated at the nearest
whitespace at or before the limit, excluding the whitespace. If there is no whitespace
before the limit, text is truncated at the limit without splitting a UTF-16 surrogate pair.

Logs are written only to files under `logs\` next to the executable and include event names when available. The server never
prints protocol messages or logs to stderr/stdout.

Example MCP client configuration:

```json
{
  "servers": {
    "telegram": {
      "type": "stdio",
      "command": "TelegramMcp.exe",
      "args": [],
      "env": {
        "Telegram__ApiId": "<api_id>",
        "Telegram__ApiHash": "<api_hash>"
      }
    }
  }
}
```

For VS Code, save this as `.vscode/mcp.json` in the workspace. The `env` values are
passed to the MCP process and can be kept in local configuration instead of command-line
arguments. Do not commit real credentials or `telegram.session` to source control.

> **One-process session limit:** use only one running MCP process per `telegram.session`.
> Starting two processes with the same session file can cause `AUTH_KEY_DUPLICATED`.
> If the session file is in use, stop other MCP or authorization processes before retrying.
> Ensure `Telegram:ApiHash` is the 32-character hexadecimal hash from Telegram; an invalid
> value cannot be used to open the session. Surrounding whitespace is removed automatically;
> other invalid values must be replaced with the hash issued by Telegram.

## Manual smoke test

The automated tests replace Telegram with a mock. Before a release or after a WTelegramClient update,
check the server against a real account.

Prepare a Telegram folder with explicitly added chats: a public channel, a private channel and a supergroup
with topics. In each of them, pick a recent text message and note a word from it and the message date.

1. Run `--auth` as described in [Authorization workflow](#authorization-workflow), then connect the server
   to an MCP client using the configuration above.
2. Call `search_folder_messages` for each noted word, with a period that includes the message:

   ```json
   {
     "folder": "<folder title>",
     "keywords": ["<word>"],
     "from": "2026-01-01T00:00:00Z",
     "to": "2026-01-31T23:59:59Z"
   }
   ```

   The message is in the response, `warnings` is empty, and `link` opens that message in Telegram.
3. Repeat one of the searches with a period that does not include the message. The message is not in the response.
4. Repeat a search that finds several messages with `"pageSize": 1`, then call the tool with only `cursor` set
   to the returned `nextCursor`. The second response contains the next message and the same `totalFound`.
5. Search in a folder that does not exist. The tool returns the `FolderNotFound` error with the available folder titles.
6. Disconnect the MCP client. The `TelegramMcp` process exits.
7. Open the latest file in `logs\`. It contains no unexpected errors and no `api_hash`, phone number,
   verification code or password.

## License

See [LICENSE](LICENSE).
