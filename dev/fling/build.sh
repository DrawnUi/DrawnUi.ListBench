#!/bin/sh
# Builds the fling feeder (Fling.java) into $1 (a .dex). Needs a JDK (JAVA_HOME, or javac on PATH) and the Android SDK
# (ANDROID_HOME: a platform's android.jar and build-tools' d8).
set -e
OUT=$1
HERE=$(cd "$(dirname "$0")" && pwd)
w() { cygpath -m "$1" 2>/dev/null || echo "$1"; }
SDK=${ANDROID_HOME:-$ANDROID_SDK_ROOT}
JAR=$(ls -d "$SDK"/platforms/android-*/android.jar | sort -V | tail -1)
D8=$(ls "$SDK"/build-tools/*/d8* | sort -V | tail -1)
JAVAC=javac; [ -n "${JAVA_HOME:-}" ] && JAVAC="$JAVA_HOME/bin/javac"
TMP=$(mktemp -d)
"$JAVAC" --release 11 -cp "$(w "$JAR")" -d "$(w "$TMP")" "$(w "$HERE/Fling.java")"
"$D8" --min-api 26 --lib "$(w "$JAR")" --output "$(w "$TMP")" "$(w "$TMP/Fling.class")"
mv "$TMP/classes.dex" "$OUT"
rm -rf "$TMP"
