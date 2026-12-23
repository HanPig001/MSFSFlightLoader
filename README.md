# MSFS Flight Loader

> A lightweight, standalone Windows 11 x64 loading progress overlay & stall diagnostic tool for **Microsoft Flight Simulator 2024** Free Flight.  
> 一款面向 **Microsoft Flight Simulator 2024** 自由飞行的独立轻量级顶部加载进度条与卡滞诊断工具（Windows 11 x64）。

[![.NET 8](https://img.shields.io/badge/.NET-8.0%20Windows%20x64-512BD4)](#requirements--运行要求)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![MSFS 2024](https://img.shields.io/badge/MSFS-2024%20SimConnect%20Flow%20API-0EA5E9)](#how-it-works--工作原理)

---

## Features / 核心特性

- **Zero Injection & Zero Core File Edits / 零注入、不改游戏文件**: Runs as an independent x64 WPF process communicating strictly through official MSFS 2024 SimConnect APIs.
- **Auto-Trigger on Free Flight Start / 自动触发不误报**: Starts automatically when you click **Start Flight** or press **Ctrl+Enter** on the World Map (`Cam=12`), and **never** falsely triggers during game boot or hangar aircraft previews.
- **Top-Center Click-Through HUD / 顶部穿透悬浮窗**: Compact translucent bar at the top of the MSFS 2024 monitor with `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` (mouse passes straight through, never steals focus, Per-Monitor V2 DPI aware).
- **6-Stage Progress + Hard Event Gates / 六阶段列表与官方事件硬门控**:
  1. `准备飞行` (Prepare Flight) — gated by `FlightLoaded` / `FLT_LOAD` (`≤ 11%` until confirmed)
  2. `加载飞机与涂装` (Load Aircraft & Livery) — gated by `AircraftLoaded` (`≤ 27%` until confirmed)
  3. `加载机场与导航数据` (Airport & Navdata) — anchored by `AircraftLoaded` & coordinate jump
  4. `生成地形与场景` (Terrain & Scenery Streaming) — gated by `Cam 32 → 30` / `FlightStart` (`≤ 71%` until streaming & WASM init finish)
  5. `同步天气与交通` (Weather & Traffic) — gated by `FlowEvent.FlightStart` (`≤ 85%`)
  6. `初始化驾驶舱` (Initialize Cockpit) — asymptotic cap at `98%` until verified cockpit entry
- **Honest Stall Diagnostics / 真实卡滞诊断**: Because hard event gates cap progress when a milestone never arrives, if an add-on WASM module or corrupted `layout.json` deadlocks the sim for > 45s, the overlay **stops honestly at the exact blocked stage** and switches to **`疑似卡滞`** showing the missing SimConnect event and current `CAMERA STATE`.
- **True Cockpit Entry → 100% → Auto-Hide / 精准进舱判定**: Uses a compound check (`FlightStart` + `RtcEnd` + `Sim == 1` + not ESC-paused + active aircraft camera excluding `Cam=30` walkaround & `Cam=16` RTC + advancing `SIMULATION TIME`), jumps to **100%**, holds for **2 seconds**, and fades out smoothly.
- **Adaptive Load Time Learning / 历史耗时自适应**: Remembers median recent load durations locally (`%LOCALAPPDATA%\MSFSFlightLoader\history.json`).
- **Auto Multi-Language UI / 自动多语言识别**: Automatically matches your Windows display language — **Simplified Chinese** (`zh-CN` / `zh-SG`), **Traditional Chinese** (`zh-TW` / `zh-HK` / `zh-MO`), and **English** for all other languages. Optional manual override via `--lang en`, `--lang zh-CN`, or `--lang zh-TW`.

---

## Requirements / 运行要求

1. **Windows 11 x64** (works best with MSFS 2024 in **Borderless Fullscreen** / **Windowed** mode).
2. **[.NET 8.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)** (already pre-installed on many systems).
3. **Official MSFS 2024 `SimConnect.dll` (x64)**:
   - Recommended: Install **MSFS 2024 SDK Core** (via MSFS 2024 Developer Mode → *Help → SDK Installer (Core)*, or to `C:\MSFS 2024 SDK` / `D:\MSFS 2024 SDK`). `MSFSFlightLoader.exe` automatically detects `MSFS2024_SDK` and `C:\`/`D:\`/`E:\MSFS 2024 SDK\SimConnect SDK\lib\SimConnect.dll`.
   - Alternatively, copy your official MSFS 2024 SDK `SimConnect.dll` into the same folder as `MSFSFlightLoader.exe`, or pass `--dll "path\to\SimConnect.dll"`.
   - *(Per the Microsoft MSFS SDK EULA, `SimConnect.dll` is not redistributed inside this repository.)*

---

## Quick Start / 快速上手

1. Download and extract `MSFSFlightLoader-v1.0.0-win-x64.zip` to any folder (no installation required).
2. Run **`MSFSFlightLoader.exe`** — it stays quietly in the Windows system tray and automatically matches your Windows UI language (English / 简体中文 / 繁體中文).
   - Right-click the tray icon to check connection status, click **Preview Top Overlay (6s)** / **“预览顶部悬浮窗 (6秒)”** to preview the bar without MSFS running, or exit cleanly.
   - Optional CLI flags: `--lang en|zh-CN|zh-TW` (override UI language), `--dll "path\to\SimConnect.dll"` (custom SDK DLL path), `--preview` (run 6s preview on launch).
3. Launch **MSFS 2024** and start a Free Flight (click **Start Flight** or press **Ctrl+Enter**).

### Optional: Auto-Launch with MSFS 2024 (`exe.xml`)

Add the following `<Launch.Addon>` block inside your MSFS 2024 `exe.xml` before `</SimBase.Document>`:

```xml
<Launch.Addon>
  <Name>MSFS Flight Loader</Name>
  <Disabled>False</Disabled>
  <ManualLoad>False</ManualLoad>
  <Path>D:\Tools\MSFSFlightLoader\MSFSFlightLoader.exe</Path>
</Launch.Addon>
```

---

## How It Works / 工作原理

MSFS 2024 does not expose an internal cloud-streaming percentage over SimConnect. **MSFS Flight Loader** combines:
- **Official MSFS 2024 Flow API** (`SimConnect_SubscribeToFlowEvent`: `FLT_LOAD`, `FLT_LOADED`, `FLIGHT_START`, `RTC_START`, `RTC_END`, `FLIGHT_END`, `BACK_TO_MAIN_MENU`),
- **Official System Events** (`FlightLoaded`, `AircraftLoaded`, `Sim`, `View`, `SimStart`, `SimStop`, `Pause_EX1`),
- **SimVar Telemetry** (`CAMERA STATE`, `SIMULATION TIME`, `SIM DISABLED`, `SIM ON GROUND`, `PLANE LATITUDE/LONGITUDE`, `TITLE`),
- **Passive Foreground Input Observer** (`Ctrl+Enter` and Start Flight click only when `FlightSimulator2024.exe` is active on `Cam=12` World Map).

See [FEASIBILITY_REPORT.md](FEASIBILITY_REPORT.md) and [DEVELOPMENT.md](DEVELOPMENT.md) for the complete technical analysis and empirical MSFS 2024 (`1.9.37.0`) event capture notes.

---

## Build From Source / 从源码编译

Requires **.NET 8 SDK (x64)**:

```powershell
dotnet build MSFSFlightLoader.sln -c Release
dotnet test MSFSFlightLoader.sln -c Release --no-build
```

### Project Layout

```text
MSFSFlightLoader/
├── MSFSFlightLoader.sln
├── README.md
├── LICENSE
├── CHANGELOG.md
├── FEASIBILITY_REPORT.md
├── DEVELOPMENT.md
└── src/
    ├── MSFSFlightLoader.Core/   # SimConnect x64 binding, Flow API, State Engine, Progress Estimator
    ├── MSFSFlightLoader.App/    # WPF x64 click-through top overlay + system tray host
    ├── MSFSFlightLoader.Probe/  # CLI SimConnect event & timing diagnostic probe
    └── MSFSFlightLoader.Tests/  # xUnit unit tests + real MSFS 2024 capture replay test
```

---

## Troubleshooting / 常见问题

- **Overlay does not appear over MSFS 2024**: Make sure MSFS 2024 display mode is **Fullscreen Borderless** or **Windowed** (not exclusive fullscreen).
- **Tray shows `SimConnect.dll 加载失败`**: Install MSFS 2024 SDK Core or copy `SimConnect.dll` next to `MSFSFlightLoader.exe`.
- **Stuck at `≤ 27%` or `≤ 71%` with `疑似卡滞` badge**: This means MSFS 2024 itself has not advanced past aircraft/WASM initialization. Check `%APPDATA%\Microsoft Flight Simulator 2024\WASM\` and verify your add-on aircraft's `layout.json` is up to date (especially after manual Navigraph/AIRAC updates).
- **Stays at `98%` (`等待进舱`) at a parking gate**: MSFS 2024 spawns cold & dark flights in Walkaround mode (`Cam=30`); press `Shift+C` to enter the cockpit and the bar will jump to `100%` and auto-hide.
