# Folder search

The `search_folder_messages` tool takes a Telegram folder name, keywords and a period. It searches the chats that were explicitly added to the folder or pinned in it, and returns a link to each matching message, its text and the links it contains. Chats that belong to the folder only because of its dynamic rules are not searched. Images, documents and videos are neither returned nor downloaded.

This document describes how the search works. The parameters, the response and the errors of the tool are described in [Folder search contract](contract.md), and the Telegram session, logs and configuration settings in [Server runtime](../server-runtime/spec.md).

## Working with Telegram

This section refers to Telegram API methods. The server calls them through WTelegramClient 4.4.12.

### Step 1. Find the folder: `messages.getDialogFilters` (1 request)

- The folder list is requested again for every search (there is no cache, see [Caching and pagination state](#caching-and-pagination-state)).
- Folder names are compared using ordinal rules, ignoring case and surrounding whitespace. The name comes from `Title.text`. If several folders have the same name, the first one is used and a warning is logged.
- Both regular (`DialogFilter`) and shared (`DialogFilterChatlist`) folders are supported. `DialogFilterDefault` ("All chats") has no name, so it cannot be found.
- If the folder is not found, the tool returns `FolderNotFound` with the available folder names (folders without a name are left out), so the agent can try again.

### Step 2. Get the chats from the folder

- Chats are taken only from `include_peers` and `pinned_peers`, with duplicates removed by type and ID. The folder's dynamic rules are not applied, so chats included only by those rules are not searched. The dialog list is not requested.
- Only channels and supergroups are kept, because message links can be built only for them ([Building message links](#building-message-links-no-api-requests)). Private dialogs and basic groups are skipped without any extra requests, and the type and ID of each one are added to `skippedChats` ([output](contract.md#output-structured-json-also-serialized-as-text-content)). Skipping these chats is not a failure, so they do not appear in `warnings`.

### Step 3. Search each chat: `messages.search` (1+ requests per chat and keyword)

Parameters: `peer`, `q`, `min_date` and `max_date` (UTC, with the period extended by 1 second on each side so that messages at its edges are not lost), `limit = 100`, and `offset_id` for loading further pages. No message type filter is set. Pages are loaded as long as each one is full and `offset_id` keeps moving. Loading stops at the first incomplete page, at a page with a message older than `from`, or once one keyword has more than `MaxMatches` messages in a chat.

Telegram search takes a single query string, does not support OR, and matches words rather than substrings. Therefore:

- **`matchMode = any` (OR):** one search per chat and keyword. The results are combined, and duplicates are removed by `(peerId, messageId)`.
- **`matchMode = all` (AND):** one search per chat, using a single keyword (the longest one, or the first of the longest if there are several). The other keywords are checked locally in the message text, as case-insensitive substrings. Because Telegram matches words and the local check matches substrings, the results may differ slightly from what the Telegram app shows. The tool description mentions this.
- Telegram indexes message text, including media captions.
- Chats are searched in parallel, up to the process-wide `Telegram:MaxParallelSearches` limit (see [Caching and pagination state](#caching-and-pagination-state)). Keywords and pages within one chat are requested one after another. WTelegramClient itself retries after a `FLOOD_WAIT` up to its threshold; a longer wait counts as a chat failure.
- If a chat fails because of a Telegram or network error, the remaining keywords are not searched in it, and the reason is added to `warnings` and the log. Messages found in that chat before the failure are still returned, as are the results from other chats. A 401 error stops the whole search with `NotAuthorized`.
- The search response includes `chats` and `users` for the returned messages. The `username` and channel ID needed for links come from there, so **no extra requests are needed**.
- Messages with neither text nor links (media only) are dropped.
- Messages outside `[from, to]` (inclusive) are dropped by the server itself. This is needed because the requested period is one second wider on each side, and because the server does not rely on the accuracy of `min_date`/`max_date` in `messages.search`.

### Step 4. Build the result

Each message is converted to its text, the links it contains and a link to the message itself ([Extracting data](#extracting-data)). Media is ignored and nothing is downloaded.

### Typical number of requests

| Case | Requests |
|---|---|
| N explicitly added chats, 1 keyword, few matches | 1 (folders) + N |
| N explicitly added chats, K keywords, `any` | 1 + N·K (+ further pages) |
| N explicitly added chats, K keywords, `all` | 1 + N (+ further pages) |
| Next result pages for the agent | **0** |

The server does not use `messages.exportMessageLink` (one request per message), `messages.getHistory` for scanning, or `messages.searchGlobal` (it cannot be limited to a user's folder and would require loading extra pages).

## Extracting data

### Text

`Message.message` is returned as is. If the agent sets `maxTextLength`, longer text loses the whitespace at its start and is then cut at the nearest whitespace at or before that length. If there is none, it is cut at exactly that length, but never in the middle of a surrogate pair. Truncated text has `textTruncated = true`.

### Links in messages

Only absolute `http`/`https` URLs are collected, without duplicates. The link from the web page preview comes first, followed by links from the text in entity order:

1. `MessageMediaWebPage` → `webpage.url` (only for an actual `WebPage`, not `WebPageEmpty`/`WebPagePending`).
2. `MessageEntityUrl` → the part of `Message.message` given by `offset`/`length` (in UTF-16 units).
3. `MessageEntityTextUrl` → `url`.

`https://` is added to values without a scheme, such as `example.com`. Other entities (mentions, hashtags, bot commands) are not treated as links.

### Building message links (no API requests)

| Chat | Link |
|---|---|
| Public channel/supergroup (has a `username`) | `https://t.me/{username}/{messageId}` |
| Private channel/supergroup | `https://t.me/c/{channelId}/{messageId}` (`channelId` is the channel ID from the Telegram API, without the `-100` prefix) |
| Supergroup with topics (forum), message in a topic | `https://t.me/{username}/{topicId}/{messageId}` or `https://t.me/c/{channelId}/{topicId}/{messageId}`; the topic ID comes from `MessageReplyHeader` (`forum_topic`, `reply_to_top_id` / `reply_to_msg_id`) |
| Private dialog, basic group | **no link, so the chat is skipped** (and listed in `skippedChats`) |

If a channel has several usernames, the first active one is used.

## Caching and pagination state

**Telegram data is not cached.** Every new search reads the folder list again (1 request). The dialog list needed for dynamic rules is not requested.

The only state is the result set of each search, which is kept for pagination so that further pages need no new Telegram requests. It is temporary page storage and is never reused by other searches:

- A result set is kept in memory for 15 minutes after its last use, and at most 20 result sets are kept. Neither value can be changed in the settings.
- Each search creates a new result set with its own search ID, which is random and cannot be guessed. `pageSize` and `maxTextLength` are stored with the messages and apply to every page. The cursor given to the agent contains this ID and the offset, so it always points to its own search. Pages are returned without contacting Telegram.
- Parallel searches, whether from several agents or several simultaneous calls, are independent: each has its own search ID and its own result set, which does not change after it is created. Pages can also be requested in parallel. What the searches do share is the single Telegram client. For this reason, the parallelism limit ([step 3](#step-3-search-each-chat-messagessearch-1-requests-per-chat-and-keyword)) applies to **the whole process** rather than to each search, so that simultaneous searches do not multiply the load and trigger `FLOOD_WAIT`.
- The limit of 20 result sets is shared by all searches. When it is reached, the least recently used sets are removed, and their cursors return `CursorExpired`.
