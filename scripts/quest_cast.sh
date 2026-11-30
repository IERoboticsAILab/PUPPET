#!/usr/bin/env bash
# Show what the Quest wearer sees in a window on this Mac, for screen sharing or a TV (HDMI/AirPlay
# mirroring). No Meta account needed: scrcpy streams over adb, by USB cable or the lab WiFi.
#
#   quest-cast              cast (USB if a Quest is plugged in, otherwise WiFi to QUEST_IP)
#   quest-cast --wide       wider view (more lens distortion at the edges)
#   quest-cast wifi-setup   once per Quest reboot, with the cable plugged in: allow casting over WiFi
#
# The window shows the middle of the left eye (the raw eye image is fish-eyed at the edges).
# It restarts by itself if the connection drops. Close the window or Ctrl+C here to stop.
# Mouse and keyboard in the window are NOT sent to the Quest (--no-control).
# The Quest turns its display off when nobody wears it, which makes the window black. While casting,
# this wakes it and tells it the headset is worn (proximity sensor overridden); stopping undoes that.
set -uo pipefail
dev=""
restore() {  # give the proximity sensor back, so the Quest sleeps again when taken off
  [[ -n "$dev" ]] && adb -s "$dev" shell am broadcast -a com.oculus.vrpowermanager.automation_disable >/dev/null 2>&1
}
trap 'echo; restore; exit 0' INT TERM HUP

QUEST_IP=${QUEST_IP:-10.205.3.212}   # the lab Quest 2's address on the lab WiFi
PORT=5555
CROP=1200:900:316:510                # Quest 2 eye: 1832x1920; this is its centre
TITLE="TIAGo telepresence: operator view"

command -v adb >/dev/null || export PATH="$HOME/Library/Android/sdk/platform-tools:$PATH"
command -v adb >/dev/null || { echo "adb not found (Android platform-tools)"; exit 1; }
command -v scrcpy >/dev/null || { echo "scrcpy not found: brew install scrcpy"; exit 1; }

usb_serial() { adb devices | awk 'NR > 1 && $2 == "device" && $1 !~ /:/ {print $1; exit}'; }

if [[ "${1:-}" == wifi-setup ]]; then
  s=$(usb_serial)
  [[ -n "$s" ]] || { echo "Plug the Quest in by USB first (and allow USB debugging in the headset)."; exit 1; }
  adb -s "$s" tcpip $PORT && sleep 2 && adb connect "$QUEST_IP:$PORT"
  echo "Done: you can unplug the cable. Casting over WiFi works until the Quest restarts."
  exit 0
fi
[[ "${1:-}" == --wide ]] && CROP=1600:1300:116:310

pick() {
  local s; s=$(usb_serial)
  if [[ -n "$s" ]]; then echo "$s"; return; fi
  adb connect "$QUEST_IP:$PORT" >/dev/null 2>&1
  adb devices | awk -v t="$QUEST_IP:$PORT" '$1 == t && $2 == "device" {print $1}'
}

while true; do
  dev=$(pick)
  if [[ -z "$dev" ]]; then
    if adb devices | grep -q unauthorized; then
      echo "Quest found but not authorised: put the headset on and press Allow (tick 'Always allow')."
    else
      echo "No Quest: plug it in by USB, or run 'quest-cast wifi-setup' once with the cable. Retrying..."
    fi
    sleep 3; continue
  fi
  adb -s "$dev" shell input keyevent KEYCODE_WAKEUP >/dev/null 2>&1
  adb -s "$dev" shell am broadcast -a com.oculus.vrpowermanager.prox_close >/dev/null 2>&1
  echo "Casting from $dev (close the window or Ctrl+C to stop)"
  scrcpy -s "$dev" --crop "$CROP" --max-fps 30 --video-bit-rate 8M --no-audio --no-control \
    --window-title "$TITLE"
  rc=$?
  [[ $rc -eq 0 ]] && { restore; exit 0; }   # window closed by the user
  echo "Connection dropped; reconnecting in 2 s (Ctrl+C to stop)"
  sleep 2
done
