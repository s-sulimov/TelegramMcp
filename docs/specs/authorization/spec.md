# Authorization

The `--auth` mode signs the user in to Telegram once and saves the session that the server then uses. The user runs it in a console. It does not start the MCP server.

How the server uses the session is described in [Server runtime](../server-runtime/spec.md#process-and-session-rules). The steps for the user are in the [user guide](../../../src/TelegramMcp.CLI/USER_GUIDE.md#3-sign-in-to-telegram).

## Starting

The mode is selected by the `--auth` flag. The flag takes no value, its case is ignored, and it can be in any position.

| Option | Configuration key | Environment variable | Meaning |
|---|---|---|---|
| `--api-id` | `Telegram:ApiId` | `Telegram__ApiId` | Telegram application ID |
| `--api-hash` | `Telegram:ApiHash` | `Telegram__ApiHash` | Telegram application hash |
| `--phone` | `Telegram:Phone` | `Telegram__Phone` | Account phone number in international format |

Each value is looked up separately, so the values can come from different sources. Command-line options take priority, followed by environment variables and then `appsettings.json`. Surrounding whitespace is removed from all the values.

## Validation

The values are checked before connecting to Telegram:

1. `ApiId` must be a positive number, and `ApiHash` and `Phone` must not be empty. The usage text and all the errors found are printed together, and the exit code is 2.
2. `ApiHash` must be 32 hexadecimal characters. This is checked only after the first step succeeds. The error is reported without the usage text, and the exit code is 1.

The format of the phone number is not checked: Telegram rejects a wrong number itself.

## Signing in

WTelegramClient performs the sign-in and asks for the verification code and, if two-step verification is enabled, the password in the console. The session is saved to the same `telegram.session` file that the server uses, and the file is released when the command finishes.

There are no retries of our own. Any failure, whether reported by Telegram, the network, the library or the file system, ends the command.

## Result

| Outcome | Message | Exit code |
|---|---|---|
| Signed in | `Authorized as <user>.` | 0 |
| The sign-in failed, or `ApiHash` has a wrong format | `Error: <reason>` | 1 |
| A value is missing, or `ApiId` is not a positive number | The usage text and one message for each invalid value | 2 |

- `<user>` is the username with `@`, or the first and last name if the account has no username.
- `<reason>` is the text of the original error, for example `PHONE_NUMBER_INVALID`. Unlike in tool responses, it is not hidden: only the user who runs the command sees it.
- The logs and the messages are written to stderr, not to the log file. Only warnings and errors of WTelegramClient are shown.
- The program itself writes nothing to stdout. The prompts of WTelegramClient do go there.

## Library behavior

WTelegramClient 4.4.12, not our code, determines the following behavior, so an update of the library can change it.

- If the session already belongs to the account with the given phone number, the command succeeds without asking for a code.
- If the session belongs to another account, the library ends that session in Telegram and signs in to the new account.
- A wrong verification code or password can be entered up to 3 times. After that, the command fails.
- The password is visible while it is typed.
- A phone number without a Telegram account cannot be registered: the command fails.
- The session file is encrypted with `ApiHash`. If it was created with a different hash, the command fails, and the message suggests using the correct hash or deleting the file.
- The session file is created before the sign-in, so it can remain after a failed attempt. It then has no authorized user, and the server returns `NotAuthorized`.
- If another process, such as a running server, holds the session file open, the command fails.
