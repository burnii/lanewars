#!/usr/bin/env sh
# Paths to the tools this project uses. Source it:  . tools/env.sh
# Neither Godot nor Blender is on PATH on the dev machine.
export GODOT="${GODOT:-D:/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe}"
export BLENDER="${BLENDER:-D:/tools/blender-4.5.18-windows-x64/blender.exe}"
export LANEWARS_ROOT="$(cd "$(dirname "$0")/.." 2>/dev/null && pwd || echo D:/git/LaneWars)"
