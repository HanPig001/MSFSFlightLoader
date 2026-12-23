# Flightsim.to Upload Copy / 上传文案参考

## Suggested Metadata
- **Title**: `MSFS Flight Loader — Free Flight Loading Progress Bar & Stall Diagnostics (MSFS 2024)`
- **Category**: `Utilities` / `External Tools`
- **Compatibility**: `Microsoft Flight Simulator 2024`
- **Version**: `1.0.0`
- **Tags**: `msfs 2024`, `loading bar`, `progress bar`, `overlay`, `simconnect`, `flow api`, `utility`, `free flight`, `diagnostics`

---

## Short Summary (Flightsim.to Summary Box)
A lightweight, standalone Windows 11 x64 top overlay for MSFS 2024 Free Flight that shows a 6-stage loading progress bar, elapsed time, honest event-gated stall diagnostics, and auto-hides 2 seconds after you truly enter the cockpit — zero core file edits, zero injection.

---

## Full Description (Copy & Paste to Flightsim.to)

### Overview
Tired of staring at MSFS 2024's spinning circle after clicking **Start Flight** with no idea how long it has been loading — or whether an add-on WASM gauge has frozen?

**MSFS Flight Loader** is an independent, external Windows 11 x64 utility built with **.NET 8 + WPF + official MSFS 2024 SimConnect Flow API**. It modifies **zero** simulator files, injects nothing into the game process, never steals focus, and lets all mouse clicks pass straight through.

### What It Shows
From the moment you click **Start Flight** or press **Ctrl+Enter** on the World Map until you truly enter the cockpit, a sleek compact bar at the top-center of your MSFS monitor displays:
1. **Estimated Percentage & Smooth Progress Bar** (strictly monotonic, adaptive to your PC's historical load speed)
2. **Current Loading Stage** & live SimConnect milestone status
3. **Six-Stage Checklist** (`✓` Completed / `●` In Progress / `○` Pending):
   - Prepare Flight (`准备飞行`)
   - Load Aircraft & Livery (`加载飞机与涂装`)
   - Load Airport & Navdata (`加载机场与导航数据`)
   - Build Terrain & Scenery (`生成地形与场景`)
   - Sync Weather & Traffic (`同步天气与交通`)
   - Initialize Cockpit (`初始化驾驶舱`)
4. **Elapsed Time** (`MM:SS`) & estimated total duration
5. **True Cockpit Entry → 100% → Auto-Hide**: Detects actual cockpit entry using compound SimConnect conditions (Flow API `FLIGHT_START` + `RTC_END` + `Sim` running + active aircraft camera excluding Walkaround `Cam=30` and RTC `Cam=16` + advancing `SIMULATION TIME`), displays **100%** for **2 seconds**, and fades out smoothly.
6. **Automatic Multi-Language UI**: Automatically displays in **English**, **Simplified Chinese (简体中文)**, or **Traditional Chinese (繁體中文)** based on your Windows display language (with optional `--lang en|zh-CN|zh-TW` override).

### Built-In Stall Diagnostics (Honest Hard Event Gates!)
Unlike fake time-only bars that silently climb to 98% even when the sim has hung, MSFS Flight Loader enforces **official SimConnect event gates**:
- Won't cross **27%** until `AircraftLoaded` fires;
- Won't cross **71%** while stuck in `Cam=32` streaming/WASM initialization;
- Won't cross **85%** until `FLIGHT_START` fires.

If no new milestone arrives for **45 seconds**, it flags **`疑似卡滞` (Possible Stall)** with the exact missing milestone and current `CAMERA STATE` — helping you immediately spot deadlocked WASM modules or out-of-sync `layout.json` files.

### Requirements
- **Windows 11 (x64)** & **MSFS 2024** (Borderless Fullscreen or Windowed mode)
- **.NET 8.0 Desktop Runtime (x64)**
- **Official MSFS 2024 `SimConnect.dll`**: Automatically detected if you have **MSFS 2024 SDK Core** installed (on `C:`, `D:`, or `E:`), OR simply place a copy of your MSFS 2024 SDK `SimConnect.dll` next to `MSFSFlightLoader.exe`. *(Per Microsoft's SDK EULA, `SimConnect.dll` is not bundled in this download.)*

### Installation & Usage
1. Extract the ZIP anywhere (do **NOT** put it in your `Community` folder — it is a standalone external app).
2. Double-click **`MSFSFlightLoader.exe`**. It sits quietly in the Windows system tray.
   - Right-click the tray icon to preview the overlay for 6 seconds, view connection status, or exit.
3. Launch MSFS 2024 and fly! *(Optional `exe.xml` auto-launch snippet is included in `README_Install.txt`.)*

---

### 中文简介
面向 **MSFS 2024 自由飞行**的独立顶部加载进度条与卡滞诊断工具（C# / .NET 8 / WPF / x64）：
- 不修改游戏核心文件、不注入游戏进程、不抢焦点、全程鼠标穿透、支持多屏与高 DPI；
- 点击 **Start Flight** 或按 **Ctrl+Enter** 自动触发，开屏及主菜单换机 **0 误触发**；
- 内置官方 **Flow API + 系统事件硬门控**：不会在游戏卡死时虚假涨到 98%，超过 45 秒无里程碑自动标红提示卡在哪一步；
- 停机位冷舱走查模式（`Cam=30`）不提前完成，真正进入驾驶舱后显示 **100%**，保持 **2 秒**后自动淡出隐藏；
- 自动识别 Windows 系统语言（简体中文 / 繁體中文 / English），并支持 `--lang en|zh-CN|zh-TW` 手动覆盖。
- **注意**：本工具为独立外部程序，**请勿放入 Community 文件夹**，解压到任意目录直接运行 `MSFSFlightLoader.exe` 即可（需已安装 .NET 8 Desktop Runtime x64 及官方 MSFS 2024 SDK 的 `SimConnect.dll`）。
