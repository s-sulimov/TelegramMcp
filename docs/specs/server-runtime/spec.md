# Server runtime

This document describes how the server process works regardless of the tool: logs, the Telegram session, configuration settings, cancellation and shutdown. The `--auth` mode is described in [Authorization](../authorization/spec.md) and is covered here only where it affects the server.

## Process and session rules

- stdout is reserved for the MCP protocol. In server mode, stderr is not used for logs either: **all logs go to a file only**. Each entry contains the time, level, event name and message. The defaults are `logs\telegramMcp-.log` next to the executable, level `Information`, a new file every day, and 31 files kept. The output of the `--auth` mode is described in [Authorization](../authorization/spec.md#result).
- In server mode, all the log output of WTelegramClient goes to the same log file. It has no separate filter, so its messages are written according to the general log level. Secrets (`api_id`, `api_hash`, phone number, session contents) must not appear in the logs.
- At the `Verbose` level, the MCP library writes whole requests and responses to the log file, including search keywords and message texts. This is accepted: the log stays on the user's computer, and the level has to be turned on deliberately.
- There is one Telegram client per process, created on the first tool call that needs it. If the session has no authorized user, the client is closed, the session file is released, and the next call creates a new client, so the server does not need a restart after `--auth`. If the session is revoked while the server is running, however, the client is not recreated and keeps the session file open, so the server must be stopped before running `--auth` again. If the connection is lost during a search and cannot be restored, the remaining requests fail at once instead of waiting, and their chats are added to `warnings`. Known problem: WTelegramClient never repeats a failed connection, so after one every search returns `TelegramError` until the server is restarted. The session is stored in `telegram.session` next to the executable and is shared with the authorization command.
- Only one process at a time may use a session file; otherwise Telegram can return `AUTH_KEY_DUPLICATED`. If the file is in use, the tool returns `SessionUnavailable` ([errors](../folder-search/contract.md#errors-tool-errors-with-iserror--true-and-a-short-clear-message-without-stack-traces)). The [user guide](../../../src/TelegramMcp.CLI/USER_GUIDE.md#limitations) explains this to the user.
- Server mode never starts interactive authorization and only uses an existing session. If the session is missing or has been revoked, the tool returns `NotAuthorized` ([errors](../folder-search/contract.md#errors-tool-errors-with-iserror--true-and-a-short-clear-message-without-stack-traces)).
- The server needs `Telegram:ApiId` and `Telegram:ApiHash`, the same keys the authorization command uses. `Telegram:Phone` is used only by `--auth`. Before connecting, the server checks that the session file exists, `ApiId` is a positive number and `ApiHash` is 32 hexadecimal characters (surrounding whitespace is removed).
- WTelegramClient cannot cancel a request, so cancellation is checked between Telegram requests and while waiting for a free search slot. A request that has already been sent is allowed to finish, but no new ones are started.
- When the client closes stdin, the server immediately cancels running searches, releases the Telegram client and exits with code 0.

## Configuration settings

Command-line arguments take priority, followed by environment variables (`Telegram__ApiId`) and then `appsettings.json`. An invalid value is replaced with the default.

| Key | Default | Description |
|---|---|---|
| `Telegram:MaxParallelSearches` | 4 | How many chats can be searched at the same time, across the whole process. |
| `Tools:DefaultPageSize` | 20 | Page size when the agent does not set `pageSize` (1–100). |
| `Tools:MaxMatches` | 1000 | Hard limit on the number of messages in one search result. |
| `Logging:File:Path` | `logs\telegramMcp-.log` | Log file path. |
| `Logging:File:Level` | `Information` | Minimum level (Serilog level names). |
| `Logging:File:RetainedFiles` | 31 | How many log files to keep. |
