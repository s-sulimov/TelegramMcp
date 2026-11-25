# TelegramMcp

An [MCP](https://modelcontextprotocol.io) server for Telegram. It reads messages from the chats and channels
that belong to a specific Telegram folder, and exposes them to MCP clients. The Telegram access is built on top of
[WTelegramClient](https://github.com/wiz0u/WTelegramClient), which works as a regular user account (MTProto), not as a bot.

> **Status:** the authorization command-line utility is implemented. The MCP server mode itself is not implemented yet.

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

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A Telegram account and an application created at [my.telegram.org](https://my.telegram.org)

## License

See [LICENSE](LICENSE).
