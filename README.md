# DrawnUi.ListBench

10,000 rows in a .NET MAUI app: a MAUI `CollectionView` against a DrawnUI list with the same data, the same look and the same view model. Even rows (all same height) and uneven rows (a bio of 1 to 4 lines).

It's one of three twin apps that run the same benchmark:

| App | Built with | Repo |
|---|---|---|
| .NET MAUI | DrawnUI for .NET list and MAUI `CollectionView` in one app | this repo |
| DrawnUI for Rust | `drawnui` crate, Skia, Vulkan | [DrawnUi.ListBench.Rust](https://github.com/DrawnUi/DrawnUi.ListBench.Rust) |
| Flutter | Flutter 3.50 `ListView.builder` | [DrawnUi.ListBench.Flutter](https://github.com/DrawnUi/DrawnUi.ListBench.Flutter) |

All three use same data, same row design and size, same header, and same measurements.

## Results: four lists on one phone

Blackview BV8800 (90 Hz screen), Android, Release builds, 3 or more runs each, DrawnUI for .NET from NuGet 1.11.0.2. Lower is better, except frames drawn.

| | Flutter | DrawnUI for Rust | DrawnUI for .NET MAUI | MAUI CollectionView |
|---|---|---|---|---|
| **Rows of same height** | | | | |
| Frames drawn (450 = every frame)<br><sub>smoothness: 450 means a new picture on every screen refresh</sub> | all | all | 437–447 | 407–425 |
| Late frames<br><sub>stutters: moments the picture froze for at least one refresh</sub> | 5–6 | 0 | 5–7 | 10–16 |
| Slowest 1% of frames<br><sub>worst hitches: 11 ms looks smooth, 100 ms is a freeze you see</sub> | 17–21 ms | 12 ms | 18–27 ms | 36–57 ms |
| Rows on screen after reload<br><sub>from new data to rows on screen</sub> | 22–24 ms | 11 ms | 66–81 ms | 102–119 ms |
| Memory | 226 MB | 224 MB | 623–650 MB | 313–319 MB |
| **Rows of different heights** | | | | |
| Frames drawn (450 = every frame) | all | all | 434–453 | 422–441 |
| Late frames | 2–5 | 1 | 5–9 | 9–12 |
| Slowest 1% of frames | 14–17 ms | 12 ms | 17–28 ms | 21–61 ms |
| Rows on screen after reload | 16–19 ms | 10–11 ms | 97–129 ms | 105–120 ms |
| Memory | 225 MB | 290 MB | 651–695 MB | 317–335 MB |
| **Endless feed, 50-row pages, 12 s of flings** | | | | |
| Late frames | 0–2 | 0 | 9–15 | 16–20 |
| Waiting at list end<br><sub>time at the end of the feed before the next page shows</sub> | 0–0.4 s | 0–0.2 s | 0–0.3 s | 1.7–3.1 s |

DrawnUI for Rust against Flutter in more detail, app start included: [DrawnUi.ListBench.Rust](https://github.com/DrawnUi/DrawnUi.ListBench.Rust).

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

The browser twin is live at [listbenchblazor.drawnui.net](https://listbenchblazor.drawnui.net) (Blazor WebAssembly, compiled ahead of time, rows cached on the GPU). Same app as the Rust and Flutter twins: same data, look, menu and Run benchmark header. Add `?bench=view&rows=uneven` to open a list directly, `?cache=Image` to compare row caches. `?bench=list|loadmore` runs a check hands-free (the list: 1 cold and 14 warm loads, then a 5-second scroll) and writes the results to the browser console as `LISTBENCH` lines.

```
dotnet build ListBench/ListBench.csproj -f net11.0-android -c Release -t:Install
adb shell am start -n com.drawnui.listbench/crc649b2b810a6bcb1f5f.MainActivity -e BENCH_AUTORUN drawn -e BENCH_ROWS uneven
adb logcat | grep LISTBENCH
```

- `BENCH_AUTORUN`: `native` or `drawn`
- `BENCH_ROWS`: `even` (default) or `uneven`
- `BENCH_CACHE`: DrawnUI row cache, `ImageDoubleBuffered` when not given; the results above use `Image`, the default of `dev/run-all.sh`

On iOS the same names go in as environment variables (`devicectl device process launch --environment-variables`). Without them the app opens a menu of the four lists.

`dev/run-all.sh [cache]` runs every check, one cold launch each, then opens the home screen with the results.

To build against a local DrawnUi checkout instead of NuGet: `-p:DrawnUiSource=C:/path/to/DrawnUi`.

## Links

- DrawnUI for .NET: [drawnui.net](https://drawnui.net), [repo](https://github.com/DrawnUi/DrawnUi.Net), [NuGet](https://www.nuget.org/packages/DrawnUi.Maui)
- DrawnUI for Rust: [repo](https://github.com/DrawnUi/DrawnUi.Rust), [crate](https://crates.io/crates/drawnui), [demo in your browser](https://hellorust.drawnui.net)
