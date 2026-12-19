#!/usr/bin/env sh
# Runs the game in a window that is off-screen and cannot take keyboard focus,
# so whoever is working at the machine is not interrupted. Use this for every
# windowed run that is only there for screenshots or checks.
#
#   tools/capture.sh --shots=D:/git/LaneWars/out/shots
#
# All arguments go to the game (after "--"). The window settings are passed
# through game/override.cfg, which Godot reads on start; the file only exists
# while this script runs. Do not run two captures at the same time.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GODOT_BIN="${GODOT:-D:/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe}"
OVERRIDE="$ROOT/game/override.cfg"
trap 'rm -f "$OVERRIDE"' EXIT INT TERM
cat > "$OVERRIDE" <<'CFG'
[display]

window/size/no_focus=true
window/size/initial_position_type=0
window/size/initial_position=Vector2i(-8000, -8000)
CFG
# --mute: checks never make a sound.
# --offscreen: Godot puts a window that starts outside every screen back onto one, so the game
# moves itself away again after start and ignores the real mouse.
"$GODOT_BIN" --path "$ROOT/game" -- --mute --offscreen "$@"
