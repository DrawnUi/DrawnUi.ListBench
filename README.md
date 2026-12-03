# DrawnUi.ListBench

Benchmark app: 10,000 rows in a .NET MAUI app, once in a DrawnUI list and once in a MAUI `CollectionView`, with the same data, look and view model. Rows of same height and rows of different heights (a bio of 1 to 4 lines). For internal use and anyone interested in measuring lists on a phone.

One of three twin apps running the same benchmark:

| App | Built with | Repo |
|---|---|---|
| .NET MAUI | DrawnUI for .NET list and MAUI `CollectionView` in one app | this repo |
| DrawnUI for Rust | `drawnui` crate, Skia, Vulkan | [DrawnUi.ListBench.Rust](https://github.com/DrawnUi/DrawnUi.ListBench.Rust) |
| Flutter | Flutter 3.50 `ListView.builder` | [DrawnUi.ListBench.Flutter](https://github.com/DrawnUi/DrawnUi.ListBench.Flutter) |

Same data, row design and size, header and checks in all three. This repo also holds the measuring script all three use (`dev/measure.sh`).

## What the app does

Each run of a page:

- the four timed phases of the original benchmark (JSON, LINQ, Dates, Bind), logged as `LISTBENCH result`;
- `LISTBENCH rows`: from the bind of the new items to the first frame that shows rows, on the platform's frame clock (CADisplayLink on iOS, Choreographer on Android).

After 1 cold run and 14 warm runs: one scroll of 20,000 points at constant speed over 5 seconds, driven from code once per frame through each list's own scroll call (`ScrollBy`: RecyclerView for CollectionView, `SkiaScroll` for DrawnUI). The app's own `LISTBENCH scroll` line adds its frame gaps on the app clock.

Endless feed: 50-row pages, next page asked 20 rows before the end, 800 ms of simulated network.

## Measuring

`dev/measure.sh` measures from outside the apps, the same way for every app: it reads the frames the phone showed from Android's compositor (`dumpsys SurfaceFlinger --latency`), and Chrome's own frame trace for web pages (`dev/measure/chrome.mjs`). `dev/measure/analyze.py` scores them.

- Late frame: a gap of more than 1.5 refreshes between two frames on screen.
- Rows on screen after reload: from binding the new items to the first frame the display showed with rows (median of the 14 warm reloads).
- Endless feed: scored only while the list moves; every app gets the same 16 flings through Android's input system (`dev/fling`, one process for all flings of a run).
- Rounds with the apps in a different order each round, Do Not Disturb on, Chrome brought to the front before each page; battery, temperature and CPU limit read before every run, runs on a capped CPU, a hot phone or a low battery left out.
- Memory: `dumpsys meminfo` PSS after the run.

```
dev/measure.sh 5 list-even,list-uneven,feed-even,feed-uneven maui-drawn,maui-native,rust,flutter
python dev/measure/analyze.py summary measure-out/results.jsonl
```

`CACHE=<type>` picks the DrawnUI row cache for the run (`Image` by default). Use the median of several runs, never a single frame.

## Build and run

Needs the .NET 11 SDK with the MAUI workload (`dotnet workload install maui`) and the Android SDK. DrawnUI comes from NuGet (`DrawnUi.Maui`; `DrawnUi.Blazor.Wasm` for the browser twin in `ListBench.Web`).

```
dotnet build ListBench/ListBench.csproj -f net11.0-android -c Release -t:Install
adb shell am start -n com.drawnui.listbench/crc649b2b810a6bcb1f5f.MainActivity -e BENCH_AUTORUN drawn -e BENCH_ROWS uneven
adb logcat | grep LISTBENCH
```

- `BENCH_AUTORUN`: `native`, `drawn`, `loadmore-native` or `loadmore-drawn`
- `BENCH_ROWS`: `even` (default) or `uneven`
- `BENCH_CACHE`: DrawnUI row cache, `ImageDoubleBuffered` when not given

On iOS the same names go in as environment variables (`devicectl device process launch --environment-variables`). Without them the app opens a menu of the four lists. `dev/run-all.sh [cache]` runs every check, one cold launch each.

Other DrawnUI versions: `-p:DrawnUiVersion=x`; a local DrawnUi checkout instead of NuGet: `-p:DrawnUiSource=C:/path/to/DrawnUi`.

Browser twin (`ListBench.Web`, Blazor WebAssembly): live at [listbenchblazor.drawnui.net](https://listbenchblazor.drawnui.net). `?bench=view&rows=uneven` opens a list, `?cache=Image` picks the row cache, `?bench=list|loadmore` runs a check hands-free and writes `LISTBENCH` lines to the browser console.

## Credit

Data generator, row design and the four timed phases come from the "Virtual list (10k items)" page of the [HorusStudio Material Design Controls](https://github.com/HorusSoftwareUY/Maui.MaterialDesignControls) sample by Seba Cabrera. This app keeps them as they are and adds a DrawnUI list next to the native one.

## Links

- DrawnUI for .NET: [drawnui.net](https://drawnui.net), [repo](https://github.com/DrawnUi/DrawnUi.Net), [NuGet](https://www.nuget.org/packages/DrawnUi.Maui)
- DrawnUI for Rust: [repo](https://github.com/DrawnUi/DrawnUi.Rust), [crate](https://crates.io/crates/drawnui)
