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

- **Followers.** After a change Instagram's servers sometimes disagree for a while. A higher count shows at once. A lower one shows when 4 of the last 5 answers are lower, about a minute. A count that comes back within 30 minutes is not reported as a new follower.
- **New followers per day.** Instagram counts a day in US Pacific time and fills it 1 to 2 days late. Until then the widget uses its own count, marked with `~`.
- **Reels.** The last 5 that are on the profile. Trial reels are left out.

## Glass

Windows blurs what is behind the window; the widget paints one thin film on top. The opacity setting (1 to 100 %) is that film. Once a second the widget looks at the brightness of its own place on the screen to choose light or dark letters. That picture stays in memory for a moment and is never saved.

## Slim bar in a title bar

The bar is a normal window that lies over the title bar; other windows are not moved or changed. When another program comes to the front, and about once a second, it looks for free space there:

1. It asks Windows which points of the title bar are empty (the `WM_NCHITTEST` question every window answers).
2. Office and others do not tell everything that way, so except for browsers it also reads the places of the buttons and boxes in that strip through UI Automation. Places only, no text.
3. It takes the free space nearest to where you dropped it, and gets narrower if needed. The minimise, maximise and close buttons are always left free.

No free space: it hides until there is some. A program that tells nothing or answers too slowly: it stays where you put it. **Auto position** off: it always stays there.

With the pin off, the bar slides out at the screen edge 3 seconds after the mouse has left it.

## Slim bar in the taskbar

The bar is a normal window that lies over the taskbar; nothing in Windows is changed. Once a second it reads where the taskbar buttons are (their places, not their names) and takes only free space. Your own place and width stay saved, so it returns to them.

## Notification panel

The API gives no names for likes and followers. If you want them, the panel opens Instagram's own notifications page in Microsoft's WebView2, where you sign in yourself. `src/look.js` hides the bars and buttons and switches clicks off. It sends nothing anywhere, and the widget looks only at the page's address and whether the list is ready. The page loads when the widget starts, when you press the bell, after a crash or a change of network, and when something new arrives while the panel is open: at most every 20 seconds, only while the PC is in use, and not for 10 minutes after Instagram has refused. Never on a timer.

## Files the widget makes

Everything is in `data`, next to the program:

| File | Holds |
|---|---|
| `login.bin` | your token, encrypted by Windows (DPAPI): only your user on this PC can open it |
| `settings.json` | place, size, opacity, pin |
| `state.json`, `last.json` | last numbers and notifications |
| `thumbs/` | small reel pictures |
| `web/` | the browser profile of the optional sign-in |
| `error.txt` | the last error |
