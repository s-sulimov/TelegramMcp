# TelegramMcp — спецификация MCP сервера

Спецификация для AI-first реализации MCP сервера для Telegram. Авторизация (`--auth`) уже реализована и в эту спецификацию не входит.

## 1. Цель и границы

Сервер предоставляет **ровно один MCP tool** — `search_folder_messages`. Tool получает название папки Telegram, ключевые слова и период, ищет сообщения в явно добавленных и закреплённых чатах папки и возвращает подходящие: ссылку на сообщение, текст и вложенные ссылки. Чаты, входящие в папку только по динамическим правилам, не обрабатываются. Вложенные изображения, документы и видео не возвращаются и не скачиваются.

Ограничения:

- Минимизировать количество запросов к API Telegram.
- Этап 1: stdio-транспорт. Этап 2 (позже): Web API. Основная логика не должна зависеть от транспорта.
- Только чтение. Сервер ничего не отправляет, не редактирует, не удаляет и не помечает сообщения прочитанными.

## 2. Структура решения и зависимости

```
TelegramMcp.CLI  ──►  TelegramMcp.Tools  ──►  TelegramMcp.TelegramClient
```

Ссылки строго однонаправленные. `CLI` имеет прямую ссылку только на `Tools`; `TelegramClient` доступен из `CLI` транзитивно. Команда `--auth` нужна только `CLI`, поэтому `IAuthorizationService` остаётся в `TelegramClient`, а `CLI` использует его через транзитивную зависимость и регистрирует сам (как сейчас в `Program.cs`). `Tools` содержит только функциональность, востребованную и в `CLI`, и в будущем Web API, поэтому никаких расширений для авторизации в нём нет.

| Проект | Ответственность | Ключевые зависимости |
|---|---|---|
| `TelegramMcp.TelegramClient` | Всё взаимодействие с Telegram (WTelegramClient). Не знает про MCP и транспорт. Возвращает простые DTO. | `WTelegramClient` |
| `TelegramMcp.Tools` (новый) | Описание MCP tool'а, валидация входа, кодирование курсора пагинации, усечение текста, преобразование DTO в ответ MCP. Без состояния, без кода хоста и транспорта (см. 2.3). | `ModelContextProtocol.Core` (только атрибуты/типы контракта), `TelegramMcp.TelegramClient` |
| `TelegramMcp.CLI` | Хост: конфигурация, логирование, команда `--auth`, stdio-транспорт MCP. Без логики поиска (см. 2.3). | `Microsoft.Extensions.Hosting`, `ModelContextProtocol`, `TelegramMcp.Tools` |

Будущий Web API хост — новый проект со ссылкой на `TelegramMcp.Tools` и `ModelContextProtocol.AspNetCore`. Он не должен требовать изменений в `Tools` и `TelegramClient`.

### 2.1 Пространства имён и соглашения

Следовать существующему коду: `Sulimov.TelegramMcp.<Проект>`, file-scoped namespace с `using` после него, XML-документация публичных членов, `net10.0`, nullable включён, `ImplicitUsings` включён. Новые проекты добавить в `src\TelegramMcp.slnx`.

### 2.2 Регистрация (DI только в CLI)

Весь DI реализуется на уровне хоста (`CLI`, позже Web API). `TelegramClient` и `Tools` не знают про `IServiceCollection` и не содержат extension-методов регистрации: это обычные классы с конструкторами, зависимости передаются параметрами.

- `TelegramClient` предоставляет `IAuthorizationService` и `IMessageSearchService` как обычные классы; настройки (`api_id`, `api_hash`, путь к сессии) передаются простым options-объектом/параметрами конструктора. `IMessageSearchService` — `IDisposable` и сам управляет временем жизни клиента Telegram.
- `Tools` предоставляет публичный тип `TelegramTools` (tool) и его зависимости (`ToolsOptions` и т. п.) как обычные классы. Публичные типы `Tools` должны быть пригодны для регистрации хостом без обёрток.
- `CLI` в `Program.cs` сам регистрирует всё: `IMessageSearchService` как singleton, сервисы `Tools`, `IAuthorizationService` (для `--auth`) и MCP сервер — `AddMcpServer().WithStdioServerTransport().WithTools<TelegramTools>()`. Для Web API хост сделает то же самое с HTTP-транспортом.

### 2.3 Архитектурные границы

Разграничение «что» и «как»: `Tools` отвечает за *что* делает сервер (контракт tool'а и логика), хост — за *как* он запускается, конфигурируется и общается с агентом.

| | `Tools` | `CLI` (и будущий Web API) |
|---|---|---|
| Может использовать | `TelegramClient`, `ModelContextProtocol.Core` (только атрибуты/типы контракта tool'а), `Microsoft.Extensions.Logging.Abstractions` (`ILogger`) | `Tools`, `Microsoft.Extensions.Hosting` (DI, конфигурация, логирование), `ModelContextProtocol` (hosting + транспорт), для Web API — `ModelContextProtocol.AspNetCore` |
| Не должен содержать | DI (`IServiceCollection`, extension-методы регистрации), Hosting, транспорты, ASP.NET, консольный ввод-вывод, чтение аргументов командной строки, настройку логирования | Логику поиска, пагинацию, хранилище результатов, валидацию аргументов tool'а, обращения к типам `WTelegram`/`TL` |
| Точка входа | Тип `TelegramTools` | `Program.cs` |

Исключение: команда `--auth` существует только в `CLI` и использует `IAuthorizationService` напрямую (транзитивная зависимость); в `Tools` она не попадает. Правило проверяется ревью.

## 3. Правила работы процесса и сессии

- stdout зарезервирован под протокол MCP. В режиме сервера stderr тоже не используется для логов: **все логи пишутся только в файл**. Файловое логирование настраивается исключительно в `CLI` (провайдер — на выбор реализации, например Serilog с файловым sink; `Tools` и `TelegramClient` используют только `ILogger`). Путь по умолчанию — `logs\telegramMcp-.log` в `AppContext.BaseDirectory` с ежедневной ротацией и ограничением числа файлов; путь и уровень настраиваются (`Logging:File:*`). Режим `--auth` не меняется (интерактивный ввод идёт через консоль).
- `WTelegram.Helpers.Log` в режиме сервера целиком перенаправляется в `ILogger` (без фильтрации по категории `WTelegram` — все уровни попадают в файловый лог в соответствии с общим уровнем логирования). Секреты (`api_id`, `api_hash`, содержимое сессии) в логи попадать не должны; перед реализацией проверить, что подробные логи библиотеки их не содержат, иначе ограничить уровень для категории `WTelegram`.
- Клиент Telegram — **singleton** на время жизни процесса, создаётся лениво при первом вызове tool'а. Использует `telegram.session` из `AppContext.BaseDirectory` (тот же путь, что и у команды авторизации; вынести в общую константу/опцию).
- Один файл сессии должен использоваться только одним процессом одновременно (иначе `AUTH_KEY_DUPLICATED`). Отразить в README.
- Режим сервера никогда не выполняет интерактивную авторизацию: используется только существующая сессия. При её отсутствии или отзыве сервис возвращает результат `NotAuthorized`, который преобразуется в ошибку tool'а (раздел 7).
- Учётные данные (`api_id`, `api_hash`, телефон) берутся из конфигурации с теми же ключами, что и у команды авторизации. Точные ключи проверить в `AuthCommand.cs` и переиспользовать.
- Вызовы Telegram должны учитывать `CancellationToken` MCP-запроса там, где это позволяет WTelegramClient.

## 4. Воркфлоу работы с Telegram

Точные сигнатуры методов сверить с WTelegramClient 4.4.12 (`Messages_GetDialogFilters`, `Messages_Search<T>`); ниже описаны методы API Telegram.

### Шаг 1 — Найти папку: `messages.getDialogFilters` (1 запрос)

- Список папок запрашивается заново при каждом поиске (кэша нет, раздел 6).
- Сопоставление названия: без учёта регистра, с обрезкой пробелов, ordinal. В свежих layer `DialogFilter.title` — это `TextWithEntities`, использовать его `text`. Если несколько папок с одним названием — берётся первая, в лог пишется предупреждение.
- Обрабатываемые типы: `DialogFilter` и `DialogFilterChatlist` (расшаренная папка, только `include_peers`). `DialogFilterDefault` («Все чаты») игнорируется.
- Папка не найдена → ошибка `FolderNotFound` со списком доступных названий, чтобы агент мог повторить вызов.

### Шаг 2 — Развернуть папку в список чатов

Чаты берутся только из `include_peers` и `pinned_peers` и дедуплицируются по типу и ID. Динамические правила папки не применяются: чаты, входящие только по правилам, не ищутся. Дополнительный запрос списка диалогов не выполняется.
- Затем чаты фильтруются по возможности построить публичную ссылку (раздел 5, «Построение ссылки»): остаются только каналы и супергруппы. Личные диалоги и обычные группы пропускаются без дополнительных запросов; каждый такой чат добавляется в `skippedChats` (раздел 7) в виде типа и ID чата. Пропущенные по этому правилу чаты не являются сбоем и не попадают в `warnings`.

### Шаг 3 — Поиск по каждому чату: `messages.search` (1+ запрос на чат и ключевое слово)

Параметры: `peer`, `q`, `filter = InputMessagesFilterEmpty`, `min_date`, `max_date` (Unix-секунды, UTC), `limit = 100`, `offset_id` для постраничной загрузки. Пагинация продолжается, пока страница полная и `offset_id` продвигается; останавливаемся на первой неполной странице или при достижении жёсткого лимита.

Поиск Telegram принимает одну строку запроса, не поддерживает OR и ищет по словам, а не по подстроке. Поэтому:

- **`matchMode = any` (OR):** один поиск на каждую пару (чат, слово). Результаты объединяются и дедуплицируются по `(peerId, messageId)`.
- **`matchMode = all` (AND):** один поиск на чат по одному слову (самому длинному; при равенстве — первому). Остальные слова проверяются локально по тексту (без учёта регистра, как подстрока). Так как серверный поиск пословный, а локальная проверка подстрочная, результаты могут немного отличаться от интерфейса Telegram; это указывается в описании tool'а.
- Telegram индексирует текст сообщения вместе с подписями к медиа.
- Запросы выполняются с ограниченным параллелизмом (по умолчанию 4, настраивается), общим на весь процесс — для всех одновременных поисков (см. раздел 6). `FLOOD_WAIT` до порога повторяет сам WTelegramClient; если ожидание превышает порог, чат пропускается и попадает в `warnings`, остальной результат возвращается.
- Ответ поиска (`Messages_MessagesBase`) содержит `chats` и `users` для вернувшихся сообщений. Из них берутся `username` и id канала для ссылок, поэтому **дополнительные запросы не нужны**.
- Сообщения без текста и без ссылок (только медиа) отбрасываются.
- Защитная проверка периода: сообщения, чья дата всё же оказалась вне `[from, to]`, отбрасываются на клиенте. Теоретически сервер фильтрует по `min_date`/`max_date` сам, но надёжность этих параметров в `messages.search` не подтверждена (см. раздел 11), поэтому проверка стоит дёшево и не требует запросов.

### Шаг 4 — Преобразование в DTO

Для каждого сообщения: текст, вложенные ссылки, ссылка на сообщение (раздел 5). Медиа игнорируется, ничего не скачивается.

### Бюджет запросов (типично)

| Случай | Запросы |
|---|---|
| N явно добавленных чатов, 1 слово, мало совпадений | 1 (папки) + N |
| N явно добавленных чатов, K слов, `any` | 1 + N·K (+ постраничная загрузка) |
| N явно добавленных чатов, K слов, `all` | 1 + N (+ постраничная загрузка) |
| Следующие страницы выдачи агенту | **0** |

Не используются: `messages.exportMessageLink` (запрос на каждое сообщение), `messages.getHistory` для сканирования, `messages.searchGlobal` (нельзя ограничить пользовательской папкой, потребовал бы лишней постраничной загрузки).

## 5. Извлечение данных

### Текст

`Message.message` как есть. Если агент задал `maxTextLength`, текст обрезается (без разрыва суррогатных пар) и выставляется `textTruncated = true`.

### Вложенные ссылки

Собираются в порядке появления, без дубликатов, только абсолютные URL:

1. `MessageEntityUrl` → подстрока `Message.message` по `offset`/`length` (единицы UTF-16, совпадают с индексацией строк .NET).
2. `MessageEntityTextUrl` → `url`.
3. `MessageMediaWebPage` → `webpage.url` (только для настоящего `WebPage`, не `WebPageEmpty`/`WebPagePending`).

Значения из `MessageEntityUrl` без схемы (например, `example.com`) нормализуются до `https://` + значение. Остальные entity (упоминания, хэштеги, команды бота) ссылками не считаются.

### Построение ссылки (без обращений к API)

| Чат | Ссылка |
|---|---|
| Публичный канал/супергруппа (есть `username`) | `https://t.me/{username}/{messageId}` |
| Приватный канал/супергруппа | `https://t.me/c/{channelId}/{messageId}` (`channelId` — это `Channel.id` из TL-объекта, без префикса `-100`) |
| Супергруппа с топиками (форум), сообщение в топике | `https://t.me/{username}/{topicId}/{messageId}` или `https://t.me/c/{channelId}/{topicId}/{messageId}`; id топика из `MessageReplyHeader` (`forum_topic`, `reply_to_top_id` / `reply_to_msg_id`) |
| Личный диалог, обычная группа | **ссылки нет → чат пропускается** (отражается в `skippedChats`) |

Если у канала несколько username, берётся первый активный. Построение ссылки — чистая статическая функция в `TelegramClient` с unit-тестами.

## 6. Кэширование и состояние пагинации

**Кэширования данных Telegram нет.** Каждый новый поиск заново читает список папок (1 запрос); список диалогов для динамических правил не запрашивается.

Единственное состояние — набор результатов одного поиска, нужный для пагинации (следующие страницы выдаются без новых запросов к Telegram). Это не кэш между поисками, а временное хранилище страниц. Поскольку оно хранит результаты взаимодействия с Telegram и нужно, чтобы не повторять запросы, **оно живёт в `TelegramClient`**, а не в `Tools`:

- Хранилище — внутренняя деталь `IMessageSearchService`: потокобезопасный словарь с sliding TTL 15 минут и лимитом 20 наборов.
- Каждый поиск (`SearchInFolderAsync`) создаёт новый набор результатов и возвращает его `SearchId` — непредсказуемый случайный идентификатор (128 бит, например `Guid.NewGuid()` или криптографический random). `GetPageAsync(searchId, offset, pageSize)` находит набор по этому идентификатору, поэтому курсор, выданный агенту (`searchId + offset`), однозначно указывает на «его» поиск; страницы выдаются без обращений к Telegram.
- Параллельные поиски (несколько агентов или несколько вызовов одновременно) независимы: у каждого свой `SearchId` и свой неизменяемый набор результатов, общего изменяемого состояния между ними нет. Словарь потокобезопасен, наборы после создания только читаются, поэтому `GetPageAsync` можно вызывать параллельно. Общий ресурс — один клиент Telegram: ограничение параллелизма запросов (раздел 4, шаг 3) действует **на весь процесс** (общий `SemaphoreSlim`), а не на каждый поиск, чтобы одновременные поиски не умножали нагрузку и не провоцировали `FLOOD_WAIT`.
- Лимит в 20 наборов общий: при большом числе одновременных поисков самые старые наборы вытесняются, и их курсоры возвращают результат `CursorExpired`.
- Для этапа Web API: идентификатор поиска нужно дополнительно привязывать к вызывающей стороне (пользователю/сессии MCP), чтобы чужой курсор не открывал результаты другого агента; в stdio-режиме агент один, привязка не нужна. In-memory хранилище корректно только для одного экземпляра сервера. Оно скрыто за внутренним интерфейсом внутри `TelegramClient`, который позже можно заменить на распределённую реализацию, не затрагивая `Tools`.
- Sliding TTL (15 минут) и размер (20 наборов) фиксированы внутри `FolderSearchCache`.

## 7. Контракт MCP tool'а

### Tool `search_folder_messages`

Описание (видит агент, на английском): *Searches messages in explicitly added or pinned chats of a Telegram folder by keywords within a period. Chats included only by folder rules are not searched. Returns links to messages, their text and links contained in them. Media is not returned. Private dialogs and basic groups are not searched and are listed in skippedChats. Chats whose search failed are listed in warnings. complete is true only if every searched chat succeeded and the result was not truncated by the match limit; skipped chats do not affect it. Telegram server search is word-based; all-mode uses local substring checking.*

#### Вход

| Параметр | Тип | Обязателен | По умолчанию | Описание |
|---|---|---|---|---|
| `folder` | string | да (если не задан `cursor`) | — | Название папки Telegram (без учёта регистра). |
| `keywords` | string[] | да (если не задан `cursor`) | — | 1–10 непустых слов/фраз. |
| `matchMode` | `"any"` \| `"all"` | нет | `"any"` | `any` — хотя бы одно слово; `all` — все слова. |
| `from` | string (ISO 8601) | да (если не задан `cursor`) | — | Начало периода, включительно. Без смещения → UTC. |
| `to` | string (ISO 8601) | нет | сейчас | Конец периода, включительно. |
| `pageSize` | int | нет | 20 | 1–100. |
| `maxTextLength` | int | нет | без ограничения | Если задан (≥ 1), текст сообщения обрезается до этой длины. |
| `cursor` | string | нет | — | Непрозрачный курсор из предыдущего ответа. Если задан, остальные параметры поиска игнорируются, кроме `pageSize` и `maxTextLength`. |

Валидация: `from ≤ to`; неизвестный `matchMode`; пустые ключевые слова отклоняются. Ошибки валидации возвращаются как ошибки tool'а (`isError = true`) с понятным сообщением.

#### Выход (структурированный JSON, также сериализуется как текстовый content)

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

- Сортировка по `date` по убыванию, при равенстве — по `link`.
- `totalFound` — число сообщений в сохранённом наборе результатов (до разбиения на страницы).
- `truncated = true` означает, что достигнут жёсткий лимит `MaxMatches` (по умолчанию 1000) и более старые совпадения не загружены; агенту стоит сузить период.
- `warnings` содержит только сбои поиска: чат, поиск по которому не выполнен или прерван из-за ошибки Telegram/сети.
- `skippedChats` — чаты папки, исключённые правилами поиска без обращения к Telegram (личные диалоги и обычные группы, для которых нельзя построить ссылку на сообщение). Каждый элемент — тип и ID чата (например, `InputPeerChat 123`); названия чатов пока не возвращаются. Пустой массив, если таких чатов нет.
- `complete = true`, только если поиск по всем чатам, входящим в область поиска, завершён без сбоев и результаты не ограничены `MaxMatches`. Иначе `complete = false`: если есть `warnings` или достигнут `MaxMatches`. Поэтому `truncated = true` всегда означает `complete = false`; `complete = false` не обязательно означает `truncated = true`. Чаты из `skippedChats` не входят в область поиска и не влияют на `complete`.
- `complete`, `warnings` и `skippedChats` сохраняются вместе с набором результатов и возвращаются на каждой странице.
- На последней странице `nextCursor` отсутствует. Курсор — `searchId:offset`; результат `CursorExpired` из `TelegramClient` → ошибка `CursorExpired` с просьбой повторить поиск.

#### Ошибки (ошибки tool'а, `isError = true`, короткий понятный текст, без стек-трейсов)

| Код | Когда |
|---|---|
| `NotAuthorized` | Нет валидной сессии. Сообщение: сначала выполните `TelegramMcp --auth ...`. |
| `FolderNotFound` | Содержит список доступных названий папок. |
| `InvalidArguments` | Ошибка валидации. |
| `CursorExpired` | Неизвестный/истёкший курсор. |
| `TelegramError` | Сбой Telegram/сети, который не позволяет сформировать осмысленный результат (очищенное сообщение). Сбой отдельного чата не завершает весь вызов ошибкой: чат пропускается, в `warnings` добавляется причина, а ответ возвращается с `complete = false`. |

Секреты (`api_id`, `api_hash`, телефон, содержимое сессии) не должны попадать ни в ответы tool'а, ни в логи.

## 8. Интерфейсы (ориентир)

`TelegramClient`:

```csharp
public interface IMessageSearchService
{
    // New search: loads all matches from Telegram, stores the result set and returns the first page.
    Task<FolderSearchResult> SearchInFolderAsync(FolderSearchRequest request, CancellationToken ct);

    // Next pages of an existing search, identified by SearchId; no Telegram requests.
    // Returns CursorExpired if the id is unknown or expired.
    Task<FolderSearchResult> GetPageAsync(string searchId, int offset, int pageSize, CancellationToken ct);
}

public sealed record FolderSearchRequest(
    string FolderTitle, IReadOnlyList<string> Keywords, MatchMode MatchMode,
    DateTimeOffset From, DateTimeOffset To, int PageSize, int MaxMatches);

public sealed record FolderSearchPage(
    string SearchId, int TotalFound, int Offset, IReadOnlyList<FoundMessage> Messages,
    IReadOnlyList<string> Warnings, IReadOnlyList<string> SkippedChats, bool Truncated, bool Complete);

public sealed record FoundMessage(
    string Link, string ChatTitle, DateTimeOffset Date, string Text, IReadOnlyList<string> Links);
```

Ожидаемые ошибки поиска и пагинации возвращаются в `FolderSearchResult`: статус, страница при успехе и данные ошибки (например, `AvailableFolders`). Внутренние компоненты (за интерфейсами там, где есть ввод-вывод Telegram, чтобы можно было мокать): провайдер папок, резолвер «папка → чаты», поисковик сообщений, хранилище наборов результатов, `MessageLinkHelper` (чистый).

`Tools`: класс `TelegramTools` с `[McpServerToolType]` и единственным методом `[McpServerTool(Name = "search_folder_messages")]`; валидация аргументов, формирование и разбор `cursor` (`searchId:offset`), усечение текста по `maxTextLength`, маппинг результатов и ошибок внешних библиотек в ответ MCP; `ToolsOptions` (`MaxMatches`, размер страницы по умолчанию). Состояния и обращений к Telegram в `Tools` нет.

## 9. План тестирования

- Unit-тесты на MSTest. Тестовые проекты называются по имени тестируемого проекта с суффиксом `.Tests`: `TelegramMcp.TelegramClient.Tests`, `TelegramMcp.Tools.Tests` (при необходимости `TelegramMcp.CLI.Tests`); каждый проект тестирует только свой проект. Проекты используют `MSTest.Sdk` и работают в режиме Microsoft.Testing.Platform, в котором тесты собираются в исполняемый файл (`OutputType` = `Exe`). Запуск — `dotnet test` или прямой запуск собранного exe.
  - `TelegramMcp.TelegramClient.Tests`:
    - `MessageLinkHelper`: публичные/приватные/форумные ссылки, случаи без ссылки, entity Url / TextUrl / WebPage, UTF-16 смещения с эмодзи, дедупликация и нормализация.
    - Разворачивание папок: явные и с флагами, исключения.
    - Объединение `any`/`all`, локальная AND-фильтрация, дедупликация.
    - Страницы результатов и истечение `SearchId`; `Complete` при сбое отдельного чата и при достижении `MaxMatches`; пропущенные по правилам чаты попадают в `SkippedChats` и не влияют на `Complete`.
  - `TelegramMcp.Tools.Tests`:
    - Цикл курсора и усечение текста.
    - Валидация аргументов и маппинг ошибок.
- Ввод-вывод Telegram подменяется через интерфейсы; реальной сети в тестах нет.
- Ручной smoke-тест (описать в README) через MCP-клиент на реальном аккаунте.

## 10. План реализации

1. Создать `TelegramMcp.Tools` и тестовые проекты `TelegramMcp.TelegramClient.Tests` и `TelegramMcp.Tools.Tests`; настроить ссылки `CLI → Tools → TelegramClient`; обновить `src\TelegramMcp.slnx`.
2. `TelegramClient`: DTO, простой options-объект, неинтерактивная конфигурация клиента внутри `IMessageSearchService`, построитель и экстрактор ссылок с тестами.
3. `TelegramClient`: провайдер папок, разворачивание папок, поисковик, хранилище наборов результатов, `IMessageSearchService` (`SearchInFolderAsync`, `GetPageAsync`).
4. `Tools`: класс tool'а, валидация, кодирование курсора, усечение текста, маппинг ошибок.
5. `CLI`: подключение режима сервера (stdio, файловое логирование без вывода в stderr, полное перенаправление лога `WTelegram` в `ILogger`); заменить заглушку «not implemented».
6. README: запуск в режиме сервера, пример конфигурации MCP-клиента, замечание про один процесс на сессию.

## 11. Что проверить при реализации

- Точный тип `DialogFilter.title` и сигнатура `Messages_Search` (generic) в WTelegramClient 4.4.12.
- Надёжность `min_date`/`max_date` в `messages.search` (клиентская перепроверка остаётся как страховка).
- Получение id топика для ссылок в текущем layer TL.
- Достаточно ли `ModelContextProtocol.Core` для `Tools` (атрибуты `McpServerTool*`) без подтягивания hosting; если нет — искать способ сохранить границы из 2.3.
