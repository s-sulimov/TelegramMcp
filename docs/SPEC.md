# TelegramMcp: MCP server specification

This document is the map of the specification: the purpose of the server, the constraints that apply to every feature, and the list of specs. The specs describe how the server currently works. Find the spec you need in the table and read only what the task needs.

## Purpose

The server provides **exactly one MCP tool**, `search_folder_messages`, which searches for messages in the chats of a Telegram folder.

## Constraints

- Keep the number of Telegram API requests to a minimum.
- The transport is stdio. The core logic does not depend on the transport.
- Read-only. The server never sends, edits or deletes messages, and never marks them as read.

## Specs

Every feature has its own folder in `docs/specs`. The main document in the folder is spec.md. If one document is not enough, others are added next to it.

| Spec | What it describes |
|---|---|
| [Folder search](specs/folder-search/spec.md) | How the search works: finding the folder and its chats, Telegram requests, keyword matching, text and links, stored results |
| [Folder search contract](specs/folder-search/contract.md) | What the agent sees in the `search_folder_messages` tool: description, parameters, response, cursor and error codes |
| [Server runtime](specs/server-runtime/spec.md) | The server process: logs, the Telegram session, configuration settings, cancellation and shutdown |
| [Authorization](specs/authorization/spec.md) | The `--auth` mode: options, validation, signing in, messages and exit codes |

The projects, their boundaries, the architecture rules and the tests are described in [ARCHITECTURE.md](ARCHITECTURE.md).
