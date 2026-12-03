#!/bin/sh
# Measures the ListBench apps on the Android phone adb sees, from outside the apps: the frames SurfaceFlinger presented
# (dev/measure/analyze.py has the rules). Rounds of every check, the apps in a different order in each round, a pause
# before every run, the phone's state read before each run (runs on a capped CPU, a low battery or a hot phone are
# flagged and left out of the summary). Results: one JSON line per run in $OUT/results.jsonl, raw files per run.
#
#   dev/measure.sh [rounds] [checks] [apps]
#     rounds  5 by default
#     checks  list-even,list-uneven,feed-even,feed-uneven (all by default)
#     apps    maui-drawn,maui-native,rust,flutter (by default), and pages in the phone's Chrome as
#             chrome:<name>:<url> (the page takes ?bench=list|loadmore&rows=even|uneven, as the twins' web builds)
#   OUT=<dir> (default ./measure-out), PAUSE=<seconds> before each run (10), LOCK=<file> (a lock file other users of
#   the phone respect: the script stops when someone else holds it)
#   dev/measure/analyze.py summary $OUT/results.jsonl prints the table again.
#
# Needs: adb, python 3, node 22 (pages only); a JDK and the Android SDK (ANDROID_HOME) to build the fling feeder once.
# The apps must be installed in Release: DrawnUi.ListBench (MAUI), DrawnUi.ListBench.Rust, DrawnUi.ListBench.Flutter.
set -u
export MSYS_NO_PATHCONV=1 # Git Bash on Windows: leave /data/local/tmp paths alone
HERE=$(cd "$(dirname "$0")" && pwd)
w() { cygpath -m "$1" 2>/dev/null || echo "$1"; } # local paths as adb and the NDK take them on Windows
ROUNDS=${1:-5}
CHECKS=$(echo "${2:-list-even,list-uneven,feed-even,feed-uneven}" | tr ',' ' ')
APPS=$(echo "${3:-maui-drawn,maui-native,rust,flutter}" | tr ',' ' ')
OUT=${OUT:-measure-out}
PAUSE=${PAUSE:-10}
LOCK=${LOCK:-}
TMP=/data/local/tmp
mkdir -p "$OUT"

MAUI=com.drawnui.listbench
RUST=com.drawnui.listbench_rust
FLUTTER=com.drawnui.listbench_flutter

# the fling feeder: one process sends every fling of a run through InputManager (no process per fling)
if [ ! -f "$OUT/listbench-fling.dex" ]; then
  sh "$HERE/fling/build.sh" "$OUT/listbench-fling.dex" || { echo "fling feeder build failed (JDK, ANDROID_HOME)"; exit 1; }
fi
adb push "$(w "$OUT/listbench-fling.dex")" $TMP/ >/dev/null
FLING="CLASSPATH=$TMP/listbench-fling.dex app_process / Fling"
adb push "$(w "$HERE/measure/sfpoll.sh")" $TMP/listbench-sfpoll.sh >/dev/null
SIZE=$(adb shell wm size | tr -d '\r' | sed 's/.*: //') # 1080x2408
W=${SIZE%x*}; H=${SIZE#*x}

take_lock() {
  [ -z "$LOCK" ] && { dnd_on; return 0; }
  # someone else's tests run on the phone: stop, never touch it
  if [ -e "$LOCK" ] && ! grep -q "listbench measure $$" "$LOCK"; then echo "phone lock held: $(cat "$LOCK")"; exit 2; fi
  echo "listbench measure $$ $(date +%H:%M)" > "$LOCK"
  dnd_on
}
free_lock() { dnd_off; [ -n "$LOCK" ] && grep -q "listbench measure $$" "$LOCK" 2>/dev/null && rm -f "$LOCK"; return 0; }
trap free_lock EXIT

# Do Not Disturb while measuring: no notification pops over an app or wakes another one; the phone's own setting
# comes back after each round
ZEN=
dnd_on() {
  [ -n "$ZEN" ] && return 0
  ZEN=$(adb shell settings get global zen_mode | tr -d "\r")
  adb shell cmd notification set_dnd on
}
dnd_off() {
  [ -z "$ZEN" ] && return 0
  case "$ZEN" in 1) z=priority;; 2) z=none;; 3) z=alarms;; *) z=off;; esac
  adb shell cmd notification set_dnd $z
  ZEN=
}

wait_for() { # line seconds file [pid: stop waiting when it ends]
  n=0
  until grep -q "$1" "$3"; do
    [ -n "$4" ] && ! kill -0 "$4" 2>/dev/null && { echo "  ended before: $1"; return 1; }
    [ $n -ge $(($2 * 10 / 3)) ] && { echo "  timed out waiting for: $1"; return 1; }
    sleep 0.3; n=$((n + 1))
  done
}

run_one() { # app check rows round
  app=$1; kind=${2%%-*}; rows=$3
  d="$OUT/$(echo "$(date +%Y%m%d-%H%M%S)-$app-$2-r$4" | tr ':/?&=' '_____' | cut -c1-80)"; mkdir -p "$d"
  FG=$(adb shell dumpsys activity activities | grep -m1 mResumedActivity)
  case "$FG" in *launcher*|*chrome*|*listbench*|*drawnui*|*appomobi.maui*) adb shell input keyevent KEYCODE_HOME ;; *) echo "stop: another app is in front: $FG"; exit 3;; esac
  adb shell input keyevent KEYCODE_WAKEUP
  sleep "$PAUSE"
  # the phone's state before the run: battery, temperature, the big cores' allowed top speed
  BAT=$(adb shell dumpsys battery | tr -d '\r')
  level=$(echo "$BAT" | awk '/level:/ {print $2}'); temp=$(echo "$BAT" | awk '/temperature:/ {print $2}')
  big=$(adb shell 'for c in /sys/devices/system/cpu/cpu*/cpufreq/scaling_max_freq; do cat $c; done 2>/dev/null' | tr -d '\r' | sort -n | tail -1)
  flag=""
  [ "${level:-0}" -lt 30 ] && flag="battery $level%"
  [ "${temp:-0}" -gt 420 ] && flag="$flag temp $temp"
  [ "${big:-0}" -lt "${BIGCORE_MIN:-2000000}" ] && flag="$flag bigcore $big"
  {
    echo "app=$app"; echo "check=$kind"; echo "rows=$rows"; echo "round=$4"
    echo "battery=$level"; echo "temp=$temp"; echo "bigcore_max=$big"; echo "flag=$flag"
    echo "clock_offset_ns=$(adb shell "$FLING clock" | tr -d '\r' | awk '{printf "%.0f", $1 - $2}')"
  } > "$d/env.txt"

  case "$app" in
    maui-drawn|maui-native) pkg=$MAUI ;;
    rust) pkg=$RUST ;;
    flutter) pkg=$FLUTTER ;;
    chrome:*) pkg=com.android.chrome ;;
  esac
  [ "$pkg" != com.android.chrome ] && adb shell am force-stop $pkg
  adb logcat -c
  : > "$d/log.txt"
  adb shell "sh $TMP/listbench-sfpoll.sh '$pkg' $TMP/listbench-sf.txt" &
  POLL=$!
  mode=list; [ "$kind" = feed ] && mode=loadmore
  # the apps' log tags (MAUI DOTNET, Rust listbench, Flutter flutter), straight to the file: one process to stop
  [ "$pkg" != com.android.chrome ] && { adb logcat -v raw -s DOTNET:I listbench:I flutter:I > "$d/log.txt" & LOGP=$!; }
  case "$app" in
    maui-drawn|maui-native)
      m=${app#maui-}; [ "$kind" = feed ] && m=loadmore-$m
      adb shell am start -n $MAUI/crc649b2b810a6bcb1f5f.MainActivity -e BENCH_AUTORUN $m -e BENCH_ROWS $rows -e BENCH_CACHE "${CACHE:-Image}" >/dev/null ;;
    rust)
      adb shell setprop debug.listbench "$mode,$rows"
      adb shell am start -n $RUST/com.google.androidgamesdk.GameActivity >/dev/null ;;
    flutter)
      adb shell am start -n $FLUTTER/.MainActivity -e BENCH_AUTORUN $mode -e BENCH_ROWS $rows >/dev/null ;;
    chrome:*)
      url=${app#chrome:*:}; sep='?'; case "$url" in *\?*) sep='&';; esac
      # Chrome in front (started if it is not running, its last tab otherwise): a page in a Chrome left in the
      # background gets no animation frames, and its DevTools socket exists only while Chrome runs
      adb shell am start -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n com.android.chrome/com.google.android.apps.chrome.Main >/dev/null
      sleep 4
      adb forward tcp:9333 localabstract:chrome_devtools_remote >/dev/null
      node "$(w "$HERE/measure/chrome.mjs")" "$url${sep}bench=$mode&rows=$rows" 400 "$(w "$d/frames.txt")" > "$d/log.txt" & LOGP=$! ;;
  esac
  if [ "$kind" = feed ]; then
    wait_for "LISTBENCH scroll ready" 120 "$d/log.txt" $LOGP
    # 16 flings up the screen, 0.75 s apart, 100 ms each: the path and speed adb input swipe 540 1900 540 500 100 gave
    adb shell "$FLING 16 750 $((W / 2)) $((H * 1900 / 2408)) $((H * 500 / 2408)) 100" > "$d/flings.txt"
  fi
  wait_for "LISTBENCH autorun done" 400 "$d/log.txt" $LOGP
  sleep 1
  [ "$pkg" != com.android.chrome ] && echo "pss_kb=$(adb shell dumpsys meminfo $pkg | tr -d '\r' | awk '/TOTAL PSS:/ {print $3}')" >> "$d/env.txt"
  adb shell touch $TMP/listbench-stop
  wait $POLL 2>/dev/null
  adb pull $TMP/listbench-sf.txt "$(w "$d/sf.txt")" >/dev/null
  # the page driver ends by itself once it saved Chrome's frames; the log reader is stopped
  [ "$pkg" = com.android.chrome ] || kill $LOGP 2>/dev/null; wait $LOGP 2>/dev/null
  [ "$pkg" != com.android.chrome ] && adb shell am force-stop $pkg
  [ "$app" = rust ] && adb shell setprop debug.listbench off
  line=$(python "$(w "$HERE/measure/analyze.py")" run "$(w "$d")")
  echo "$line" >> "$OUT/results.jsonl"
  echo "$line" | cut -c1-240
}

i=0
for round in $(seq 1 "$ROUNDS"); do
  take_lock
  for check in $CHECKS; do
    # each round and check starts with another app: no app always runs first
    order=$APPS
    for _ in $(seq 1 $(( i % $(echo $APPS | wc -w) ))); do order="${order#* } ${order%% *}"; done
    i=$((i + 1))
    for app in $order; do
      echo "== round $round $check $app"
      run_one "$app" "$check" "${check#*-}" "$round"
    done
  done
  free_lock
done
echo
python "$(w "$HERE/measure/analyze.py")" summary "$(w "$OUT/results.jsonl")"
