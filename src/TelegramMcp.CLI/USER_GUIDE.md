# TelegramMcp user guide

TelegramMcp lets an AI assistant search messages in your Telegram folders. You ask a question in plain language, and the assistant finds matching messages and gives you links to them.

For example:

> Find posts about .NET 10 or C# 14 in my "Dev news" folder for the last two weeks and summarize them.

It works with any AI application that can run local MCP servers, such as the ChatGPT desktop app or Claude Desktop. MCP is a standard way to connect tools to AI assistants.

Project page: <https://github.com/s-sulimov/TelegramMcp>

## What it can do

- Search the chats and channels in one Telegram folder by 1 to 10 words or phrases.
- Find messages that contain **any** of the words or **all** of them.
- Limit the search to a period.
- Return the text of each message, its date, the chat name, the links in the message and a link that opens it in Telegram.

It only reads messages. It cannot send, edit or delete anything, and it does not mark messages as read.

## Before you start

You need:

- Linux or Windows with the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed.
- A Telegram account.
- A Telegram folder with the chats and channels you want to search. Add them to the folder one by one (see [Limitations](#limitations)).

## Setup

### 1. Put the program in a folder

Put the program and `appsettings.json` in a folder of their own inside your user profile. The program file is called `TelegramMcp` on Linux and `TelegramMcp.exe` on Windows. The program keeps your Telegram sign-in in this folder, so other users of the computer must not be able to open it.

**Linux:** use `~/.local/share/TelegramMcp`. Create the folder and close it to other users:

```bash
mkdir -p ~/.local/share/TelegramMcp
chmod 700 ~/.local/share/TelegramMcp
```

After you copy the files there, allow the program to run:

```bash
chmod +x ~/.local/share/TelegramMcp/TelegramMcp
```

Avoid shared folders such as `/opt` and `/usr/local`: the program normally cannot save files there.

**Windows:** use `%LOCALAPPDATA%\TelegramMcp`, which other users normally cannot open. To open the parent folder, paste `%LOCALAPPDATA%` into the address bar of File Explorer. Avoid folders such as `C:\Tools`, which other users can read and change, and `Program Files`, where the program cannot save files.

### 2. Get your Telegram API ID and hash

Telegram requires every application to have its own ID and hash. Sign in at <https://my.telegram.org>, open **API development tools** and create an application. Copy the **api_id** and **api_hash** values. Telegram has a [detailed guide](https://core.telegram.org/api/obtaining_api_id).

Keep these values secret.

### 3. Sign in to Telegram

Open a terminal (PowerShell on Windows) in the program folder and run the command with your own values.

Linux:

```bash
./TelegramMcp --auth --api-id 1234567 --api-hash 0123456789abcdef0123456789abcdef --phone +12025550156
```

Windows:

```powershell
.\TelegramMcp.exe --auth --api-id 1234567 --api-hash 0123456789abcdef0123456789abcdef --phone +12025550156
```

| Option | Meaning |
|---|---|
| `--auth` | Sign in to Telegram and exit. |
| `--api-id` | Your api_id. |
| `--api-hash` | Your api_hash (32 characters). |
| `--phone` | Your phone number in international format, starting with `+`. |

> **On Linux, avoid passing these values on the command line** if other people use the computer: they can see the values while the command runs, and the shell usually saves the command in its history. Instead, fill in `ApiId`, `ApiHash` and `Phone` in `appsettings.json` next to the program and run `./TelegramMcp --auth` without the other options.

Telegram sends you a code. Type it in when asked. If you use two-step verification, enter that password too. When you see `Authorized as ...`, you are signed in.

You only need to do this once. Your sign-in is saved in the `telegram.session` file next to the program.

> **Keep `telegram.session` private.** Anyone who has this file can access your Telegram account.

### 4. Connect your AI application

Install TelegramMcp by following your AI application's instructions for adding a local (stdio) MCP server. When asked, enter:

- **Command:** the full path to the program, for example `/home/<your name>/.local/share/TelegramMcp/TelegramMcp` on Linux or `C:\Users\<your name>\AppData\Local\TelegramMcp\TelegramMcp.exe` on Windows.
- **Environment variables:** `Telegram__ApiId` with your api_id and `Telegram__ApiHash` with your api_hash. Each name has two underscores in the middle. You do not need these variables if you saved both values in `appsettings.json` next to the program.

You do not need to start TelegramMcp yourself: the AI application does it. If you run it without `--auth`, it shows nothing and waits for an AI application to connect.

If you saved your api_id and api_hash in `appsettings.json`, do not share this file.

## How to ask

Tell the assistant the folder name, what to look for and the period:

- *Search my "Travel" folder in Telegram for "Italy" and "train" since December 1. Both words must be present.*
- *What did the channels in my "News" folder in Telegram write about electric cars last week? Include links.*
- *Show more results.*

Upper and lower case do not matter, either in folder names or in search words.

## Limitations

**Which chats are searched**

- **Private chats with people and bots are skipped.** Regular small groups are skipped too. This is because Telegram has no links to messages in them. Channels and large groups (Telegram calls them supergroups) are searched, both public and private.
- **Only chats you added to the folder yourself or pinned in it are searched.** Chats that appear in it automatically, through options such as "Channels" or "Groups" in the folder settings, are not.
- You can search one folder at a time. The built-in "All chats" folder is not supported.

**What can be found**

- Telegram searches for whole words, so part of a word may find nothing.
- Pictures, videos and files are not returned, but their captions can be found.
- One search returns up to 1000 of the newest matching messages. If there are more, use a shorter period.
- Links to messages in private channels and groups open only for their members.
- Dates and times are in UTC, so messages sent around midnight may appear under a different day.

**Using the program**

- You can ask for more results for 15 minutes after you last used a search. After that, or after a restart, search again.
- Only one copy of TelegramMcp can use your sign-in at a time. If you want to use it in two AI applications at once, make a separate folder for each one and sign in there separately.
- Telegram may limit frequent searches. In that case, some chats may be missing from the results.

## Privacy

TelegramMcp runs on your computer and connects directly to Telegram. However, the messages it finds are passed to your AI application, which may send them to its AI provider. Do not search folders whose messages you do not want to share.

## Troubleshooting

| Message or problem | What to do |
|---|---|
| `NotAuthorized` | You are not signed in, or your sign-in has ended. Close the AI application and repeat [step 3](#3-sign-in-to-telegram). |
| `SessionUnavailable` | Another copy of TelegramMcp is probably running. Close other AI applications that use it and try again. |
| `FolderNotFound` | Check the folder name. The message lists the folders you have. |
| `CursorExpired` | The saved results are no longer available. Search again. |
| `TelegramError` | Check your internet connection, api_id and api_hash, then try again later. |
| Some chats are missing | See [Limitations](#limitations). You can also ask the assistant which chats were skipped or failed. |
| The program does not start | Check that the .NET 10 Runtime is installed and that the path in the settings is correct. |

The `logs` folder next to the program has more details.

## Updating, switching accounts and removing

Close the AI application first.

- **Update:** replace the program file with the new version. On Linux, run the `chmod +x` command from [step 1](#1-put-the-program-in-a-folder) again. Keep `telegram.session` to stay signed in.
- **Switch accounts:** delete `telegram.session` and repeat [step 3](#3-sign-in-to-telegram).
- **Remove:** in Telegram, open **Settings → Devices** and end the session named after the application you created in step 2. Then delete the program folder and remove TelegramMcp from the settings of your AI application.
