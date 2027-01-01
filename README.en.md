# WinRecap

[简体中文](README.md) | English

WinRecap records how you use your Windows PC, so you can look back on a week, a month or a whole year of it. It tracks how long each program is in the foreground and writes an HTML report at the end of every week, month, quarter and year. It can also read the session records that Claude Code, Codex, Cursor and similar tools keep on your disk, and count conversation turns and tokens.

It is written in C# with no third-party dependencies. The installer is about 1 MB and the background process uses about 50 MB of memory. All data is recorded and processed on your PC. The app and its reports come in English and Chinese.

![First screen of a yearly report](docs/en/ui/report.png)

The screenshots use sample data. [docs/demo](docs/demo) has one weekly, monthly, quarterly and yearly report each. Download them and open them in a browser.

## Install

You need 64-bit Windows 10 or 11 and .NET Framework 4.8, which ships with Windows 10 1903 and later. Download `WinRecapSetup.exe` from [Releases](../../releases/latest), or run the portable `WinRecap.exe` directly. Neither needs administrator rights.

The release page has a `SHA256SUMS.txt` to check your download against.

When a new version is out, click Update at the bottom left of the main window. Your records and settings are kept. To move on from 0.4.0, download the new installer and install over it.

Uninstalling keeps your data by default, or moves it to the Recycle Bin if you ask it to.

## Usage

WinRecap lives in the system tray. Left-click opens the main window, right-click lets you pause recording. You can switch between English and Chinese in Settings, and reports you already have switch too.

![Main window](docs/en/ui/overview.png)

Reports are written at 9 am after the period ends, so the weekly one arrives on Monday. A notification then pops up in the bottom right corner, or waits if the PC is locked or something is full screen.

Data is stored in `WinRecap` under your user folder. Two files there are meant to be edited by hand. `categories.txt` corrects program categories, one per line, such as `myapp.exe=Office`. Programs listed in `hidden.txt` are merged into a single "hidden" entry, in past records too.

The yearly report has a Recap that plays your year full screen, from your PC persona to your latest night, and lets you save the cards you like as images.

Reports also draw some of the data as pictures: a city with a building for each program, strata of your disk by year, a meadow grown from closed windows, screen territory, the Recycle Bin, and the busiest and sleepiest CPU cores. Several can be turned into wallpapers at your screen's resolution.

The Performance page shows live CPU, GPU, memory, disk and network activity, along with your PC's specifications.

You can also generate the report for any period from the command line:

```console
> WinRecap.exe report --period week --date 2026-12-20
Recorded data: 7 days, event log: 7 days, battery entries: 1
Report written to: C:\Users\me\WinRecap\Reports\Weekly_2026-W51.html
```

`WinRecap.exe demo --home <folder>` creates a set of sample data, in case you want to try it before recording anything of your own. `WinRecap.exe help` lists the other commands.

## How data is collected

Once a second the collector checks which program owns the foreground window and adds the time to the current hour. Counting stops after 2 minutes without keyboard or mouse input, or 3 hours when a video or game is full screen. No minute-by-minute timeline is kept, so the data cannot show what you were doing at a given moment.

Each day becomes one TSV file:

```
H   14          3252.78   220.79   54   641   …
A   code.exe    Visual Studio Code   61   756.9   0,0,0,0,0,0,0,79.23,491.67,…
```

The first line is the total for 2 pm: 3252 seconds active, 220 idle, 54 program switches, 641 clicks. The second is VS Code: brought to the front 61 times, 757 seconds at the longest stretch, then the seconds for each of the 24 hours.

Besides usage time, WinRecap records mouse clicks and distance, the number of copies, time with sound playing, total network traffic, and CPU and memory load. Each can be turned off. Microphone and camera time and the number of downloads and screenshots are off by default.

Since 0.6 it also records how often you go back and forth between programs, the first and last program each day, which program is making sound, CPU time per program, time with the busy cursor and programs that stop responding, and free disk space and the size of common folders. Again, only counts and durations. Since 0.7 it also records how long each program's windows stay open and where they sit on screen (on a 48×27 grid, never their titles), how busy each CPU core is, the number of items in the Recycle Bin, and the total size of files in common folders by type and by the year they were last changed. It also keeps how long each stay in a program lasts, clicks, scrolls and copies per program, memory and data read or written per program, how many items sit on the desktop and in Downloads, battery level and plugging in, and GPU load.

For the time before you installed it, reports fill in what they can from the Windows event log and battery report. The event log usually goes back a few weeks to a few months, so since 0.7 the number of startups, crashes and updates and the list of installed software are copied to the data folder every day. The log measures how long the screen was on, which is more than the time you actually used the PC, so reports list the two separately.

## AI usage

![AI page](docs/en/ui/ai.png)

WinRecap recognises 54 AI tools. Claude Code, Qoder, Codex, Cursor, OpenCode, Gemini CLI and LM Studio keep local records it can read to count turns. For the rest it only has foreground time. Cursor and LM Studio have no token data. Codex only has a total per session, which is spread over the days by turns.

Some tools clean up old sessions, so WinRecap saves its totals every 6 hours. Every tool counts tokens its own way, so the sum is only good for spotting trends.

## Privacy

WinRecap does not record what you type, window titles, URLs, document names, clipboard contents, the screen or audio. AI session files contain your conversations. WinRecap only reads fields such as time, model and tokens, and never writes the text to its own data.

Enhanced reports are off by default. Turning them on adds three things: how often each key is pressed per day and how much you type per hour and per program (without any order, so nothing you typed can be recovered), rage clicks, and where the mouse passes on screen. While they are off, the program does not listen to the keyboard at all. Antivirus software may warn about it.

Note that:

- WinRecap connects to GitHub only to check for and download updates. The automatic check can be turned off.
- Only you, the system and administrators can access the data folder, but the files are not encrypted. Other programs running under your account can read them.
- The report window uses the WebView2 that comes with the system. Report pages may not load external resources, and the launch options turn off the proxy and name resolution.

## Build

```powershell
.\build.bat
```

WinRecap is released under the [MIT License](LICENSE).
