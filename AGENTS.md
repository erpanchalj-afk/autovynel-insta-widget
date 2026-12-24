# For AI agents

**What it is:** Autovynel Insta Widget, a read-only Windows desktop widget that shows the owner's own Instagram numbers (followers, new followers per day, last 5 reels, notifications). C# / WPF on .NET Framework 4 plus one Node.js script. No server, no packages to install, no build system.

## Map

| Path | What it does |
|---|---|
| `src/Widget.cs` | The whole program, one file |
| `src/reader.mjs` | One run = one refresh: token on standard input, GET requests to Instagram, one JSON line on standard output |
| `src/look.js` | Runs inside Instagram's own notifications page: hides bars and buttons, switches clicks off |
| `src/build.ps1` | Compiles `Autovynel Insta Widget.exe`, puts the pictures into it, copies `node.exe` next to it |
| `assets/` | `card.png` (668 x 460 units at 2x, transparent where the glass is) and `widget.ico` |
| `web/` | Microsoft's two WebView2 files |
| `data/` | Made at run time, private, never commit or read out |

Classes in `src/Widget.cs`: `App` (start, refresh, settings, tray icon), `Card` (big card), `Bar` (slim bar), `Shelf` (free space in the taskbar), `Head` (free space in the title bar of the program in front), `Glass` and `Win` (blur and other Windows calls), `Eye` and `Ui.Tone` (light or dark letters), `Options` (settings panel), `NotesView` (notification list), `Names` (Instagram's page in WebView2), `LoginWindow` (token).

More: [docs/HOW-IT-WORKS.md](docs/HOW-IT-WORKS.md).

## Build and check

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

The compiler is `csc.exe` from .NET Framework 4: **C# 5 only** (no `$""`, `?.`, `nameof`, no `await` in `catch`). There is no test suite: after a change try the card, the slim bar at the top and the bar in the taskbar.

Without an Instagram account: set `AVW_TEST_API=http://127.0.0.1:<port>` and answer the API calls from a small local server. Only a `127.0.0.1` address is accepted.

Reader output: `error` (empty, or `token`, `permission`, `account`, `choose`, `limit`, `blocked`, `offline`), `wait` (seconds), `usage` (%), `user`, `followers`, `gain`, `daily[] {day, v, net}`, `reels[] {id, title, views, comments, likes, saves, reposts}`, `notes[] {kind, id, media, text, who, reply, n, ts}`.

## Rules every change keeps

1. Read only. GET requests only (renewing the owner's own `IG` token is one too); nothing is posted, liked, followed, answered or sent.
2. The token never goes on a command line, into a log, an error, an issue or a commit. It is kept only in `data/login.bin`, encrypted.
3. No data is collected from the signed-in Instagram page, and it is never loaded on a timer: only at start, on a press, for repair, or for a real new event while the panel is open (limits in `Names.Auto`).
4. Keep the slow-down when API use rises (end of `src/reader.mjs`).
5. No analytics, no other servers, no autostart.
6. The bar never moves other windows, never covers their buttons while Auto position is on, and never has a taskbar button.
7. The name is `App.Name`, a constant. Do not turn it into a setting. See [NOTICE.md](NOTICE.md) before publishing a changed version.
8. Texts are short and in plain English.
