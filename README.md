<p align="center"><img src="docs/images/hero.png" alt="Autovynel Insta Widget: a frosted glass card on the Windows desktop with followers, new followers per day and the numbers of the last reel" width="860"></p>

<h1 align="center">Autovynel Insta Widget</h1>

<p align="center">Your own live Instagram numbers on the Windows desktop, in the title bar or inside the taskbar.<br>Free, open source, no server, no tracking.</p>

<p align="center">
  <a href="#start-in-3-steps">Start</a> ·
  <a href="docs/GET-A-TOKEN.md">Get a token</a> ·
  <a href="docs/HOW-IT-WORKS.md">How it works</a> ·
  <a href="PRIVACY.md">Privacy</a> ·
  <a href="AGENTS.md">For AI agents</a>
</p>

*All pictures show sample numbers.*

## What it shows

- **Followers**, new followers today, and a bar for each of the last 7 days
- **Your last 5 reels**, trial reels left out: views, likes, comments, reposts, saves. Swipe or turn the mouse wheel
- **Notifications**: new comments with your reply below, likes, reposts and followers, newest first. Look only: nothing can be clicked by mistake

## Card or slim bar

| Slim bar, made wider step by step | Slim bar inside the taskbar |
|---|---|
| <img src="docs/images/bar-widths.png" alt="The slim bar at five widths, showing more details as it gets wider"> | <img src="docs/images/taskbar.png" alt="The slim bar sitting inside the Windows taskbar"> |

<img src="docs/images/title-bar.png" alt="Drawing of a program window: the slim bar sits in the free space between the file name and the search box">

- At the top it finds free space in the title bar of the program in front, so it does not cover search boxes, tabs or buttons. Change programs and it moves along
- Drop it on the side you like: it stays on that side and gets narrower if it must. If there is no room at all, it hides until there is
- **Pin on:** the bar stays. **Pin off:** it slides away after 3 seconds, like a dock. Move the mouse to the screen edge where it was and it comes back
- Want it to stay exactly where you put it? Right click on the bar and switch **Auto position** off
- Drag the bar to the bottom of the screen and it snaps into the taskbar. Drag it up and it goes back to the top
- Drag its ends to make it wider: more details appear. It stops when everything is visible
- In the taskbar it takes only free space. Open more programs and it shrinks; close them and it returns to your place and width
- Height (up to the taskbar's height) and place (top, middle, bottom edge) are in its settings: right click on the bar

## Frosted glass, as clear as you like

<img src="docs/images/opacity.png" alt="The card at 5, 40 and 100 percent glass opacity">

The real background shines through. Set the glass from 1 to 100 %. The letters turn light or dark by themselves, so they stay readable.

## Notifications

<img src="docs/images/notifications.png" alt="The notification list with comments, replies, likes and new followers" width="560">

Instagram's API gives only the *number* of likes and new followers. For names and pictures, sign in once on Instagram's own page inside the panel. The widget does not read that page or your password. This part is optional.

While the panel is open it refreshes by itself when something new arrives.

## Start in 3 steps

You need 64-bit Windows 10 or 11 and an Instagram **Business** or **Creator** account (free to switch in the Instagram app).

1. Download `Autovynel-Insta-Widget.zip` from **Releases** and extract the whole folder.
2. Open `Autovynel Insta Widget.exe`. Windows may warn you, because the program is not signed: *More info > Run anyway*. If you prefer, [build it yourself](#build-it-yourself) from this source.
3. Paste your Instagram token and press **Save**. [How to get a token](docs/GET-A-TOKEN.md)

To close it: right click its icon near the clock, then **Exit**. To remove it: exit, then delete the folder. Nothing is installed.

## Build it yourself

You need [Node.js](https://nodejs.org) 20 or newer. The C# compiler is already part of Windows. In PowerShell, in this folder:

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

## Safe by design

- **Read only.** It never posts, likes, follows, answers or sends messages
- **Official Instagram API** for all numbers. It slows down by itself when your API use goes up
- **Your token stays on your PC**, encrypted by Windows for your user, and goes only to Instagram
- **No server, no analytics, no ads.** See [PRIVACY.md](PRIVACY.md)

Never share the `data` folder: it holds your encrypted token and, if you signed in, your Instagram session. `.gitignore` leaves it out.

## Good to know

- Instagram's API can be behind the phone app, so the follower count can differ by a few for a while, mostly after someone unfollows. The API also gives the daily numbers 1 to 2 days late. Until then the widget shows its own count
- Reposts show "–" with an Instagram token (`IG…`); a Facebook token (`EA…`) shows them
- The optional sign-in page uses your normal Instagram session. The widget loads it when it starts, when you press the bell, and when something new arrives while the panel is open (at most every 20 seconds, and only while you use the PC). Never on a timer. Instagram does not say exactly what it allows here, so leave the sign-in out if you want no risk at all
- A few programs do not tell Windows what is in their title bar. There the bar stays where you put it

## Name and licence

The code is open source under the [MIT licence](LICENSE): use it, change it, share it. The name "Autovynel Insta Widget" and the Autovynel logo belong to AutoVynel and are built into the program; they are not part of the licence, see [NOTICE.md](NOTICE.md).

Not made by, connected to or approved by Instagram or Meta. Instagram is a trademark of Meta Platforms, Inc.
