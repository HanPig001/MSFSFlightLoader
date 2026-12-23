# Changelog

All notable changes to **MSFS Flight Loader** are documented here.

## [1.0.0] - 2026-12-23

### Added
- **Standalone Windows 11 x64 WPF Overlay** (`MSFSFlightLoader.exe`): Zero game-file modifications, zero DLL/UI injection, click-through (`WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), zero focus stealing, Per-Monitor V2 DPI awareness, and automatic positioning on the monitor hosting MSFS 2024.
- **Native MSFS 2024 SimConnect Flow API + System Events Monitor**: Direct x64 binding for `SimConnect_SubscribeToFlowEvent` (`FLT_LOAD`, `FLT_LOADED`, `FLIGHT_START`, `RTC_START`, `RTC_END`, `FLIGHT_END`, `BACK_TO_MAIN_MENU`), System Events (`FlightLoaded`, `AircraftLoaded`, `Sim`, `View`, `SimStart`, `SimStop`, `Pause_EX1`), and SimVar telemetry (`CAMERA STATE`, `SIMULATION TIME`, `SIM DISABLED`, `SIM ON GROUND`, `PLANE LATITUDE/LONGITUDE`, `TITLE`).
- **6-Stage Loading State Machine & Hard Event Gate Ceilings**:
  - Stages: 准备飞行 → 加载飞机与涂装 → 加载机场与导航数据 → 生成地形与场景 → 同步天气与交通 → 初始化驾驶舱.
  - Strict hard event gates prevent elapsed time from falsely climbing to 98% if the simulator hangs in an earlier stage (e.g., WASM initialization deadlock).
  - Automatic stall warning badge (`疑似卡滞`) after 45 seconds without a new SimConnect milestone, reporting the exact missing milestone and current `CAMERA STATE`.
- **Compound Cockpit-Entry Verification**: Distinguishes World Map (`Cam=12`), Loading (`Cam=32/35`), Walkaround (`Cam=30`), RTC cinematic (`Cam=16`), and ESC Pause (`PauseEx1 & 0x08`) from active cockpit/flight entry; switches to `100%`, holds for **2 seconds**, then smoothly fades out.
- **Adaptive Historical Duration Estimator**: Learns median Free Flight load duration across sessions (`%LOCALAPPDATA%\MSFSFlightLoader\history.json`) with strictly monotonic progress.
- **Automatic Multi-Language UI**: Detects Windows UI language automatically (`zh-CN`/`zh-SG` → Simplified Chinese, `zh-TW`/`zh-HK`/`zh-MO` → Traditional Chinese, all others → English), with optional `--lang en|zh-CN|zh-TW` CLI override.
- **System Tray Controls**: Live connection status, 6-second offline overlay preview, quick access to data folder, and single-instance protection.
- **Diagnostic Probe (`MSFSFlightLoader.Probe`) & xUnit Test Suite**: 37 automated unit, localization, and live-capture replay tests.
