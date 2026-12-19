# TelegramMcp: MCP server specification

This document describes how the Telegram MCP server currently works. Authorization (`--auth`) is covered only where it affects the server.

## 1. Purpose and scope

The server provides **exactly one MCP tool**, `search_folder_messages`. The tool takes a Telegram folder name, keywords and a period. It searches the chats that were explicitly added to the folder or pinned in it, and returns a link to each matching message, its text and the links it contains. Chats that belong to the folder only because of its dynamic rules are not searched. Images, documents and videos are neither returned nor downloaded.

Constraints:

- Keep the number of Telegram API requests to a minimum.
- The transport is stdio. The core logic does not depend on the transport.
- Read-only. The server never sends, edits or deletes messages, and never marks them as read.

## 2. Solution structure and dependencies

```
TelegramMcp.CLI  ──►  TelegramMcp.Tools  ──►  TelegramMcp.TelegramClient
```

References go in one direction only. `CLI` references only `Tools` directly and gets `TelegramClient` transitively. The `--auth` command is needed only by `CLI`, which uses `IAuthorizationService` from `TelegramClient` through that transitive reference. Dependencies for both modes are registered in `Tools` (section 2.2).

| Project | Responsibility | Key dependencies |
|---|---|---|
| `TelegramMcp.TelegramClient` | All communication with Telegram (WTelegramClient) and storage of result sets. Knows nothing about MCP or the transport. Returns plain DTOs. | `WTelegramClient`, `Microsoft.Extensions.Caching.Memory`, `Microsoft.Extensions.Logging.Abstractions` |
| `TelegramMcp.Tools` | MCP tool definition, input validation, pagination cursor encoding, text truncation, conversion of DTOs to MCP responses, dependency registration. Stateless, with no host or transport code (see 2.3). | `ModelContextProtocol.Core`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `TelegramMcp.TelegramClient` |
| `TelegramMcp.CLI` | Host: configuration, logging, the `--auth` command, the MCP stdio transport. No search logic (see 2.3). | `Microsoft.Extensions.Hosting`, `ModelContextProtocol`, `Serilog`, `TelegramMcp.Tools` |

### 2.1 Namespaces and conventions

Follow the existing code: `Sulimov.TelegramMcp.<Project>`, file-scoped namespaces with `using` directives after them, XML documentation for public members, `net10.0`, nullable and `ImplicitUsings` enabled. All projects are included in `src\TelegramMcp.slnx`.

### 2.2 Dependency registration

The registration extension methods are in `Tools` (`ServiceCollectionExtensions`). `TelegramClient` knows nothing about `IServiceCollection`: it consists of ordinary classes with constructors.

- `AddTelegramMcpTools(TelegramMcpToolsOptions)` is for server mode. It registers the settings, `ITelegramClientWrapper` and `IMessageSearchService` as singletons.
- `AddTelegramAuthorization()` is for the `--auth` command. It registers `ITelegramAuthorizationClientWrapper` (singleton) and `IAuthorizationService` (transient).
- The host (`CLI`, `Program.cs`) reads the configuration, sets up logging and registers the MCP server with `AddMcpServer().WithStdioServerTransport().WithTools<TelegramTools>()`, along with the `ToolArgumentTypeFilter` call filter from `Tools` (section 7).

All calls to WTelegramClient go through two wrappers: `ITelegramClientWrapper` (search) and `ITelegramAuthorizationClientWrapper` (authorization). These are what the tests replace. `IMessageSearchService` and `ITelegramClientWrapper` are `IDisposable`; the wrapper manages the lifetime of the Telegram client.

### 2.3 Project boundaries

`Tools` defines *what* the server does (the tool contract and logic). The host defines *how* it is started and configured, and how it communicates with the agent.

| | `Tools` | `CLI` |
|---|---|---|
| May use | `TelegramClient`, `ModelContextProtocol.Core`, `Microsoft.Extensions.DependencyInjection.Abstractions` (only to register its own dependencies), `ILogger` | `Tools`, `Microsoft.Extensions.Hosting` (DI, configuration, logging), `ModelContextProtocol` (hosting + transport) |
| Must not contain | Hosting, transports, ASP.NET, console I/O, command-line parsing, logging setup | Search logic, pagination, result storage, tool argument validation, use of `WTelegram`/`TL` types (except `WTelegram.Helpers.Log`, to redirect the log) |
| Entry point | The `TelegramTools` type, the `ToolArgumentTypeFilter` filter, the registration methods | `Program.cs` |

The `--auth` command exists only in `CLI`. The only thing it uses from `Tools` is the `AddTelegramAuthorization` registration method. These rules are checked in code review.

## 3. Process and session rules

- stdout is reserved for the MCP protocol. In server mode, stderr is not used for logs either: **all logs go to a file only** (Serilog, configured only in `CLI`; `Tools` and `TelegramClient` use only `ILogger`). Each entry contains the time, level, event name and message. The defaults are `logs\telegramMcp-.log` in `AppContext.BaseDirectory`, level `Information`, a new file every day, and 31 files kept. In `--auth` mode, the logs and the result are written to stderr, and the verification code and password are requested in the console.
- In server mode, all `WTelegram.Helpers.Log` output is redirected to `ILogger`. There is no separate filter for the `WTelegram` category, so its messages reach the log file according to the general log level. Secrets (`api_id`, `api_hash`, session contents) must not appear in the logs. The library's own detailed logs have not been checked for secrets (section 10).
- There is one Telegram client per process, created on the first tool call that needs it. If the session has no authorized user, the client is closed, the session file is released, and the next call creates a new client, so the server does not need a restart after `--auth`. If the session is revoked while the server is running, however, the client is not recreated and keeps the session file open, so the server must be stopped before running `--auth` again. The session is stored in `telegram.session` in `AppContext.BaseDirectory` and is shared with the authorization command.
- Only one process at a time may use a session file; otherwise Telegram can return `AUTH_KEY_DUPLICATED`. If the file is in use, the tool returns `SessionUnavailable` (section 7). This is also covered in the README.
- Server mode never starts interactive authorization and only uses an existing session. If the session is missing or has been revoked, the service returns `NotAuthorized`, which becomes a tool error (section 7).
- The server needs `Telegram:ApiId` and `Telegram:ApiHash`, the same keys the authorization command uses. `Telegram:Phone` is used only by `--auth`. Before connecting, the server checks that the session file exists, `ApiId` is a positive number and `ApiHash` is 32 hexadecimal characters (surrounding whitespace is removed).
- WTelegramClient methods do not accept a `CancellationToken`, so cancellation is checked between Telegram requests and while waiting for a free search slot. A request that has already been sent is allowed to finish, but no new ones are started.
- When the client closes stdin, the server immediately cancels running searches, releases the Telegram client and exits with code 0.

### Configuration settings

Command-line arguments take priority, followed by environment variables (`Telegram__ApiId`) and then `appsettings.json`. An invalid value is replaced with the default.

| Key | Default | Description |
|---|---|---|
| `Telegram:MaxParallelSearches` | 4 | How many chats can be searched at the same time, across the whole process. |
| `Tools:DefaultPageSize` | 20 | Page size when the agent does not set `pageSize` (1–100). |
| `Tools:MaxMatches` | 1000 | Hard limit on the number of messages in one search result. |
| `Logging:File:Path` | `logs\telegramMcp-.log` | Log file path. |
| `Logging:File:Level` | `Information` | Minimum level (Serilog level names). |
| `Logging:File:RetainedFiles` | 31 | How many log files to keep. |

## 4. Working with Telegram

This section refers to Telegram API methods. The server calls them through WTelegramClient 4.4.12 (`Messages_GetDialogFilters`, `Messages_Search`).

### Step 1. Find the folder: `messages.getDialogFilters` (1 request)

- The folder list is requested again for every search (there is no cache, section 6).
- Folder names are compared using ordinal rules, ignoring case and surrounding whitespace. The name comes from `Title.text`. If several folders have the same name, the first one is used and a warning is logged.
- Both regular (`DialogFilter`) and shared (`DialogFilterChatlist`) folders are supported. `DialogFilterDefault` ("All chats") has no name, so it cannot be found.
- If the folder is not found, the tool returns `FolderNotFound` with the available folder names (folders without a name are left out), so the agent can try again.

### Step 2. Get the chats from the folder

- Chats are taken only from `include_peers` and `pinned_peers`, with duplicates removed by type and ID. The folder's dynamic rules are not applied, so chats included only by those rules are not searched. The dialog list is not requested.
- Only channels and supergroups are kept, because message links can be built only for them (section 5, "Building message links"). Private dialogs and basic groups are skipped without any extra requests, and the type and ID of each one are added to `skippedChats` (section 7). Skipping these chats is not a failure, so they do not appear in `warnings`.

### Step 3. Search each chat: `messages.search` (1+ requests per chat and keyword)

Parameters: `peer`, `q`, `min_date` and `max_date` (UTC, with the period extended by 1 second on each side so that messages at its edges are not lost), `limit = 100`, and `offset_id` for loading further pages. No message type filter is set. Pages are loaded as long as each one is full and `offset_id` keeps moving. Loading stops at the first incomplete page, or once one keyword has more than `MaxMatches` messages in a chat.

Telegram search takes a single query string, does not support OR, and matches words rather than substrings. Therefore:

- **`matchMode = any` (OR):** one search per chat and keyword. The results are combined, and duplicates are removed by `(peerId, messageId)`.
- **`matchMode = all` (AND):** one search per chat, using a single keyword (the longest one, or the first of the longest if there are several). The other keywords are checked locally in the message text, as case-insensitive substrings. Because Telegram matches words and the local check matches substrings, the results may differ slightly from what the Telegram app shows. The tool description mentions this.
- Telegram indexes message text, including media captions.
- Chats are searched in parallel, up to the process-wide `Telegram:MaxParallelSearches` limit (see section 6). Keywords and pages within one chat are requested one after another. WTelegramClient itself retries after a `FLOOD_WAIT` up to its threshold; a longer wait counts as a chat failure.
- If a chat fails because of a Telegram or network error, the remaining keywords are not searched in it, and the reason is added to `warnings` and the log. Messages found in that chat before the failure are still returned, as are the results from other chats. A 401 error stops the whole search with `NotAuthorized`.
- The search response (`Messages_MessagesBase`) includes `chats` and `users` for the returned messages. The `username` and channel ID needed for links come from there, so **no extra requests are needed**.
- Messages with neither text nor links (media only) are dropped.
- Messages outside `[from, to]` (inclusive) are dropped by the server itself. This is needed because the requested period is one second wider on each side, and because it has not been confirmed that `min_date`/`max_date` work reliably in `messages.search` (section 10).

### Step 4. Convert to DTOs

Each message is converted to its text, the links it contains and a link to the message itself (section 5). Media is ignored and nothing is downloaded.

### Typical number of requests

| Case | Requests |
|---|---|
| N explicitly added chats, 1 keyword, few matches | 1 (folders) + N |
| N explicitly added chats, K keywords, `any` | 1 + N·K (+ further pages) |
| N explicitly added chats, K keywords, `all` | 1 + N (+ further pages) |
| Next result pages for the agent | **0** |

The server does not use `messages.exportMessageLink` (one request per message), `messages.getHistory` for scanning, or `messages.searchGlobal` (it cannot be limited to a user's folder and would require loading extra pages).

## 5. Extracting data

### Text

`Message.message` is returned as is. If the agent sets `maxTextLength`, longer text is cut at the nearest whitespace at or before that length. If there is none, it is cut at exactly that length, but never in the middle of a surrogate pair. Truncated text has `textTruncated = true`.

### Links in messages

Only absolute `http`/`https` URLs are collected, without duplicates. The link from the web page preview comes first, followed by links from the text in entity order:

1. `MessageMediaWebPage` → `webpage.url` (only for an actual `WebPage`, not `WebPageEmpty`/`WebPagePending`).
2. `MessageEntityUrl` → the part of `Message.message` given by `offset`/`length` (in UTF-16 units, the same as .NET string indexes).
3. `MessageEntityTextUrl` → `url`.

`https://` is added to values without a scheme, such as `example.com`. Other entities (mentions, hashtags, bot commands) are not treated as links.

### Building message links (no API requests)

| Chat | Link |
|---|---|
| Public channel/supergroup (has a `username`) | `https://t.me/{username}/{messageId}` |
| Private channel/supergroup | `https://t.me/c/{channelId}/{messageId}` (`channelId` is `Channel.id` from the TL object, without the `-100` prefix) |
| Supergroup with topics (forum), message in a topic | `https://t.me/{username}/{topicId}/{messageId}` or `https://t.me/c/{channelId}/{topicId}/{messageId}`; the topic ID comes from `MessageReplyHeader` (`forum_topic`, `reply_to_top_id` / `reply_to_msg_id`) |
| Private dialog, basic group | **no link, so the chat is skipped** (and listed in `skippedChats`) |

If a channel has several usernames, the first active one is used. Links are built by a pure static function in `TelegramClient`, covered by unit tests.

## 6. Caching and pagination state

**Telegram data is not cached.** Every new search reads the folder list again (1 request). The dialog list needed for dynamic rules is not requested.

The only state is the result set of each search, which is kept for pagination so that further pages need no new Telegram requests. It is temporary page storage and is never reused by other searches. Because it holds data received from Telegram and exists to avoid repeated requests, **it is kept in `TelegramClient`**, not in `Tools`:

- The storage is an internal detail of `IMessageSearchService`: a thread-safe `FolderSearchCache` built on `MemoryCache`, with a 15-minute sliding TTL and a limit of 20 result sets. Both values are fixed in the code.
- Each search (`SearchInFolderAsync`) creates a new result set and returns its `SearchId`, a random ID that cannot be guessed (`Guid.NewGuid()`). `pageSize` and `maxTextLength` are stored with the messages and apply to every page. `GetPageAsync(searchId, offset)` finds the result set by this ID, so a cursor given to the agent (`searchId + offset`) always points to its own search. Pages are returned without contacting Telegram.
- Parallel searches, whether from several agents or several simultaneous calls, are independent: each has its own `SearchId` and its own immutable result set, and they share no mutable state. The storage is thread-safe and result sets are only read after they are created, so `GetPageAsync` can be called in parallel. What the searches do share is the single Telegram client. For this reason, the parallelism limit (section 4, step 3) applies to **the whole process** (a shared `SemaphoreSlim`) rather than to each search, so that simultaneous searches do not multiply the load and trigger `FLOOD_WAIT`.
- The limit of 20 result sets is shared by all searches. When it is reached, the least recently used sets are removed, and their cursors return `CursorExpired`.

## 7. MCP tool contract

### The `search_folder_messages` tool

Description (shown to the agent): *Searches messages in explicitly added or pinned chats of a Telegram folder by keywords within a period. Chats included only by folder rules are not searched. Returns links to messages, their text and links contained in them. Media is not returned. Private dialogs and basic groups are not searched and are listed in skippedChats. Chats whose search failed are listed in warnings. complete is true only if every searched chat succeeded and the result was not truncated by the match limit; skipped chats do not affect it. Telegram server search is word-based; all-mode uses local substring checking.*

Annotations: `readOnly = true`, `destructive = false`, `idempotent = false`, `openWorld = true`.

#### Input

All parameters are optional in the JSON schema. Whether a parameter is required depends on `cursor`, and this is checked when the tool is called.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `folder` | string | yes (unless `cursor` is set) | — | Telegram folder name (case and surrounding whitespace are ignored). |
| `keywords` | string[] | yes (unless `cursor` is set) | — | 1–10 non-empty words or phrases; surrounding whitespace is removed. |
| `matchMode` | `"any"` \| `"all"` | no | `"any"` | `any`: at least one keyword; `all`: every keyword. Case is ignored. |
| `from` | string | yes (unless `cursor` is set) | — | Start of the period in UTC, inclusive, strictly in the `yyyy-MM-ddTHH:mm:ssZ` format. |
| `to` | string | no | now | End of the period in UTC, inclusive, in the same format. |
| `pageSize` | int | no | `Tools:DefaultPageSize` (20) | 1–100. Applies to every page of the search. |
| `maxTextLength` | int | no | no limit | If set (≥ 1), message text is truncated to this length in UTF-16 units (section 5). Applies to every page of the search. |
| `cursor` | string | no | — | Opaque cursor from the previous response. If set, the values of all other parameters are ignored, including `pageSize` and `maxTextLength`. |

Validation covers the limits in the table and `from ≤ to`. All errors found are returned in one `InvalidArguments` message, separated by `; `. `ToolArgumentTypeFilter` checks the JSON types of the arguments before the tool is called, even when `cursor` is set. An integer passed as a string is accepted.

#### Output (structured JSON, also serialized as text content)

```json
{
  "totalFound": 57,
  "page": { "offset": 0, "returned": 20, "nextCursor": "search-id:20" },
  "messages": [
    {
      "link": "https://t.me/channel_name/12345",
      "chat": "Chat title",
      "date": "2025-11-20T09:15:00Z",
      "text": "Message text...",
      "textTruncated": false,
      "links": ["https://example.com/a"]
    }
  ],
  "warnings": ["Chat InputPeerChannel 456 skipped: Telegram search failed (flood wait)."],
  "skippedChats": ["InputPeerChat 123", "InputPeerUser 789"],
  "truncated": false,
  "complete": false
}
```

- Messages are sorted by `date`, newest first, and then by `link` if the dates are equal.
- `totalFound` is the number of messages in the stored result set, before it is split into pages.
- `truncated = true` means that the hard limit `MaxMatches` (1000 by default) was reached and older matches were dropped. The agent should use a shorter period.
- `warnings` contains only search failures: chats where the search did not run or was interrupted by a Telegram or network error. There is at most one entry per chat.
- `skippedChats` lists the folder's chats that the search rules exclude without contacting Telegram: private dialogs and basic groups, for which message links cannot be built. Each item is the chat type and ID (for example, `InputPeerChat 123`); chat names are not returned. The array is empty if there are no such chats.
- `complete = true` only if every searched chat was processed without failures and the results were not cut off by `MaxMatches`. If there are `warnings` or `MaxMatches` was reached, `complete = false`. So `truncated = true` always means `complete = false`, but not the other way around. Chats in `skippedChats` are not part of the search and do not affect `complete`.
- `complete`, `warnings` and `skippedChats` are stored with the result set and returned on every page.
- The last page has no `nextCursor`. The cursor format is `searchId:offset`.

#### Errors (tool errors with `isError = true` and a short, clear message without stack traces)

| Code | When |
|---|---|
| `NotAuthorized` | The session file does not exist, the session has no authorized user, or Telegram returned 401. The message says to run `TelegramMcp --auth ...` first. |
| `SessionUnavailable` | The session file could not be opened, most likely because another process is using it. The message says to stop other TelegramMcp processes and repeat the search. A warning with the original error is logged. OS error codes are not examined, so that the behavior does not depend on the platform. |
| `FolderNotFound` | There is no folder with this name. The message lists the available folder names. |
| `InvalidArguments` | Validation failed, including a wrong JSON type. The message names the invalid arguments. |
| `CursorExpired` | The cursor is unknown, has expired, has an invalid format or points past the end of the results. The message gives the reason and asks to repeat the search. |
| `TelegramError` | Telegram or the network failed while connecting or reading folders; the search failed in every chat and nothing was found; `ApiId`/`ApiHash` is invalid (the message says so); or an unexpected error occurred. The message contains no sensitive details, and the cause is logged (except for invalid settings). A failure in only some of the chats is not an error (section 4, step 3): the response is returned with `complete = false`. |
| `InternalError` | The service returned an invalid result (a bug in the server code). |

If the client cancels the request or disconnects, the search stops (section 3). This is logged as `TelegramSearchCanceled` at the `Information` level, not as a failure.

Secrets (`api_id`, `api_hash`, phone number, session contents) must not appear in tool responses or logs.

## 8. Interfaces

`TelegramClient`:

```csharp
public interface IMessageSearchService : IDisposable
{
    // New search: loads all matches from Telegram, stores the result set and returns the first page.
    Task<FolderSearchResult> SearchInFolderAsync(FolderSearchRequest request, CancellationToken cancellationToken);

    // Next pages of an existing search, identified by SearchId; no Telegram requests.
    // Returns CursorExpired if the id is unknown or expired, CursorOutOfRange if the offset is past the last message.
    Task<FolderSearchResult> GetPageAsync(string searchId, int offset, CancellationToken cancellationToken);
}

public sealed record FolderSearchRequest(
    string FolderTitle, IReadOnlyList<string> Keywords, MatchMode MatchMode,
    DateTimeOffset From, DateTimeOffset To, int PageSize, int MaxMatches, int? MaxTextLength = null);

public sealed record FolderSearchPage(
    string SearchId, int TotalFound, int Offset, IReadOnlyList<FoundMessage> Messages,
    IReadOnlyList<string> Warnings, IReadOnlyList<string> SkippedChats, bool Truncated, bool Complete,
    int? MaxTextLength = null);

public sealed record FoundMessage(
    string Link, string ChatTitle, DateTimeOffset Date, string Text, IReadOnlyList<string> Links);

public interface ITelegramClientWrapper : IDisposable
{
    (TelegramSettingsError Error, string? Description) ValidateSettings();
    bool IsAuthorized();
    Task ConnectAsync();
    Task<Messages_DialogFilters> GetDialogFiltersAsync();
    Task<Messages_MessagesBase> SearchMessagesAsync(
        InputPeer peer, string query, DateTime minDate, DateTime maxDate, int offsetId, int limit);
}
```

Expected search and pagination errors are returned in `FolderSearchResult`, which contains the status, the page on success, and error details such as `AvailableFolders`. All search logic is in `MessageSearchService`. Its internal helpers are `FolderSearchCache` (result sets) and `MessageLinkHelper` (links).

`Tools` contains:

- `TelegramTools`, a class marked `[McpServerToolType]` with a single `[McpServerTool(Name = "search_folder_messages")]` method. Argument validation, creating and parsing the `cursor` (`searchId:offset`), truncating text to `maxTextLength`, and converting results and errors to MCP responses are also done in this project.
- `ToolArgumentTypeFilter`, which checks the JSON types of arguments.
- `ToolsOptions` (`MaxMatches` and the default page size).

`Tools` keeps no state and does not contact Telegram itself.

## 9. Testing

The tests use MSTest (`MSTest.Sdk`, Microsoft.Testing.Platform) and are built as executables. Run them with `dotnet test` or start the built file directly. The tests never access the real network.

- **`TelegramMcp.TelegramClient.Tests`, `TelegramMcp.Tools.Tests`** are unit tests, and each project tests only its own target project. Telegram is replaced with mocks of the wrappers (NSubstitute).
- **`TelegramMcp.CLI.IntegrationTests`** runs the built CLI as a separate process, both with `--auth` and in server mode with a real MCP client. The tests check responses, stdout, stderr, the exit code and the log.
  - The Telegram wrapper is replaced with a mock inside the CLI process by a startup hook (`DOTNET_STARTUP_HOOKS`) from `TelegramMcp.CLI.IntegrationTests.Fakes`. The production code contains nothing specific to this.
  - The CLI runs from a copy without the session file, so a test cannot reach a real account. The copies and test files are kept in `cli-runs` in the test build folder and deleted after the run.
  - The tests start `TelegramMcp.exe`, so they run only on Windows.
- The manual smoke test with an MCP client and a real account is described in the README ("Manual smoke test").

## 10. Not verified

- Whether `min_date`/`max_date` work reliably in `messages.search` (the server's own period check is a safeguard).
- Whether detailed WTelegramClient logs are free of secrets.
