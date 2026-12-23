# MSFS Flight Loader V1.0 — 开发日志 (DEVELOPMENT.md)

## 阶段总览

- [x] **阶段 0：环境审计与技术可行性报告**（2026-12-23）
- [x] **第一步：研究官方 SDK，建立最小 SimConnect 测试程序（`MSFSFlightLoader.Probe`）**（2026-12-23）
- [x] **第二步：MSFS 2024 实机抓包验证官方事件与遥测触发时序**（2026-12-23）
- [x] **第三步：设计并实现六阶段状态机（`LoadingStateEngine`）**（2026-12-23）
- [x] **第四步：完成单调进度估算算法（`ProgressEstimator`）与 100% 保持 2 秒自动淡出**（2026-12-23）
- [x] **第五步：完成 Windows 11 x64 WPF 顶部穿透悬浮窗（`MSFSFlightLoader.App`）**（2026-12-23）
- [x] **第六步**：在 MSFS 2024 中实机完整验收并打包 GitHub / Flightsim.to V1.0.0 发布包（2026-12-23）

---

## 阶段 0 & 第一步记录（2026-12-23）

- 安装 `.NET 8 SDK 8.0.428 (x64)` 与官方 `MSFS 2024 SDK Core 1.8.3`（`D:\MSFS 2024 SDK\`）。
- 对照官方 `SimConnect.h` 逐项验证 `SIMCONNECT_RECV_ID_FLOW_EVENT = 39`、`SIMCONNECT_FLOW_EVENT`（0–16）、`SIMCONNECT_RECV_FLOW_EVENT`（272 B）和单参 `SimConnect_SubscribeToFlowEvent(HANDLE)`。
- `MSFSFlightLoader.Probe.exe` 实测加载 `OfficialSdk=True, HasFlowApi=True`。

---

## 第二步记录：MSFS 2024 实机抓包验证结果（2026-12-23）

- **样本日志**：`src/MSFSFlightLoader.Tests/Fixtures/probe-20261223-203818.jsonl`（289 条记录，覆盖启动进主菜单、菜单换机、停机位冷舱自由飞行 #1、跑道自由飞行 #2 及退出）。
- **关键实测发现**：
  1. **启动与主菜单零误触发依据**：启动阶段 `Cam` 经 `0 → 11 → 32 → 35 → 12`（世界地图），菜单切换机型会触发 `TeleportStart/Done` 与 `AircraftLoaded`（均在 `Cam=12` 下），**但不会触发 `FlightLoaded(CustomFlight.FLT)` 或 `FlowEvent.FltLoad(apron/runway/CustomFlight.FLT)`**。
  2. **自由飞行 #1（停机位冷舱 + 鼠标点击 Start Flight，总计约 40.3 秒）**：
     - `20:45:37.956`：左键点击 Start Flight（`Norm=(0.641, 0.949)`）
     - `20:45:41.197`（`+3.2s`）：`FlightLoaded(CustomFlight.FLT)` + `FltLoad/Loaded(apron.flt)` + `FltLoad/Loaded(CustomFlight.FLT)` + `TeleportStart/Done`
     - `20:45:45.615`（`+7.7s`）：进入 `Cam=32`（世界与地形流式加载）
     - `20:45:47.692`（`+9.7s`）：`AircraftLoaded`（A320neo V2）
     - `20:46:02.751`（`+24.8s`）：`Cam=32 → Cam=30`（流式场景完成，拉近/预备）
     - `20:46:09.414`（`+31.5s`）：`FlowEvent.FlightStart` + `FltLoad/Loaded(apron.flt)` + `RtcStart`
     - `20:46:10.777`（`+32.8s`）：`RtcEnd`（仍在 `Cam=30` 走查模式，尚未进入驾驶舱）
     - `20:46:18.172`（`+40.2s`）：按 `Shift+C` 进驾驶舱 → `View Data=2` + `Cam=2` + `SimTime` 递增！
  3. **自由飞行 #2（跑道启动，总计约 21.0 秒）**：
     - `20:46:26.275`：`FlightLoaded(CustomFlight.FLT)` + `FltLoad/Loaded(runway.flt & CustomFlight.FLT)`
     - `20:46:32.296`：`AircraftLoaded`
     - `20:46:38.845`：`Cam=32 → Cam=30`
     - `20:46:45.413`：`FlightStart` + `RtcStart`（`Cam=16` 入场镜头）
     - `20:46:46.860`：`TeleportStart/Done` + `FltLoad/Loaded(runway.flt)` + `RtcEnd` → `Cam=3` + `SimTime` 递增（实机沿用上次外部视角）。
  4. **退出与暂停特征**：`Pause_EX1` 中 `0x01` 在加载帧频繁抖动（非菜单暂停），`0x08` 为 ESC 菜单暂停；退出至主菜单触发 `FlowEvent.FlightEnd` → `Cam=35 → Cam=12`。

---

## 第三步 & 第四步记录：六阶段状态机与单调估算引擎（2026-12-23）

### 核心实现
- `src/MSFSFlightLoader.Core/StateMachine/LoadingModels.cs` & `LoadingStateEngine.cs`：
  - 仅在 `Cam == 12`（世界地图）时接受 `Ctrl+Enter` / 底部 Start Flight 区域点击进入 `PendingStart`（6 秒超时无 SimConnect 确认自动取消，杜绝误触发）；`FlightLoaded` / `FlowEvent.FltLoad` 确认后无缝延续计时。
  - 官方锚点映射：阶段 1（`PendingStart`/`FlightLoaded`/`FltLoad`）→ 阶段 2（`SimStart`）→ 阶段 3（`AircraftLoaded`/坐标跳变）→ 阶段 4（`Cam == 32`）→ 阶段 5（`Cam 32 → 30`）→ 阶段 6（`FlightStart`/`RtcStart`/`RtcEnd`）。
  - **进入驾驶舱组合判定**：`FlightLoaded` + `FlightStart` + `(!RtcStart || RtcEnd)` + `Sim == 1` + `!SimDisabled` + 非 ESC 暂停（`(PauseEx1 & 0x08) == 0`）+ 有效航空器视角（`Cam == 2` 驾驶舱，或 `RtcEnd` 后 `Cam == 3`；严格排除 `Cam == 30` 走查、`16` RTC、`32/35` 加载、`12` 菜单）+ `SimTime` 递增且稳定持续 `≥ 350ms`。
  - 修复 `ForegroundInputMonitor.cs` 直接跟踪 `VK_LCONTROL` / `VK_RCONTROL` 状态，提升 `Ctrl+Enter` 识别可靠性。
- `src/MSFSFlightLoader.Core/Estimation/ProgressEstimator.cs`：
  - 严格单调递增，阶段 6 渐近上限 **98%**，仅在进舱校验通过后跳至 **100%**；保持 **2.0 秒** 后经 **500ms** 平滑淡出并隐藏；支持历史完成耗时中位数自适应（限制 15s–180s）。

### 编译与测试验证
- `dotnet build MSFSFlightLoader.sln -c Debug` / `-c Release`：**0 警告，0 错误**。
- `dotnet test`（13 项 xUnit 测试）：**13 / 13 全部通过**，其中 `LiveCaptureReplay_VerifiesZeroBootFalseTrigger_BothFlights_Monotonicity_AndAutoHide` 直接回放了第二步真实抓包日志 `probe-20261223-203818.jsonl`，验证：
  - 开屏与菜单换机 **0 误触发**；
  - 停机位冷舱在走查模式（`Cam=30`）不提前跳 100%，进驾驶舱（`Cam=2`）后精准完成；
  - 跑道启动在 RTC（`Cam=16`）后精准完成；
  - 全程严格单调、经历全部 6 个阶段、2 秒保持 + 500ms 淡出复位、历史耗时自动更新。

---

## 第五步记录：WPF 顶部穿透悬浮窗（2026-12-23）

### 核心实现
- `src/MSFSFlightLoader.App/`（输出 `MSFSFlightLoader.exe`，`.NET 8 x64`，`PerMonitorV2` DPI 感知）：
  - `OverlayWindow.xaml` / `OverlayWindow.xaml.cs`：顶部居中紧凑航空风格卡片（宽 660 DIP），显示估算百分比、渐变进度条、当前阶段、实时状态副标题、3×2 六阶段列表（已完成 `✓` / 进行中 `●` / 待进行 `○`）、已用时间与预计耗时；进舱完成切换绿色 100% 样式，2 秒后淡出隐藏。
  - `OverlayWin32.cs`：`WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` 实现真正鼠标穿透与零焦点抢占；自动识别 `FlightSimulator2024` 所在显示器与 Per-Monitor V2 DPI 缩放并顶部居中定位。
  - `App.xaml.cs` & `HistoryStore.cs`：单实例互斥锁、系统托盘图标（显示连接状态、支持 6 秒离线预览、打开数据目录、安全退出）、持久化历史耗时到 `%LOCALAPPDATA%\MSFSFlightLoader\history.json`。

### 编译与测试验证
- Debug & Release (`x64`) 编译：**0 警告，0 错误**。
- Release 全量 xUnit 测试：**13 / 13 通过**。
- WPF 悬浮窗 `--preview-once` 实机冒烟测试：**通过**（正常渲染 6 阶段 → 100% 保持 2 秒 → 淡出自动退出，`ExitCode=0`）。

---

## V1.0.1 诊断增强（事件门控天花板 + 卡滞警告，2026-12-23）

### 背景与改进
针对 iFly 737 MAX 8 因 `layout.json` 失配导致 `iFly737-MAX.wasm` 死锁在 `Initialising` 时、纯时间估算会一路涨到 `98%` 造成误判的问题，引入**官方事件硬门控天花板（Hard Gate Ceilings）**：
- `PendingStart`（未收 `FlightLoaded`）：封顶阶段 1（`≤ 11%`）
- 未收 `AircraftLoaded`：封顶阶段 2（`≤ 27%`）
- `Cam=32` 且未达 `Cam=30` / `FlightStart`：封顶阶段 4（`≤ 71%`），绝不虚假进入阶段 5/6 或 `98%`
- `Cam=30` 且未收 `FlightStart`：封顶阶段 5（`≤ 85%`）
- 仅在收到 `FlightStart` 后才允许进入阶段 6（`86%–98%`）
- 超过 `45s` 未收到新官方里程碑（且非停机位走查态）时，右上角徽章切换红色 **`疑似卡滞`** 并在页脚显示具体卡住的等待事件与当前 `Cam` 值。

---

## 多语言自动适配（EN / 简体中文 / 繁體中文，2026-12-23）

### 核心实现
- 新增 `src/MSFSFlightLoader.Core/Localization/AppStrings.cs`（零外部依赖）：
  - 启动时自动读取 Windows UI 语言（`CultureInfo.CurrentUICulture`）：
    - `zh-CN` / `zh-SG` / `zh-Hans` → **简体中文**
    - `zh-TW` / `zh-HK` / `zh-MO` / `zh-Hant` → **繁體中文**
    - 其他所有系统语言 → **English**
  - 支持命令行可选覆盖：`--lang en` / `--lang zh-CN` / `--lang zh-TW`。
- `LoadingStateEngine`、`OverlayWindow`、系统托盘菜单与预览模式全面接入 `AppStrings`，确保状态副标题、六阶段名称、徽章、卡滞诊断和托盘提示完全随语言切换。
- 新增 `src/MSFSFlightLoader.Tests/LocalizationTests.cs` 覆盖全部区域码映射、英文零中文字符校验及简/繁中文渲染校验。
- 验证结果：Debug/Release 编译 **0 警告，0 错误**，xUnit 测试 **37 / 37 全部通过**，实机 `--preview-once --lang en` / `--lang zh-TW` 冒烟验证通过。
