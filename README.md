# Local Split Screen for Gamble With Your Friends

Play Gamble With Your Friends with 2 to 4 people on one PC. Each player gets their own game
window, tiled on one screen, with their own controller. Player 1 hosts as usual. The other
windows join Player 1's game automatically. Online friends can still join Player 1's Steam
lobby at the same time.

## Requirements

- Gamble With Your Friends on Steam, with Steam running. Every window uses your Steam account.
- [BepInExPack](https://thunderstore.io/c/gamble-with-your-friends/p/BepInEx/BepInExPack/), BepInEx 5.
- One controller per extra player. Player 1 can use keyboard and mouse, a controller, or both.
- Windows, or Linux with Proton.

## Install

**With a mod manager (r2modman, Gale):** install *LocalSplitScreen*, then start the game
modded once from the manager and close it. That puts the BepInEx loader into the game folder.

**Manually:**
1. Install BepInEx 5 into the game folder.
2. Copy `LocalSplitScreen.dll` and the launcher files into `BepInEx/plugins/LocalSplitScreen/`.

Starting the game normally plays the normal game. The mod does nothing unless you use the
split-screen launcher.

## Play

Start the launcher from the mod's folder. With a mod manager, use its "open plugin folder" or
"browse profile folder" option, then go to `BepInEx/plugins/<...>-LocalSplitScreen/`.

- **Windows:** double-click `Start-SplitScreen.bat`, or run it from a terminal with options:
  ```
  Start-SplitScreen.bat -Players 3 -Pads dualsense,xbox,xbox:1
  ```
- **Linux:**
  ```
  bash start-splitscreen.sh -n 3 --pads dualsense,xbox,xbox:1
  ```

Then, in Player 1's window, start a game as you normally would. The other windows show
"waiting for Player 1" and join by themselves. Closing Player 1's window closes every window.

| Windows | Linux | What it does |
|---|---|---|
| `-Players N` | `-n N` | 1 to 4 players (default 2) |
| `-Pads LIST` | `--pads LIST` | Controller for each player, in order: `dualsense`, `xbox`, any word from the controller's name, a number, or `none`. Use `xbox:1` for a second Xbox controller. Player 1 also keeps keyboard and mouse. |
| `-P1Pad` | `--p1-pad` | Player 1 uses controller 0, and the others move up |
| `-PadSens N` | `--pad-sens N` | Controller turn speed. The game's own default (9) is very slow; this defaults to 150. `0` uses the in-game slider instead. |
| `-Layout X` | `--layout X` | `rows` (stacked top and bottom, the default for 2), `columns`, or `grid` (the default for 3 or 4) |
| `-SoundAll` | `--sound-all` | Play sound from every window. By default only Player 1's window has sound. |

With no `-Pads`, Player 1 uses keyboard and mouse, and players 2 to N use controllers 0 to N-2.

## How it works

- **Player 1:** a normal host. Steam lobby, saves and online friends all work as usual. The
  game additionally accepts local connections.
- **Other players:**
  - Each one is a separate copy of the game. It checks game ownership through Steam, then plays
    as a local guest named "Player 2", "Player 3" and so on.
  - Guests don't create Steam lobbies, change your Steam or Discord status, unlock
    achievements, or connect to the game's online services.
  - Player 1's save keeps each guest's progress under that guest's number.
- **Controllers:** each window only listens to its own controller, even when it isn't the
  focused window.
- **Voice chat:** only Player 1's window uses voice chat, because everyone is in the same room.
- **"Feeling lucky?" coin flip:** it is skipped in split screen, because the guests have no way
  to answer it.

## Notes and limitations

- The on-screen prompts always show keyboard keys ("E", "R", the mouse icon), even with a
  controller. That's how the game itself works.
- **Linux:**
  - The launcher reads Steam's settings to find the game, the Proton version the game uses,
    and the Steam Linux Runtime.
  - Each extra player gets its own Proton prefix in `~/.local/share/gwyf-local-splitscreen/`.
    The first start of each one takes a minute.
  - On KDE Plasma, a small KWin script places the windows while you play.
- **Windows:**
  - All windows share the game's settings.
  - The launcher saves the window size and mode before the session and puts them back
    afterwards.
  - Logs go to `%TEMP%\LocalSplitScreen\`.
- **Steam Input:** if a controller also moves the mouse, turn off Steam Input's desktop
  layout while playing.
- **Testing:** the mod was developed and tested on Linux (Proton, KDE Plasma) with a DualSense
  and an Xbox controller. The Windows launcher hasn't been tested on real Windows yet. Please
  report problems.

## Troubleshooting

Each window logs `Input:` lines that list every controller it sees and which one it uses:
- **Windows:** `%TEMP%\LocalSplitScreen\pN.log`
- **Linux:** `<prefix>/pfx/drive_c/users/steamuser/AppData/LocalLow/TENSTACK/Gamble With Your Friends/Player.log`

Report issues at https://github.com/Midorina/gwyf-local-splitscreen/issues.

## Building

You need the .NET SDK (6 or newer), plus the game with BepInEx installed.

```
dotnet build src/LocalSplitScreen.csproj -c Release -p:GameDir="<path to Gamble With Your Friends>"
python3 tools/package.py   # creates dist/ (Thunderstore zip + standalone zip)
```

Not affiliated with TENSTACK. Gamble With Your Friends belongs to its developers.
