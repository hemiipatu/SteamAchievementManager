#!/usr/bin/env bash
# Retakes the documentation screenshots in docs/images from demo data: SAM's own windows, built from their source with
# a stand-in for Steam and the network (FakeSteam.cs, DemoHttp.cs) that serves made-up games, achievements, art and
# players. Nothing talks to Steam or goes online.
# Run from WSL on Windows: it builds with the .NET SDK in WSL and runs the tool on Windows, where SAM's windows open
# briefly on the desktop. Needs the .NET 10 SDK (or newer) in WSL.
# Usage: tools/Screenshots/take.sh [output folder]   (default: docs/images)
# Two passes: the output folder, then the same views in dark mode in its dark folder. THEMES=dark (or light) takes one.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
HERE="$ROOT/tools/Screenshots"
OUT="${1:-$ROOT/docs/images}"

dotnet build "$HERE/Screenshots.csproj" -c Release -p:Platform=x86 -nologo -v quiet

mkdir -p "$OUT/dark"
# The tool's working files (demo data, SAM's data and cache folders) stay in its bin folder.
cd "$HERE/bin"
for THEME in ${THEMES:-light dark}; do
	if [ "$THEME" = dark ]; then TARGET="$OUT/dark"; else TARGET="$OUT"; fi
	./SamScreenshots.exe "$(wslpath -w "$(cd "$TARGET" && pwd)")" "$THEME"
done
