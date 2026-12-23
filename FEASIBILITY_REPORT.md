# MSFS Flight Loader V1.0 — 技术可行性报告

> 日期：2026-12-23  
> 目标平台：Windows 11 x64 / .NET 8 / WPF / Microsoft Flight Simulator 2024 (`1.9.37.0`)

---

## 1. 结论摘要

**总体结论：技术上可行，且独立外部进程（C# + .NET 8 + WPF + SimConnect）显著优于游戏内 HTML/JS 覆盖方案。**

此前测试的游戏内 `hanpig-flight-load-status` 方案之所以出现“刚进游戏就开始跑进度条、按 Fly/进入驾驶舱后毫无反应”，根因在于：
1. MSFS 2024 的 `Global/transition.html` 不仅用于自由飞行，也会在游戏启动与主菜单过渡中触发 `SetupTransition`；
2. 游戏内 `Global/mainUi.html` 与 `Global/transition.html` 无法直接读取 `CAMERA STATE`、`SIMULATION TIME`、`Sim` 等核心仿真状态，因此无法可靠区分主菜单、空中拉近动画、走查模式（Walkaround）和真正进入驾驶舱。

转为**独立 x64 进程**后，不修改任何模拟器核心文件、不注入游戏进程，可直接消费官方 SimConnect 事件与 SimVars，并借助 Windows 11 无焦点穿透 WPF 顶层窗口实现稳定叠加显示。

---

## 2. 本机环境审计结果（实测）

| 项目 | 现状 | 影响与处理建议 |
|---|---|---|
| OS & 架构 | Windows 11 x64 | 满足要求 |
| MSFS 2024 | Steam 版 `1.9.37.0`，`UserCfg.opt` 为 `Windowed 1` + `FullscreenBorderless 1` | **非常利好**：无边框全屏模式天然支持 WPF 顶层透明窗口叠加，无需 DirectX Hook |
| .NET 8 Runtime | 已安装 `Microsoft.NETCore.App 8.0.31` & `Microsoft.WindowsDesktop.App 8.0.31` (x64) | 运行时已就绪 |
| **.NET 8 SDK** | **未安装**（`dotnet --list-sdks` 为空；无 Visual Studio / MSBuild） | **构建前置缺口**：需安装 .NET 8 SDK (x64)，本机已有 `winget`，可直接安装 |
| **MSFS 2024 SDK** | **未安装**（`C:\MSFS 2024 SDK` 不存在） | **Flow API 前置缺口**：未找到官方 `Microsoft.FlightSimulator.SimConnect.dll` 与官方 `SimConnect.dll` |
| 第三方传统 `SimConnect.dll` | 经 PE 导出表实测（仅 111 个导出函数），**不包含** `SimConnect_SubscribeToFlowEvent` / `SimConnect_UnsubscribeToFlowEvent` | 仅支持传统 SimConnect API；必须使用 MSFS 2024 官方 SDK 才能启用 Flow API |
| 游戏内旧 HTML 插件 | Community 目录下旧版 HTML/JS 覆盖插件 | 建议移除或禁用，避免与独立悬浮窗重叠干扰 |

> 说明：游戏安装目录下存在 `SimConnect_internal.dll`（导出含 Flow API），但属于模拟器内部运行库，**不符合**“优先使用官方 SDK 分发库”的工程原则；正式方案应使用 MSFS 2024 官方 SDK（`SimConnect SDK\lib\SimConnect.dll` 及 `lib\managed\Microsoft.FlightSimulator.SimConnect.dll`）。

---

## 3. MSFS 2024 官方 SimConnect API 能力分析

### 3.1 Flow API（MSFS 2024 新增，需官方 MSFS 2024 SDK）
- **接口**：`SimConnect_SubscribeToFlowEvent` / `SimConnect_UnsubscribeToFlowEvent`，派发结构 `SIMCONNECT_RECV_FLOW_EVENT`。
- **关键事件**：
  - `SIMCONNECT_FLOW_EVENT_FLT_LOAD`：开始加载 `.flt` 飞行文件；
  - `SIMCONNECT_FLOW_EVENT_FLT_LOADED`：`.flt` 飞行文件加载完成；
  - `SIMCONNECT_FLOW_EVENT_FLIGHT_START`：飞行会话正式启动；
  - 以及 `BackOnTrack` / `Teleport` / `FlightEnd` 等生命周期事件。
- **待第二步实测核验项**：在自由飞行中（区分**跑道热启动**与**停机位冷舱 + Walkaround**两种场景），上述事件相对于点击 `Start Flight`、空中拉近动画、点击 `Ready to Fly` 和 `Shift+C` 进入驾驶舱的精确时间顺序必须在 MSFS 2024 中抓包实测，不可凭文档臆测。

### 3.2 System Events（传统核心系统事件）
- `FlightLoaded`：返回 `.FLT` 路径（可明确区分 `MainMenu.FLT` 与实际自由飞行 `.FLT`，彻底杜绝“刚开游戏进主菜单就误触发”）。
- `AircraftLoaded`：返回当前加载的飞机配置文件路径（用于锚定机型加载阶段；注意 MSFS 2024 流式飞机可能返回 VFS 路径，且同机型重复开飞时可能跳过或瞬间完成）。
- `Sim` / `SimStart` / `SimStop`：指示仿真循环是否处于运行状态（`1` 运行 / `0` 停止）。
- `Pause_EX1`：位掩码区分常规暂停、菜单暂停、Active Pause 等状态。
- `View` / `1sec` / `6Hz`：视图切换通知与周期心跳（注：在 MSFS 2024 中 `View` 通知与 `CAMERA STATE` SimVar 行为存在差异，需以第二步实测为准）。

### 3.3 关键 SimVars（用于精确判断进入驾驶舱与状态去抖）
- `CAMERA STATE`（Number）：
  - `2` = 虚拟驾驶舱视角（Cockpit）；
  - `3` = 外部追尾视角；
  - `32` = 主菜单 / 菜单过渡态（MSFS 2024 实测常见值，且 ESC 恢复时可能短暂闪烁）；
  - `33–36` = 走查模式（Walkaround）/ 角色控制 / 内部过渡态（MSFS 2024 扩展值）。
- `SIMULATION TIME` / `ABSOLUTE TIME`：用于验证仿真时钟是否**真正向前推进**（`Δt > 0`），避免在加载画面冻结帧里误判为已进舱。
- `SIM DISABLED`、`SIM ON GROUND`、`PLANE LATITUDE`、`PLANE LONGITUDE`、`TITLE`：辅助确认用户航空器已实例化并定位到目标机场。

---

## 4. 六大加载阶段可行性矩阵（官方事件判定 vs 估算）

MSFS 2024 采用云端流式资产架构，**官方 SimConnect 不暴露任何引擎内部真实百分比**（`Report-loading.toml` 里的 `[LoadingInfo]` 仅在卡死/崩溃转储时写入，非实时接口）。因此本项目严格遵循“**事件驱动阶段锚点 + 单调平滑估算，绝不伪造真实百分比**”原则：

| 阶段 | 名称 | 判定方式 | 可用官方事件 / 变量 | 估算与状态机策略 |
|---|---|---|---|---|
| **阶段 1** | **准备飞行** | **可由事件锚定起点**，阶段内进度估算（`2%–10%`） | • `Ctrl+Enter`（仅 MSFS 前台且主菜单空闲态时捕获）<br>• `SIMCONNECT_FLOW_EVENT_FLT_LOAD`<br>• `FlightLoaded`（路径由 `MainMenu.FLT` 切出） | 点击 `Start Flight` 无独立 SimConnect 按钮事件：`Ctrl+Enter` 可零延迟触发；鼠标点击以 `FLT_LOAD` / `FlightLoaded` 为主触发（可靠无误报），绝不在启动进 `MainMenu.FLT` 时触发。 |
| **阶段 2** | **加载飞机与涂装** | **可由官方事件锚定**，比例估算（`10%–28%`） | • `AircraftLoaded`<br>• `TITLE` 变更 | 收到 `AircraftLoaded` 后立即将阶段推进至 ≥ 阶段 2；若同机型复用导致未重复触发，则随时间/后续事件平滑推进，进度严格单调不倒退。 |
| **阶段 3** | **加载机场与导航数据** | **只能估算**（有弱坐标信号，区间 `28%–48%`） | • 无专用官方“机场/导航加载完成”事件<br>• 弱辅助：`PLANE LATITUDE` / `LONGITUDE` 发生有效跳变 | 按阶段权重随耗时平滑估算；若坐标有效更新，可提前锚定推进至阶段 3，不回退。 |
| **阶段 4** | **生成地形与场景** | **只能估算**（核心流式耗时段，区间 `48%–72%`） | • 无官方云流式地形/摄影测量百分比<br>• 参考锚点：`FLT_LOADED`（具体落点由第二步实测标定） | 分配最高权重；结合本机历史自由飞行总耗时（中位数自适应）动态校准推进速度。 |
| **阶段 5** | **同步天气与交通** | **只能估算**（区间 `72%–86%`） | • 无官方“天气/交通同步完成”事件<br>• 弱辅助：环境 SimVar 就绪、`FLT_LOADED` 已达 | 在 `FLT_LOADED` 之后或按时间权重平滑进入；若未收到前置事件亦不倒退。 |
| **阶段 6** | **初始化驾驶舱 → 进入驾驶舱（100%）** | **阶段内估算（`86%–98%` 渐近封顶）；“真正进入驾驶舱”可由官方组合条件精准判定！** | • `FLIGHT_START` / `FlightLoaded`（非 `MainMenu.FLT`）<br>• `Sim == 1` 且 `SIM DISABLED == 0`<br>• `Pause_EX1` 非菜单暂停<br>• `CAMERA STATE == 2`（排除 `32` 及 `33–36` 走查/过渡）持续稳定 ≥ `600ms`<br>• `SIMULATION TIME` 连续递增（`Δt > 0`） | 到达阶段 6 后渐近趋近 **98%**（永不自动到达 100%）。仅当上述**组合条件全部满足且防抖通过**，才判定“真正进入驾驶舱”：立即显示 **100%**、六阶段全部完成、冻结用时、保持 **约 2 秒**后平滑淡出隐藏。 |

### 特别边界说明：冷舱走查模式（Walkaround）与 Ready to Fly
- MSFS 2024 自由飞行选择停机位（Gate/Ramp）时，空中拉近结束后通常会停在 **Ready to Fly** 或先进入车外**走查模式（Walkaround）**，玩家按 `Shift+C` 或点击机门后才进入驾驶舱。
- 通过组合判定要求 `CAMERA STATE == 2`（且持续稳定）+ `SIMULATION TIME` 递增，能够避免在“空中拉近中”或“走查模式下”提前跳到 100%；第二步实测将重点记录冷舱与跑道启动两种路径下 `CAMERA STATE`、`FLIGHT_START`、`Sim` 的真实数值变化，以确认是否需要在走查等待时显示提示（例如停在 98% 等待进入驾驶舱）。

---

## 5. WPF 顶部悬浮窗技术可行性

| 需求 | Windows 11 + WPF 实现方案 | 风险 |
|---|---|---|
| 顶部居中紧凑显示 | 独立无边框透明窗口（`WindowStyle="None"`, `AllowsTransparency="True"`, `Topmost="True"`），贴合主屏（或 MSFS 所在显示器）顶部工作区 | 低 |
| 不抢占模拟器焦点 | `ShowActivated="False"` + `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW`（不进入 Alt+Tab 与任务栏） | 低 |
| 鼠标穿透 | `SetWindowLongPtr(GWL_EXSTYLE)` 添加 `WS_EX_TRANSPARENT`（全程完全穿透，不阻挡模拟器操作与菜单按钮） | 低 |
| 多分辨率 / DPI 适配 | 配置 `PerMonitorV2` DPI 感知；按 MSFS 窗口所在显示器的 `MONITORINFO` + DPI 缩放动态定位顶部居中 | 低 |
| 异常退出与重载恢复 | 检测 `FlightSimulator2024` 进程退出 / `SimConnect OnRecvQuit` / 切回 `MainMenu.FLT` 时自动复位隐藏并重连 | 低 |
| 100% 保持 2 秒后淡出 | 冻结计时器，保持 `2000ms`，WPF `DoubleAnimation` 平滑淡出 `Opacity: 1 → 0` 后隐藏窗口 | 低 |

---

## 6. 建议的模块架构（严格对应 4 模块）

```text
MSFSFlightLoader/
├── DEVELOPMENT.md
├── FEASIBILITY_REPORT.md
├── MSFSFlightLoader.sln
└── src/
    ├── MSFSFlightLoader.Core/            # 纯逻辑类库（便于单元测试）
    │   ├── SimConnect/                   # 1. SimConnect Monitor 接口与事件模型
    │   ├── StateMachine/                 # 2. Loading State Engine（六阶段状态机 + 进舱组合判定）
    │   └── Estimation/                   # 3. Progress Estimator（单调平滑估算 + 历史中位数 + 98% 封顶）
    ├── MSFSFlightLoader.Probe/           # 第一/二步：最小 SimConnect 命令行探测与事件时序记录器
    ├── MSFSFlightLoader.App/             # 第五步：4. WPF Overlay 独立 x64 桌面程序
    └── MSFSFlightLoader.Tests/           # xUnit 单元测试（状态机、防倒退、异常复位、估算单调性）
```

---

## 7. 进入第一步前的关键风险与前置准备

1. **安装 .NET 8 SDK (x64)**：当前本机只有 .NET 8 Runtime，无法执行 `dotnet build`。可通过 `winget install Microsoft.DotNet.SDK.8` 快速安装。
2. **安装 MSFS 2024 官方 SDK Core**：当前 `C:\MSFS 2024 SDK` 不存在。在 MSFS 2024 内开启开发者模式（设置 → 高级/开发者模式）→ 顶部菜单 `Help → SDK Installer (Core)` 即可安装，获取官方 `SimConnect.dll` 与 `Microsoft.FlightSimulator.SimConnect.dll`（含完整 Flow API）。
   - *备选过渡方案*：若你希望先不装 SDK 立即跑第一步，也可先用传统 SimConnect 验证 `FlightLoaded` / `AircraftLoaded` / `Sim` / `Pause_EX1` / `CAMERA STATE` / `SIMULATION TIME`，但 **Flow API（`FLT_LOAD` / `FLT_LOADED` / `FLIGHT_START`）必须依赖官方 MSFS 2024 SDK**。
3. **清理旧游戏内插件**：若此前安装过基于 `transition.html` 的社区插件，建议先移除或移出 Community 目录，消除启动即弹条问题。
