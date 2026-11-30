# DrawnUi.ListBench

10,000 rows in a .NET MAUI app: a MAUI `CollectionView` against a DrawnUI list with the same data, the same look and the same view model. Even rows (all one height) and uneven rows (a bio of 1 to 4 lines).

It's one of three twin apps that run the same benchmark:

| App | Built with | Repo |
|---|---|---|
| .NET MAUI | DrawnUI for .NET list and MAUI `CollectionView` in one app | this repo |
| DrawnUI for Rust | `drawnui` crate, Skia, Vulkan | [DrawnUi.ListBench.Rust](https://github.com/taublast/DrawnUi.ListBench.Rust) |
| Flutter | Flutter 3.50 `ListView.builder` | [DrawnUi.ListBench.Flutter](https://github.com/taublast/DrawnUi.ListBench.Flutter) |

All three use same data, same row design and size, same header, and same measurements.

## Results: four lists on one phone

Blackview BV8800 (90 Hz screen), Android, Release builds, 3 runs each. Lower is better, except frames drawn.

| | DrawnUI for Rust | Flutter | DrawnUI for .NET MAUI | MAUI CollectionView |
|---|---|---|---|---|
| **Rows of one height** | | | | |
| Frames drawn (450 = every frame) | all | all | 442–447 | 408–432 |
| Late frames | 0 | 5–6 | 5–7 | 8–13 |
| Slowest 1% of frames | 12 ms | 17–21 ms | 18–26 ms | 48–83 ms |
| Rows on screen after reload | 10–11 ms | 19–31 ms | 80–84 ms | 102–107 ms |
| Memory | 224 MB | 226 MB | 658 MB | 320 MB |
| **Rows of different heights** | | | | |
| Frames drawn (450 = every frame) | all | all | 430–436 | 405–428 |
| Late frames | 1 | 2–5 | 10–15 | 8–13 |
| Slowest 1% of frames | 12 ms | 14–17 ms | 32–52 ms | 30–97 ms |
| Rows on screen after reload | 9–12 ms | 13–25 ms | 98–113 ms | 85–150 ms |
| Memory | 290 MB | 225 MB | 707 MB | 330 MB |
| **Endless feed, 50-row pages, 12 s of flings** | | | | |
| Late frames | 0 | 0–2 | 7–8 | 12–22 |
| Waiting at list end | 0–0.2 s | 0–0.4 s | 0–0.5 s | 1.0–2.7 s |

DrawnUI for Rust against Flutter in more detail, app start included: [DrawnUi.ListBench.Rust](https://github.com/taublast/DrawnUi.ListBench.Rust).

## Credit

The data generator, the row design and the four timed phases (JSON, LINQ, Dates, Bind) come from the "Virtual list (10k items)" benchmark page of the [HorusStudio Material Design Controls](https://github.com/HorusSoftwareUY/Maui.MaterialDesignControls) sample by Seba Cabrera. This app keeps them as they are and adds a DrawnUI list next to the native one, plus the measurements below.

## What is measured

Each run of a page:

- the four phases of the original benchmark, logged as `LISTBENCH result`;
- `LISTBENCH rows`: from the bind of the new items to the first frame that shows rows, on the platform's frame clock (CADisplayLink on iOS, Choreographer on Android).

After 1 cold run and 14 warm runs, one scroll of 20,000 points at constant speed over 5 seconds, driven from code once per frame (`LISTBENCH scroll`): frame gaps (median, 95th and 99th percentile, worst) and `long` = frames that took more than 1.5x the median frame. Memory: `dumpsys meminfo` PSS on Android.

Report the median of several runs, never a single frame.

## Build and run

You need the .NET 11 SDK with the MAUI workload (`dotnet workload install maui`) and the Android SDK. DrawnUI comes from NuGet (`DrawnUi.Maui`, `DrawnUi.Blazor.Wasm` for the browser twin in `ListBench.Web`).

```
dotnet build ListBench/ListBench.csproj -f net11.0-android -c Release -t:Install
adb shell am start -n com.drawnui.listbench/crc649b2b810a6bcb1f5f.MainActivity -e BENCH_AUTORUN drawn -e BENCH_ROWS uneven
adb logcat | grep LISTBENCH
```

- `BENCH_AUTORUN`: `native` or `drawn`
- `BENCH_ROWS`: `even` (default) or `uneven`
- `BENCH_CACHE`: DrawnUI row cache, `ImageDoubleBuffered` by default

On iOS the same names go in as environment variables (`devicectl device process launch --environment-variables`). Without them the app opens a menu of the four lists.

`dev/run-all.sh [cache]` runs every check, one cold launch each, then opens the home screen with the results.

To build against a local DrawnUi checkout instead of NuGet: `-p:DrawnUiSource=C:/path/to/DrawnUi`.

## Links

- DrawnUI for .NET: [drawnui.net](https://drawnui.net), [repo](https://github.com/DrawnUi/DrawnUi.Net), [NuGet](https://www.nuget.org/packages/DrawnUi.Maui)
- DrawnUI for Rust: [repo](https://github.com/DrawnUi/DrawnUi.Rust), [crate](https://crates.io/crates/drawnui), [demo in your browser](https://hellorust.drawnui.net)
