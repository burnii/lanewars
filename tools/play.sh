#!/usr/bin/env sh
# Starts Lane Wars normally: a focused window with sound, for a person to play.
# (Checks and screenshots use tools/capture.sh instead, which stays off-screen and silent.)
#
#   tools/play.sh                      start screen
#   tools/play.sh --fullscreen         start in fullscreen (F11 switches in the game)
#   tools/play.sh --start --races=highmark,verdant --ai=medium,easy
#                                      skip the start screen: you play the first race
#   tools/play.sh --autoplay           watch AI against AI
#
# All arguments go to the game; "tools/play.sh --help" lists them.
# The first start after a code change builds the C# project, which takes a moment.
set -u
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GODOT_BIN="${GODOT:-D:/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe}"
if [ ! -x "$GODOT_BIN" ] && [ ! -f "$GODOT_BIN" ]; then
  echo "Godot was not found at $GODOT_BIN. Set the GODOT variable to the Godot 4.7 .NET executable." >&2
  exit 1
fi
# A capture that was interrupted may have left its window settings behind.
rm -f "$ROOT/game/override.cfg"
dotnet build "$ROOT/game/LaneWars.csproj" -v q -nologo || exit 1
# First start on a fresh copy: let Godot import the models and sounds once.
if [ ! -d "$ROOT/game/.godot/imported" ]; then
  echo "Importing the assets, this takes a minute and happens only once..."
  "$GODOT_BIN" --headless --path "$ROOT/game" --import
fi
exec "$GODOT_BIN" --path "$ROOT/game" -- "$@"
