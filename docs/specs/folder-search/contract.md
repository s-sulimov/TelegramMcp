# Folder search contract

This document describes what the AI agent sees: the description, parameters, response and errors of the `search_folder_messages` tool. How the search works is described in [Folder search](spec.md).

## The `search_folder_messages` tool

Description (shown to the agent): *Searches messages in explicitly added or pinned chats of a Telegram folder by keywords within a period. Chats included only by folder rules are not searched. Returns links to messages, their text and links contained in them. Media is not returned. Private dialogs and basic groups are not searched and are listed in skippedChats. Chats whose search failed are listed in warnings. complete is true only if every searched chat succeeded and the result was not truncated by the match limit; skipped chats do not affect it. Telegram server search is word-based; all-mode uses local substring checking.*

Annotations: `readOnly = true`, `destructive = false`, `idempotent = false`, `openWorld = true`.

### Input

All parameters are optional in the JSON schema. Whether a parameter is required depends on `cursor`, and this is checked when the tool is called.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `folder` | string | yes (unless `cursor` is set) | — | Telegram folder name (case and surrounding whitespace are ignored). |
| `keywords` | string[] | yes (unless `cursor` is set) | — | 1–10 non-empty words or phrases; surrounding whitespace is removed. |
| `matchMode` | `"any"` \| `"all"` | no | `"any"` | `any`: at least one keyword; `all`: every keyword. Case is ignored. |
| `from` | string | yes (unless `cursor` is set) | — | Start of the period in UTC, inclusive, strictly in the `yyyy-MM-ddTHH:mm:ssZ` format. |
| `to` | string | no | now | End of the period in UTC, inclusive, in the same format. |
| `pageSize` | int | no | `Tools:DefaultPageSize` (20) | 1–100. Applies to every page of the search. |
| `maxTextLength` | int | no | no limit | If set (≥ 1), message text is truncated to this length in UTF-16 units ([Text](spec.md#text)). Applies to every page of the search. |
| `cursor` | string | no | — | Opaque cursor from the previous response. If set, the values of all other parameters are ignored, including `pageSize` and `maxTextLength`. |

Validation covers the limits in the table and `from ≤ to`. All errors found are returned in one `InvalidArguments` message, separated by `; `. The JSON types of the arguments are checked first, even when `cursor` is set. An integer passed as a string is accepted.

### Output (structured JSON, also serialized as text content)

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

### Errors (tool errors with `isError = true` and a short, clear message without stack traces)

| Code | When |
|---|---|
| `NotAuthorized` | The session file does not exist, the session has no authorized user, or Telegram returned 401. The message says to run `TelegramMcp --auth ...` first. |
| `SessionUnavailable` | The session file could not be opened, most likely because another process is using it. The message says to stop other TelegramMcp processes and repeat the search. A warning with the original error is logged. OS error codes are not examined, so that the behavior does not depend on the platform. |
| `FolderNotFound` | There is no folder with this name. The message lists the available folder names. |
| `InvalidArguments` | Validation failed, including a wrong JSON type. The message names the invalid arguments. |
| `CursorExpired` | The cursor is unknown, has expired, has an invalid format or points past the end of the results. The message gives the reason and asks to repeat the search. |
| `TelegramError` | Telegram or the network failed while connecting or reading folders; the search failed in every chat and nothing was found; `ApiId`/`ApiHash` is invalid (the message says so); or an unexpected error occurred. The message contains no sensitive details, and the cause is logged (except for invalid settings). A failure in only some of the chats is not an error ([step 3](spec.md#step-3-search-each-chat-messagessearch-1-requests-per-chat-and-keyword)): the response is returned with `complete = false`. |
| `InternalError` | The search produced an invalid result (a bug in the server code). |

If the client cancels the request or disconnects, the search stops ([process and session rules](../server-runtime/spec.md#process-and-session-rules)). This is logged as `TelegramSearchCanceled` at the `Information` level, not as a failure.

Secrets (`api_id`, `api_hash`, phone number, session contents) must not appear in tool responses or logs.
