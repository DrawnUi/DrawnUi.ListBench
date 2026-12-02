#!/bin/sh
# Runs every check of the home screen on the Android phone adb sees, then opens the home screen with the results.
# Each check is one launch of the app (cold process); the load more checks get real flings from the touchscreen.
# Diagnostics: the app's own frame clock, allocations and long-frame report (BENCH_DIAG). The scored numbers come
# from dev/measure.sh of DrawnUi.ListBench, which reads the frames the phone presented, for all the twin apps at once;
# it also installs the fling helper used here (one process feeds all 16 flings).
#   dev/run-all.sh [cache]    cache: DrawnUI row cache, Image by default
set -e
# Do Not Disturb while measuring (no notification over the app); the phone's own setting comes back at the end
ZEN=$(adb shell settings get global zen_mode | tr -d '')
trap 'case "$ZEN" in 1) z=priority;; 2) z=none;; 3) z=alarms;; *) z=off;; esac; adb shell cmd notification set_dnd $z' EXIT
adb shell cmd notification set_dnd on
P=com.drawnui.listbench
A=$P/crc649b2b810a6bcb1f5f.MainActivity
CACHE=${1:-Image}

wait_for() { timeout "$2" sh -c "until adb logcat -d | grep -q \"$1\"; do sleep 0.5; done" || echo "  timed out waiting for: $1"; }

check() { # mode rows
  adb shell am force-stop $P
  adb logcat -c
  adb shell am start -n $A -e BENCH_AUTORUN "$1" -e BENCH_ROWS "$2" -e BENCH_CACHE "$CACHE" -e BENCH_DIAG 1 >/dev/null
  case "$1" in
    loadmore-*)
      wait_for "LISTBENCH scroll ready" 60
      adb shell CLASSPATH=/data/local/tmp/listbench-fling.dex app_process / Fling 16 750 540 1900 500 100 >/dev/null
      wait_for "LISTBENCH autorun done" 30 ;;
    *) wait_for "LISTBENCH autorun done" 300 ;;
  esac
  echo "$1 $2: $(adb logcat -d | grep -E 'LISTBENCH (scroll|loadmore) kind' | sed 's/.*LISTBENCH //' | cut -c1-160)"
}

for rows in even uneven; do check native $rows; check drawn $rows; done
for rows in even uneven; do check loadmore-native $rows; check loadmore-drawn $rows; done

adb shell am force-stop $P
adb shell am start -n $A >/dev/null
echo "done: results on the home screen"
