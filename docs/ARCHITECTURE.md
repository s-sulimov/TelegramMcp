# TelegramMcp architecture

This document describes how the project is structured, which boundaries must not be broken, and why. The server's behavior (search algorithm, tool contract, error codes, settings) is described in the specs, and [SPEC.md](SPEC.md) is their map. The coding rules are in [AGENTS.md](../AGENTS.md).

This document can be understood without the specification. Open `SPEC.md` only if the task changes the server's behavior: it is a map that leads to the specs, and you read only those you need.

## 1. Overview

TelegramMcp is a local MCP server with a single tool, `search_folder_messages`, which searches for messages in the chats of a Telegram folder. The server acts on behalf of a regular user and only reads data.

```
AI application ──stdio──►  CLI  ──►  Tools  ──►  TelegramClient  ──MTProto──►  Telegram
```

The program runs in one of two modes:

- **Server** (default) responds to tool calls and uses an existing Telegram session.
- **Authorization** (`--auth`) creates the session file once and exits.

The path of a single search:

1. `CLI` receives the call over stdio. `ToolArgumentTypeFilter` checks the JSON types of the arguments.
2. `TelegramTools` validates the argument values and creates a `FolderSearchRequest`.
3. `MessageSearchService` searches for messages through `ITelegramClientWrapper`, stores the result and returns the first page.
4. `Tools` converts the `FolderSearchResult` to an MCP response.

Further pages come from the stored result, without contacting Telegram.

## 2. Projects

| Project | Responsible for | Must not contain |
|---|---|---|
| `TelegramMcp.TelegramClient` | Communication with Telegram, search logic, link building, storage of search results | MCP, transport, host, DI container, reading configuration, logging setup |
| `TelegramMcp.Tools` | The MCP tool contract: description, argument validation, cursor, text truncation, responses and errors. Dependency registration | Host, transport, console, command-line parsing, logging setup, calls to Telegram, state |
| `TelegramMcp.CLI` | Startup: configuration, logging, stdio transport, the `--auth` command | Search logic, pagination, result storage, tool argument validation |

In short: `TelegramClient` knows *how to get the data*, `Tools` knows *what the server offers to the agent*, and `CLI` knows *how the server is started*.

Test projects:

| Project | What it tests |
|---|---|
| `TelegramMcp.TelegramClient.Tests`, `TelegramMcp.Tools.Tests` | Unit tests; each project tests only its own library |
| `TelegramMcp.CLI.IntegrationTests` | The built program as a separate process, in both modes |
| `TelegramMcp.CLI.IntegrationTests.Fakes` | Contains no tests. Replaces the Telegram wrapper (see ARCH-4) inside the `CLI` process |

### Running the tests

The tests use MSTest (`MSTest.Sdk`, Microsoft.Testing.Platform) and are built as executables. Run them with `dotnet test` or start the built file directly. The tests never access the real network.

- **`TelegramMcp.TelegramClient.Tests`, `TelegramMcp.Tools.Tests`** are unit tests, and each project tests only its own target project. Telegram is replaced with mocks of the wrappers (NSubstitute).
- **`TelegramMcp.CLI.IntegrationTests`** runs the built CLI as a separate process, both with `--auth` and in server mode with a real MCP client. The tests check responses, stdout, stderr, the exit code and the log.
  - The Telegram wrapper is replaced with a mock inside the CLI process by a startup hook (`DOTNET_STARTUP_HOOKS`) from `TelegramMcp.CLI.IntegrationTests.Fakes`.
  - The CLI runs from a copy without the session file, so a test cannot reach a real account. The copies and test files are kept in `cli-runs` in the test build folder and deleted after the run.
- The manual test with an MCP client and a real account is described in the [README](../README.md#manual-testing).

## 3. Rules

Reviews can refer to rules by number. The numbers do not change: a new rule gets the next number, and the number of a removed rule is not reused.

### ARCH-1. Project references go in one direction only

`CLI → Tools → TelegramClient`. `CLI` references only `Tools` directly and gets `TelegramClient` transitively.

**Why:** the lower projects can be changed, tested and used without the upper ones.

### ARCH-2. `TelegramClient` knows nothing about MCP or how the program is started

It has no references to `ModelContextProtocol*`, `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.DependencyInjection*` or `Microsoft.Extensions.Configuration*`. It consists of ordinary classes with constructors.

**Why:** the search logic does not depend on who calls it or over which transport.

### ARCH-3. `WTelegram` and `TL` types do not leave `TelegramClient`

`IMessageSearchService` accepts and returns only the project's own models. The only exception is `WTelegram.Helpers.Log` in `CLI`, which is used to redirect the library's log to the common one.

**Why:** updating or replacing the library affects only one project.

### ARCH-4. Telegram is called only through the wrappers

`ITelegramClientWrapper` is used for search, and `ITelegramAuthorizationClientWrapper` for authorization. Other classes do not create a `WTelegram.Client` or call its methods. The wrappers contain no search logic.

**Why:** the wrappers are the only thing that the tests replace. A call that bypasses them cannot be tested without a real account.

### ARCH-5. `Tools` is stateless and does not depend on the host

Of the MCP libraries, the project uses only `ModelContextProtocol.Core`. It needs the `Microsoft.Extensions.DependencyInjection.Abstractions` package only to register dependencies.

**Why:** the same tool can be connected to another host or transport without changes.

### ARCH-6. `CLI` contains only startup and configuration code

`CLI` validates command-line options and configuration values, but not tool arguments.

**Why:** the startup code is covered only by slow integration tests, so it should contain as little logic as possible.

### ARCH-7. Library dependencies are registered in `Tools`

`ServiceCollectionExtensions` provides `AddTelegramMcpTools` (server) and `AddTelegramAuthorization` (authorization) for this. `CLI` calls these methods and registers only its own classes and the MCP server itself.

**Why:** the dependencies of each mode are visible in one place, and `TelegramClient` does not depend on the DI container.

### ARCH-8. State is kept in `TelegramClient`, and there is as little of it as possible

Only the Telegram client and the search results needed for pagination live between calls.

- There is one Telegram client (`WTelegram.Client`) per process. The `TelegramClientWrapper` class creates it on first use and releases it when the server stops. No other class manages it.
- A stored search result does not change and is not used by other searches.
- The limit on parallel requests applies to the whole process, not to each search.

**Why:** parallel searches do not affect each other and do not exceed the Telegram limits together.

### ARCH-9. The server only reads data

In server mode, only reading methods of the Telegram API are called. The server does not send, edit or delete messages, does not mark them as read, and does not start authorization.

**Why:** the server is controlled by an AI agent on behalf of a real account. An agent's mistake must not change anything in Telegram.

### ARCH-10. The number of Telegram requests is kept to a minimum

A new API request is allowed only if the data is not in the responses already received. A request for each message found is not allowed. Moving between pages makes no requests.

**Why:** Telegram temporarily restricts accounts that send requests too often (`FLOOD_WAIT`).

### ARCH-11. stdout belongs to the MCP protocol

In server mode, logs are written only to a file. `CLI` sets up logging; the other projects use only `ILogger`.

**Why:** any other text in stdout breaks communication with the client.

### ARCH-12. Secrets do not appear in logs or responses

Secrets are `api_id`, `api_hash`, the phone number and the session contents. The text of unexpected exceptions and stack traces are not included in responses to the agent.

**Why:** the session file gives full access to the account, and tool responses are sent to the AI application.

## 4. Established approaches

**Errors.** Expected search errors are returned as a `FolderSearchResult` with a `FolderSearchStatus`, not as an exception. `Tools` converts the status to an MCP error code. A failure in one chat does not stop the search: it is added to `warnings`, and the other results are returned.

**Models.** `TelegramClient` and `Tools` have their own models. The `Tools` models (`*Dto`) define the JSON that the agent sees, so a change to an internal model does not silently change the contract.

**Settings.** Only `CLI` reads the configuration. It replaces invalid values with defaults and passes the settings on in `TelegramMcpToolsOptions`. The libraries receive ready-made objects and know nothing about `IConfiguration`.

**Cancellation.** The `CancellationToken` is passed from the tool down to the search. WTelegramClient methods do not accept it, so cancellation is checked between requests. Cancellation is not an error.

**Pure functions.** Conversions without I/O, such as link building, are placed in static classes and tested separately.

**Visibility.** Types and their members get the lowest visibility that is sufficient:

- `private` is the default. A type that only one class needs is nested in that class.
- `internal` is used only if other types in the same project need the type or member. For top-level types this is the minimum: C# does not allow them to be `private`.
- `public` is used only if another production assembly needs the type or member. Test assemblies do not count. A public interface makes its whole contract public: the types in its signatures and the ways to create them. Without them, another assembly could neither implement nor replace the interface.

Visibility is never raised for the sake of tests. `private` methods are tested through the `internal` and `public` methods that use them. `InternalsVisibleTo` gives tests access only to what has to be `internal` anyway. A project opens its `internal` members only to its own test project. `DynamicProxyGenAssembly2` is the exception: the mocking library needs it to replace `internal` types.

**Replacing Telegram in integration tests.** The wrapper is replaced through `DOTNET_STARTUP_HOOKS`. The production code contains nothing that exists only for tests.

## 5. Deliberate simplifications

The absence of the following is a decision, not an oversight. Changing it requires a new reason.

- **No separate domain and application layers.** Three projects are enough for one tool.
- **No cache of Telegram data.** The folder list is requested for every search.
- **Search results are kept only in memory.** After the server restarts, old cursors no longer work.
- **The lifetime and number of stored results are set in code,** not in the settings.
- **No request retries of our own.** WTelegramClient handles short `FLOOD_WAIT` delays; a longer one counts as a chat failure.
- **The `Verbose` log level includes search keywords and message texts.** The MCP library writes them, and they are not filtered: the log file is local, and the default level does not include them.
- **Dynamic folder rules are not applied.** Only explicitly added and pinned chats are searched.
- **The integration tests run only on Windows,** because they start `TelegramMcp.exe`.

## 6. Known deviations

These places differ from the approaches above. They are not a model for new code.

- **The authorization result is a string.** `IAuthorizationService.AuthorizeAsync` returns text, and `AuthCommand` recognizes an error by the `Error:` prefix. The search uses a typed result for this.
- **The library itself asks for the verification code and password.** In `--auth` mode, WTelegramClient uses the console from inside `TelegramClient`, although the console belongs to `CLI`.

## 7. Changing the architecture

- A change that breaks a rule or introduces a new approach updates this document in the same pull request.
- The pull request description states which rule changed and why.
- This document describes boundaries and decisions, not every class. Details of the behavior belong in the specs, see the map in [SPEC.md](SPEC.md).
