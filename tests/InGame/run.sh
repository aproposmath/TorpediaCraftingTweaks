#!/bin/sh
# In-game probe on display :97 (start Xvfb :97 first) with a sandboxed HOME, so real saves stay untouched.
# usage: run.sh   Quick starts a new game, resizes the crafting window, copies and pastes a queue.
# The probe writes xdotool commands (and "shot <name>" for a screenshot) into its mod folder's cmd file.
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
GAME=${TORPEDIA_DIR:-$HOME/Games/Ahwoo/Torpedia}
TML=$HERE/../../../TorpediaML/dist/TorpediaML
T=${PROBE_DIR:-/tmp/craftingtweaksprobe}
G="$T/home/Documents/My Games/Torpedia"
REAL="$HOME/Documents/My Games/Torpedia"
P="$G/Mods/CraftingTweaksProbe"

rm -rf "$T" && mkdir -p "$G/Mods"
cp "$REAL/settings.ini" "$G/"
cp -r "$HERE/../../out/CraftingTweaks" "$G/Mods/CraftingTweaks"
cp -r "$HERE/mod" "$P"
printf 'mods = [\n\t{ enabled = true, id = "core" },\n\t{ enabled = true, id = "crafting-tweaks" },\n\t{ enabled = true, id = "crafting-tweaks-probe" },\n]\n' > "$G/ModManifest.toml"

cd "$GAME"
env -u WAYLAND_DISPLAY DISPLAY=:97 HOME="$T/home" DOTNET_STARTUP_HOOKS="$TML/TorpediaML.Loader.dll" DOTNET_ReadyToRun=0 \
    nice ./torpedia --mute --nosplash > "$T/game.out" 2>&1 &
pid=$!
for _ in $(seq 1 1800); do
    sleep 0.2
    if [ -f "$P/cmd" ]; then
        mv "$P/cmd" "$T/cmd.now"
        while read -r line; do
            case "$line" in
                shot\ *) DISPLAY=:97 import -window root "$T/${line#shot }.png" 2>/dev/null || true ;;
                *) DISPLAY=:97 xdotool $line || true ;;
            esac
        done < "$T/cmd.now"
    fi
    [ -f "$P/done" ] && break
    kill -0 $pid 2>/dev/null || break
done
DISPLAY=:97 import -window root "$T/shot.png" 2>/dev/null || true
kill $pid 2>/dev/null; sleep 2; kill -9 $pid 2>/dev/null || true
grep -h "probe\|CraftingTweaks\|crafting-tweaks" "$G/Logs/TorpediaML.log"
grep -h -i -E "error|exception" "$G"/Logs/Torpedia*.log 2>/dev/null | grep -v -i "TorpediaML" | head -40 || true
