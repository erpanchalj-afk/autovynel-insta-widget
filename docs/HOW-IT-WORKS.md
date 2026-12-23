# How it works

Two small programs and no server.

```mermaid
flowchart LR
  T["Your token<br>encrypted by Windows"] --> W
  W["Autovynel Insta Widget.exe<br>src/Widget.cs (WPF)"] -- "starts it hidden for each refresh,<br>token on standard input" --> R["src/reader.mjs<br>(Node.js)"]
  R -- "GET only" --> I["Instagram API"]
  I --> R
  R -- "one line of JSON" --> W
  W --> C["Card / slim bar"]
  W -. "optional: Instagram's own page,<br>signed in by you" .-> N["Notification panel<br>WebView2 + src/look.js"]
```

## One refresh

1. The widget starts `node src/reader.mjs` without a window and writes the token to its standard input. The token is never on a command line, in a log or in an error.
2. The reader asks Instagram for followers, the newest posts and comments in one request. Saves (and, with an `IG` token, views) are asked once a minute, new followers per day every 15 minutes.
3. It compares the answer with `data/state.json` to find what is new, then prints one line of JSON.
4. The widget draws it and waits as long as the reader says.

| API use of your app | Wait until the next refresh |
|---|---|
| under 8 % | 15 seconds |
| 8 % | 45 seconds |
| 15 % | 2 minutes |
| 30 % | 10 minutes |
| 50 % | 30 minutes |

Other tools on the same Meta app share the limit, so the widget steps back first. Hidden, it refreshes about every 5 minutes; with the PC locked, not at all.

## Numbers

- **Followers.** Instagram's servers sometimes disagree for some minutes. The highest count is shown; a real loss shows after 30 minutes.
- **New followers per day.** Instagram counts a day in US Pacific time and fills it 1 to 2 days late. Until then the widget uses its own count, marked with `~`.
- **Reels.** The last 5 that are on the profile. Trial reels are left out.

## Glass

Windows blurs what is behind the window; the widget paints one thin film on top. The opacity setting (1 to 100 %) is that film. Once a second the widget looks at the brightness of its own place on the screen to choose light or dark letters. That picture stays in memory for a moment and is never saved.

## Slim bar in the taskbar

The bar is a normal window that lies over the taskbar; nothing in Windows is changed. Once a second it reads where the taskbar buttons are (their places, not their names) and takes only free space. Your own place and width stay saved, so it returns to them.

## Notification panel

The API gives no names for likes and followers. If you want them, the panel opens Instagram's own notifications page in Microsoft's WebView2, where you sign in yourself. `src/look.js` hides the bars and buttons and switches clicks off. It sends nothing anywhere, and the widget looks only at the page's address and whether the list is ready. The page loads when the widget starts, when you press the bell and after a crash or a change of network, never on a timer.

## Files the widget makes

Everything is in `data`, next to the program:

| File | Holds |
|---|---|
| `login.bin` | your token, encrypted by Windows (DPAPI): only your user on this PC can open it |
| `settings.json` | place, size, opacity |
| `state.json`, `last.json` | last numbers and notifications |
| `thumbs/` | small reel pictures |
| `web/` | the browser profile of the optional sign-in |
| `error.txt` | the last error |
