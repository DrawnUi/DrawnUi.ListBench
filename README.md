# DrawnUi.ListBench

10,000 rows in a .NET MAUI app: a MAUI `CollectionView` against a DrawnUI list with the same data, the same look and the same view model. Even rows (all one height) and uneven rows (a bio of 1 to 4 lines).

## Credit

The data generator, the row design and the four timed phases (JSON, LINQ, Dates, Bind) come from the "Virtual list (10k items)" benchmark page of the [HorusStudio Material Design Controls](https://github.com/HorusSoftwareUY/Maui.MaterialDesignControls) sample by Seba Cabrera. This app keeps them as they are and adds a DrawnUI list next to the native one, plus the measurements below.

## What is measured

Each run of a page:

- the four phases of the original benchmark, logged as `LISTBENCH result`;
- `LISTBENCH rows`: from the bind of the new items to the first frame that shows rows, on the platform's frame clock (CADisplayLink on iOS, Choreographer on Android).

After 1 cold run and 14 warm runs, one scroll of 20,000 points at constant speed over 5 seconds, driven from code once per frame (`LISTBENCH scroll`): frame gaps (median, 95th and 99th percentile, worst) and `long` = frames that took more than 1.5x the median frame. Memory: `dumpsys meminfo` PSS on Android.

Report the median of several runs, never a single frame.

## Run

```
dotnet build ListBench/ListBench.csproj -f net11.0-android -c Release -t:Install
adb shell am start -n com.drawnui.listbench/crc649b2b810a6bcb1f5f.MainActivity -e BENCH_AUTORUN drawn -e BENCH_ROWS uneven
adb logcat | grep LISTBENCH
```

- `BENCH_AUTORUN`: `native` or `drawn`
- `BENCH_ROWS`: `even` (default) or `uneven`
- `BENCH_CACHE`: DrawnUI row cache, `ImageDoubleBuffered` by default

On iOS the same names go in as environment variables (`devicectl device process launch --environment-variables`). Without them the app opens a menu of the four lists.

DrawnUI comes from NuGet; to build against a local DrawnUi checkout: `-p:DrawnUiSource=C:/path/to/DrawnUi`.
