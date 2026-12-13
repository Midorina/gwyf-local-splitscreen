#!/usr/bin/env bash
# Local Split Screen for Gamble With Your Friends - Linux (Proton) launcher.
# Starts one game window per player, tiled on one screen, each with its own controller.
#
#   bash start-splitscreen.sh [-n PLAYERS] [--pads LIST] [--p1-pad] [--pad-sens N]
#                             [--layout auto|rows|columns|grid|none] [--sound-all]
#                             [--port N] [--game DIR] [--proton DIR]
#
# Default: 2 players. Player 1 = keyboard+mouse, players 2..N = controllers 0..N-2.
# --pads LIST  Controller per player, in order, e.g. --pads dualsense,xbox
#              (dualsense | xbox | any text in the controller name | a number | none;
#               "xbox:1" = second Xbox pad). Player 1 keeps keyboard+mouse as well.
# --p1-pad     Player 1 also gets controller 0 (others shift to 1..N-1).
# --pad-sens N Controller look speed in every window (game slider 1-400, game default 9).
#              Default here 150; 0 = use each window's in-game setting.
# --sound-all  Don't mute the extra windows (by default only Player 1's window plays sound).
# --game DIR / --proton DIR  Override auto-detection.
set -euo pipefail

PLAYERS=2
P1PAD=0
LAYOUT=auto
MUTE_GUESTS=1
SCREEN=""
PORT=7777
PADS=""
PADSENS=150
GAME=""
PROTON=""
APPID=3892270
DATA="${XDG_DATA_HOME:-$HOME/.local/share}/gwyf-local-splitscreen"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

while [[ $# -gt 0 ]]; do
  case "$1" in
    -n|--players) PLAYERS="$2"; shift 2 ;;
    --p1-pad) P1PAD=1; shift ;;
    --pads) PADS="$2"; shift 2 ;;
    --pad-sens) PADSENS="$2"; shift 2 ;;
    --layout) LAYOUT="$2"; shift 2 ;;
    --sound-all) MUTE_GUESTS=0; shift ;;
    --screen) SCREEN="$2"; shift 2 ;;
    --port) PORT="$2"; shift 2 ;;
    --game) GAME="$2"; shift 2 ;;
    --proton) PROTON="$2"; shift 2 ;;
    -h|--help) sed -n '2,18p' "$0"; exit 0 ;;
    *) echo "unknown option: $1" >&2; exit 1 ;;
  esac
done
[[ "$PLAYERS" =~ ^[1-4]$ ]] || { echo "players must be 1-4" >&2; exit 1; }
command -v python3 >/dev/null || { echo "python3 is required to read Steam's config." >&2; exit 1; }

# ---------- find Steam, the game, Proton and the Steam Linux Runtime ----------
eval "$(GAME_OVERRIDE="$GAME" PROTON_OVERRIDE="$PROTON" APPID=$APPID python3 - <<'PY'
import os, re, shlex, glob

def vdf(path):
    """Tiny VDF (KeyValues) reader: nested dicts of strings."""
    try:
        text = open(path, encoding="utf-8", errors="replace").read()
    except OSError:
        return {}
    tokens = re.findall(r'"((?:[^"\\]|\\.)*)"|([{}])', text)
    root, stack, key = {}, [], None
    cur = root
    for s, brace in tokens:
        if brace == "{":
            new = {}
            cur[key if key is not None else ""] = new
            stack.append(cur); cur = new; key = None
        elif brace == "}":
            cur = stack.pop() if stack else root; key = None
        elif key is None:
            key = s
        else:
            cur[key] = s.replace("\\\\", "\\"); key = None
    return root

def ci(d, *keys):
    for k in keys:
        if not isinstance(d, dict): return None
        d = next((v for kk, v in d.items() if kk.lower() == k.lower()), None)
    return d

home = os.path.expanduser("~")
roots = [os.environ.get("STEAM_ROOT", ""), f"{home}/.local/share/Steam", f"{home}/.steam/steam", f"{home}/.steam/root"]
steam = next((os.path.realpath(r) for r in roots if r and os.path.isfile(os.path.join(r, "steamapps/libraryfolders.vdf"))), "")
appid = os.environ["APPID"]

libs = []
if steam:
    lf = ci(vdf(os.path.join(steam, "steamapps/libraryfolders.vdf")), "libraryfolders") or {}
    libs = [v["path"] for v in lf.values() if isinstance(v, dict) and "path" in v]
    if steam not in libs: libs.insert(0, steam)

game = os.environ.get("GAME_OVERRIDE") or ""
lib = ""
for l in libs:
    acf = os.path.join(l, f"steamapps/appmanifest_{appid}.acf")
    if os.path.isfile(acf):
        d = ci(vdf(acf), "AppState", "installdir") or "Gamble With Your Friends"
        lib = l
        if not game: game = os.path.join(l, "steamapps/common", d)
        break
if game and not lib:
    lib = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(game))))

# Compatibility tool: per-game choice, else Steam's default, else Proton Experimental.
proton = os.environ.get("PROTON_OVERRIDE") or ""
tool_name = ""
if not proton and steam:
    m = ci(vdf(os.path.join(steam, "config/config.vdf")), "InstallConfigStore", "Software", "Valve", "Steam", "CompatToolMapping") or {}
    for key in (appid, "0"):
        n = ci(m, key, "name")
        if n: tool_name = n; break
    tool_name = tool_name or "proton_experimental"
    tool_dirs = [os.path.join(steam, "compatibilitytools.d"), "/usr/share/steam/compatibilitytools.d",
                 "/usr/local/share/steam/compatibilitytools.d", f"{home}/.steam/root/compatibilitytools.d"]
    for td in tool_dirs:
        for f in glob.glob(os.path.join(td, "*/compatibilitytool.vdf")):
            tools = ci(vdf(f), "compatibilitytools", "compat_tools") or {}
            for name, info in tools.items():
                if name == tool_name:
                    proton = os.path.normpath(os.path.join(os.path.dirname(f), ci(info, "install_path") or "."))
        if proton: break
    if not proton:
        official = {"proton_experimental": "Proton - Experimental", "proton_hotfix": "Proton Hotfix"}
        want = official.get(tool_name)
        if not want and re.fullmatch(r"proton_(\d+)", tool_name):
            want = f"Proton {tool_name.split('_')[1]}.0"
        cands = [os.path.join(l, "steamapps/common", want) for l in libs] if want else []
        cands += sorted(glob.glob(os.path.join(steam, "steamapps/common/Proton*")), reverse=True)
        proton = next((c for c in cands if os.path.isfile(os.path.join(c, "proton"))), "")

# Runtime container the tool asks for (e.g. Steam Linux Runtime).
slr = ""
if proton:
    need = ci(vdf(os.path.join(proton, "toolmanifest.vdf")), "manifest", "require_tool_appid")
    if need:
        for l in libs:
            acf = os.path.join(l, f"steamapps/appmanifest_{need}.acf")
            if os.path.isfile(acf):
                slr = os.path.join(l, "steamapps/common", ci(vdf(acf), "AppState", "installdir") or "")
                break

for k, v in (("STEAM", steam), ("LIB", lib), ("GAME", game), ("PROTON", proton), ("TOOL_NAME", tool_name), ("SLR", slr)):
    print(f"{k}={shlex.quote(v)}")
PY
)"

[[ -n "$STEAM" ]] || { echo "Steam install not found (set STEAM_ROOT)." >&2; exit 1; }
[[ -f "$GAME/Gamble With Your Friends.exe" ]] || { echo "Game not found (use --game DIR)." >&2; exit 1; }
[[ -f "$PROTON/proton" ]] || { echo "Proton not found for compat tool '${TOOL_NAME}' (use --proton DIR)." >&2; exit 1; }
pgrep -x steam >/dev/null || pgrep -f 'steamrt64/steam|ubuntu12_32/steam' >/dev/null || { echo "Steam must be running." >&2; exit 1; }

# ---------- find BepInEx + this mod ----------
# Mod manager (r2modman, Gale): this script lives in <profile>/BepInEx/plugins/<mod>/ and
# BepInEx is loaded from that profile via Doorstop arguments. Manual install: <game>/BepInEx.
DOORSTOP=()
bep=""
d="$HERE"
while [[ "$d" != "/" ]]; do
  if [[ "$(basename "$d")" == "BepInEx" && -f "$d/core/BepInEx.Preloader.dll" ]]; then bep="$d"; break; fi
  d="$(dirname "$d")"
done
[[ -z "$bep" && -f "$GAME/BepInEx/core/BepInEx.Preloader.dll" ]] && bep="$GAME/BepInEx"
[[ -n "$bep" ]] || { echo "BepInEx not found. Install BepInExPack (mod manager or game folder)." >&2; exit 1; }
if ! find "$bep/plugins" -name LocalSplitScreen.dll -print -quit 2>/dev/null | grep -q .; then
  echo "LocalSplitScreen.dll not found under $bep/plugins." >&2; exit 1
fi
if [[ "$(realpath "$bep")" != "$(realpath -m "$GAME/BepInEx")" ]]; then
  win="Z:$(realpath "$bep/core/BepInEx.Preloader.dll" | sed 's|/|\\|g')"
  DOORSTOP=(--doorstop-enabled true --doorstop-target-assembly "$win")
fi
[[ -f "$GAME/winhttp.dll" ]] || { echo "winhttp.dll (BepInEx loader) missing in the game folder. With a mod manager, start the game modded once first." >&2; exit 1; }

echo "Game:   $GAME"
echo "Proton: $PROTON${SLR:+  (runtime: $SLR)}"
echo "BepInEx: $bep"

mkdir -p "$DATA/logs"
pids=()

# On KDE, a KWin script does the tiling (KWin keeps X11 windows out of panel areas otherwise).
QDBUS="$(command -v qdbus6 || command -v qdbus || true)"
KWIN_SCRIPT=""
if [[ -n "$QDBUS" && "$LAYOUT" != none ]] && "$QDBUS" org.kde.KWin /Scripting >/dev/null 2>&1; then
  "$QDBUS" org.kde.KWin /Scripting org.kde.kwin.Scripting.unloadScript gwyf-tiler >/dev/null 2>&1 || true
  id=$("$QDBUS" org.kde.KWin /Scripting org.kde.kwin.Scripting.loadScript "$HERE/kwin-tiler.js" gwyf-tiler)
  "$QDBUS" org.kde.KWin "/Scripting/Script$id" org.kde.kwin.Script.run && KWIN_SCRIPT=gwyf-tiler
  echo "KWin tiling script loaded."
fi

cleanup() {
  trap - INT TERM EXIT
  echo "Stopping all windows..."
  for p in "${pids[@]}"; do kill -TERM -- "-$p" 2>/dev/null || kill -TERM "$p" 2>/dev/null || true; done
  [[ -n "$KWIN_SCRIPT" ]] && "$QDBUS" org.kde.KWin /Scripting org.kde.kwin.Scripting.unloadScript "$KWIN_SCRIPT" >/dev/null 2>&1 || true
}
trap cleanup INT TERM EXIT

launch() { # slot
  local slot=$1 role pad kbm mute prefix
  if [[ $slot -eq 0 ]]; then
    # Player 1 uses the game's normal Proton prefix (your saves and settings).
    role=host; prefix="$LIB/steamapps/compatdata/$APPID"; kbm=1; mute=0
    pad=$([[ $P1PAD -eq 1 ]] && echo 0 || echo none)
  else
    # Extra players get their own prefixes so their settings never touch yours.
    role=guest; prefix="$DATA/compatdata/p$((slot + 1))"; kbm=0; mute=$MUTE_GUESTS
    pad=$((slot - 1 + P1PAD))
  fi
  if [[ -n "$PADS" ]]; then
    IFS=, read -ra padlist <<<"$PADS"
    pad="${padlist[$slot]:-none}"
  fi
  mkdir -p "$prefix"
  local args=(--gwyf-role=$role --gwyf-slot=$slot --gwyf-players=$PLAYERS --gwyf-layout=$LAYOUT
              --gwyf-pad=$pad --gwyf-kbm=$kbm --gwyf-mute=$mute --gwyf-port=$PORT --gwyf-padsens=$PADSENS)
  [[ -n "$SCREEN" ]] && args+=(--gwyf-screen=$SCREEN)
  echo "Player $((slot + 1)): $role, controller=$pad, keyboard/mouse=$kbm"
  local runner=("$PROTON/proton" waitforexitandrun)
  [[ -n "$SLR" && -x "$SLR/_v2-entry-point" ]] && runner=("$SLR/_v2-entry-point" --verb=waitforexitandrun -- "${runner[@]}")
  setsid env \
    STEAM_COMPAT_CLIENT_INSTALL_PATH="$STEAM" \
    STEAM_COMPAT_DATA_PATH="$prefix" \
    STEAM_COMPAT_INSTALL_PATH="$GAME" \
    STEAM_COMPAT_TOOL_PATHS="$PROTON${SLR:+:$SLR}" \
    STEAM_COMPAT_LIBRARY_PATHS="$LIB/steamapps" \
    STEAM_COMPAT_MOUNTS="$bep" \
    STEAM_COMPAT_APP_ID=$APPID SteamAppId=$APPID SteamGameId=$APPID \
    WINEDLLOVERRIDES="winhttp=n,b" \
    "${runner[@]}" "$GAME/Gamble With Your Friends.exe" "${DOORSTOP[@]}" "${args[@]}" \
    >"$DATA/logs/p$((slot + 1)).log" 2>&1 &
  pids+=($!)
}

for ((s = 0; s < PLAYERS; s++)); do
  launch $s
  sleep 4
done
echo "Proton logs: $DATA/logs"
echo "Close Player 1's window (or press Ctrl+C here) to close every window."
wait "${pids[0]}" || true
