#!/system/bin/sh
# Runs ON THE PHONE (dev/measure.sh pushes it): once a second, the frame times SurfaceFlinger keeps for every layer
# whose name contains $1 (dumpsys SurfaceFlinger --latency: the last 128 frames of a layer, 1.4 s at 90 Hz), appended
# to $2, until the file /data/local/tmp/listbench-stop exists. One loop in one shell for the whole run, the same for
# every app; the host merges the polls by present time.
rm -f /data/local/tmp/listbench-stop
while [ ! -e /data/local/tmp/listbench-stop ]; do
  dumpsys SurfaceFlinger --list | grep -F "$1" | grep -v -e '^ActivityRecord' -e '^Task' | while IFS= read -r L; do
    echo "### $L"
    dumpsys SurfaceFlinger --latency "$L"
  done
  sleep 1
done > "$2"
