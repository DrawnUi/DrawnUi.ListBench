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

Blackview BV8800 (90 Hz screen), Android, Release builds, DrawnUI rows cached as `Image`. Median of 5 runs (range in brackets), lower is better except frames drawn.

| | Flutter | DrawnUI for Rust | DrawnUI for .NET MAUI | MAUI CollectionView |
|---|---|---|---|---|
| **Endless feed, 50-row pages, 16 flings** | | | | |
| Rows of same height: frames drawn while moving | 773 | 927 | 749 | 492 |
| Rows of same height: late frames<br><sub>stutters: moments the picture froze for at least one refresh</sub> | 4 (2–6) | 0 (0–0) | 18 (14–20) | 11 (9–15) |
| Rows of same height: longest freeze | 22 ms | 11 ms | 76 ms | 120 ms |
| Rows of same height: waiting at list end<br><sub>time at the end of the feed before the next page shows</sub> | 2.06 s | 0.33 s | 0.44 s | 4.0 s |
| Rows of different heights: frames drawn while moving | 887 | 1035 | 958 | 622 |
| Rows of different heights: late frames | 6 (4–7) | 0 (0–0) | 21.5 (19–24) | 9 (8–16) |
| Rows of different heights: longest freeze | 22 ms | 11 ms | 93 ms | 120 ms |
| Rows of different heights: waiting at list end | 0.18 s | 0 s | 0 s | 2.98 s |
| **Rows of same height, scroll at constant speed** | | | | |
| Frames drawn (450 = every refresh)<br><sub>smoothness: 450 means a new picture on every screen refresh</sub> | all | all | 424 (415–434) | 389 (372–403) |
| Late frames | 5 (2–5) | 2 (1–2) | 8 (7–10) | 12 (9–14) |
| Slowest 1% of frames<br><sub>worst hitches: 11 ms looks smooth, 100 ms is a freeze you see</sub> | 22 ms | 11 ms | 22 ms | 98 ms |
| Longest freeze | 22 ms | 22 ms | 120 ms | 147 ms |
| Rows on screen after reload<br><sub>from new data to the first frame the display shows with rows</sub> | 50 ms | 37 ms | 45 ms | 34 ms |
| Memory (PSS) | 104 MB | 105 MB | 462 MB | 191 MB |
| **Rows of different heights, scroll at constant speed** | | | | |
| Frames drawn (450 = every refresh) | all | all | 437 (428–444) | 422 (418–431) |
| Late frames | 4 (1–5) | 2 (1–2) | 10 (6–11) | 8.5 (7–10) |
| Slowest 1% of frames | 11 ms | 11 ms | 22 ms | 49 ms |
| Longest freeze | 22 ms | 33 ms | 44 ms | 104 ms |
| Rows on screen after reload | 49 ms | 39 ms | 48 ms | 30 ms |
| Memory (PSS) | 104 MB | 171 MB | 471 MB | 207 MB |

DrawnUI for Rust against Flutter in more detail, app start included: [DrawnUi.ListBench.Rust](https://github.com/DrawnUi/DrawnUi.ListBench.Rust).

## Credit

The data generator, the row design and the four timed phases (JSON, LINQ, Dates, Bind) come from the "Virtual list (10k items)" benchmark page of the [HorusStudio Material Design Controls](https://github.com/HorusSoftwareUY/Maui.MaterialDesignControls) sample by Seba Cabrera. This app keeps them as they are and adds a DrawnUI list next to the native one, plus the measurements below.

## What is measured

Each run of a page:

- the four phases of the original benchmark, logged as `LISTBENCH result`;
- `LISTBENCH rows`: from the bind of the new items to the first frame that shows rows, on the platform's frame clock (CADisplayLink on iOS, Choreographer on Android).

After 1 cold run and 14 warm runs, one scroll of 20,000 points at constant speed over 5 seconds, driven from code once per frame through each list's own scroll call (`ScrollBy` on both: RecyclerView for CollectionView, `SkiaScroll` for DrawnUI). The app's own `LISTBENCH scroll` line adds its frame gaps on the app clock.

The results above are taken from outside the apps, the same way for all four lists and the twins: `dev/measure.sh` runs every check and reads the frames the phone actually showed from Android's compositor (`dumpsys SurfaceFlinger --latency`), and Chrome's own frame trace for web pages (`dev/measure/chrome.mjs`); `dev/measure/analyze.py` scores them.

- A late frame is a gap of more than 1.5 refreshes (16.7 ms at 90 Hz) between two frames on screen.
- Rows on screen after reload: from binding the new items to the first frame the display showed with rows (median of the 14 warm reloads).
- Endless feed: scored only while the list moves; every app gets the same 16 flings through Android's input system (`dev/fling`, one process for all flings of a run).
- 5 rounds, the apps in a different order each round, Do Not Disturb on, Chrome brought to the front before each page; battery, temperature and CPU limit are read before every run, and runs where the phone had capped its CPU, was hot or low on battery are left out.
- Memory: `dumpsys meminfo` PSS after the run.

```
dev/measure.sh 5 list-even,list-uneven,feed-even,feed-uneven maui-drawn,maui-native,rust,flutter
python dev/measure/analyze.py summary measure-out/results.jsonl
```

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
