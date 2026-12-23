using System.Globalization;
using MSFSFlightLoader.Core.StateMachine;

namespace MSFSFlightLoader.Core.Localization;

public enum AppLanguage
{
    English = 0,
    SimplifiedChinese = 1,
    TraditionalChinese = 2
}

/// <summary>
/// Zero-dependency localization catalog auto-detecting Windows UI language:
/// zh-CN / zh-SG / zh-Hans -> Simplified Chinese;
/// zh-TW / zh-HK / zh-MO / zh-Hant -> Traditional Chinese;
/// everything else -> English.
/// </summary>
public sealed class AppStrings
{
    public AppLanguage Language { get; }

    public string HeaderTitle { get; }
    public string BadgeEstimated { get; }
    public string BadgeWaitingBoard { get; }
    public string BadgeStalled { get; }
    public string BadgeInCockpit { get; }

    public string StageCompleteTitle { get; }
    public string SubtitleComplete { get; }
    public string NoteDone { get; }
    public string EtaHidingIn2s { get; }
    public string NoteWalkaround { get; }
    public string NoteNormal { get; }
    public string EtaHistoryTag { get; }

    public string SubtitleFlightLoaded { get; }
    public string SubtitleFltLoad { get; }
    public string SubtitleFltLoaded { get; }
    public string SubtitleSimStart { get; }
    public string SubtitleAircraftLoaded { get; }
    public string SubtitleCoordsJump { get; }
    public string SubtitleCam32Streaming { get; }
    public string SubtitleCam30Weather { get; }
    public string SubtitleFlightStart { get; }
    public string SubtitleRtcStart { get; }
    public string SubtitleRtcEndWalkaround { get; }
    public string SubtitleRtcEndCockpit { get; }

    public string GateWaitFlightLoaded { get; }
    public string GateWaitAircraftLoaded { get; }
    public string GateWaitSceneryOrWasm { get; }
    public string GateWaitFlightStart { get; }
    public string GateWaitCockpit { get; }

    public string TrayInitializing { get; }
    public string TrayWaitingFlow { get; }
    public string TrayWaitingLegacy { get; }
    public string TrayReconnect { get; }
    public string TrayPreview { get; }
    public string TrayOpenDataFolder { get; }
    public string TrayExit { get; }
    public string PreviewTag { get; }
    public string PreviewCompleteSubtitle { get; }
    public string PreviewFadingSubtitle { get; }

    private readonly string[] _stageLabels;

    private AppStrings(AppLanguage language)
    {
        Language = language;

        switch (language)
        {
            case AppLanguage.SimplifiedChinese:
                _stageLabels =
                [
                    "准备飞行",
                    "加载飞机与涂装",
                    "加载机场与导航数据",
                    "生成地形与场景",
                    "同步天气与交通",
                    "初始化驾驶舱"
                ];
                HeaderTitle = "MSFS 2024 · 自由飞行加载";
                BadgeEstimated = "阶段估算";
                BadgeWaitingBoard = "等待进舱";
                BadgeStalled = "疑似卡滞";
                BadgeInCockpit = "已进入驾驶舱";
                StageCompleteTitle = "已进入驾驶舱";
                SubtitleComplete = "加载完成，即将自动隐藏";
                NoteDone = "已通过驾驶舱组合条件校验，全部 6 个阶段完成。";
                EtaHidingIn2s = "2 秒后自动隐藏";
                NoteWalkaround = "当前处于停机位走查/就绪状态，按 Shift+C 进入驾驶舱后自动显示 100%。";
                NoteNormal = "按官方事件门控推进（未达里程碑不会虚假涨到 98%，进舱后显示 100%）。";
                EtaHistoryTag = " (历史)";
                SubtitleFlightLoaded = "已启动自由飞行会话，正在准备环境...";
                SubtitleFltLoad = "正在加载自由飞行配置...";
                SubtitleFltLoaded = "飞行配置已载入，正在准备飞机与场景...";
                SubtitleSimStart = "正在初始化航空器与模拟循环...";
                SubtitleAircraftLoaded = "飞机已就绪，正在加载机场与导航数据...";
                SubtitleCoordsJump = "已定位目标机场，正在加载机场与导航数据...";
                SubtitleCam32Streaming = "正在流式生成地形与机场场景...";
                SubtitleCam30Weather = "地形场景就绪，正在同步天气与交通...";
                SubtitleFlightStart = "世界加载完成，正在进入驾驶舱...";
                SubtitleRtcStart = "正在完成入场镜头与驾驶舱初始化...";
                SubtitleRtcEndWalkaround = "飞机已停靠就绪，等待进入驾驶舱（Shift+C）...";
                SubtitleRtcEndCockpit = "正在切入驾驶舱视角...";
                GateWaitFlightLoaded = "等待 FlightLoaded / FLT_LOAD";
                GateWaitAircraftLoaded = "等待 AircraftLoaded（飞机与 WASM 初始化）";
                GateWaitSceneryOrWasm = "等待场景流式加载或飞机 WASM 初始化完成";
                GateWaitFlightStart = "等待 FlightStart（飞行会话就绪）";
                GateWaitCockpit = "等待驾驶舱视角与仿真时钟就绪";
                TrayInitializing = "状态：初始化中...";
                TrayWaitingFlow = "状态：等待 MSFS 2024（官方 Flow API 就绪）";
                TrayWaitingLegacy = "状态：等待 MSFS 2024（降级模式，无 Flow API）";
                TrayReconnect = "状态：等待 MSFS 2024 重新连接...";
                TrayPreview = "预览顶部悬浮窗 (6秒)";
                TrayOpenDataFolder = "打开数据目录";
                TrayExit = "退出 MSFS Flight Loader";
                PreviewTag = "[预览]";
                PreviewCompleteSubtitle = "[预览] 加载完成，保持 2 秒后自动淡出";
                PreviewFadingSubtitle = "[预览] 正在淡出隐藏";
                break;

            case AppLanguage.TraditionalChinese:
                _stageLabels =
                [
                    "準備飛行",
                    "載入飛機與塗裝",
                    "載入機場與導航資料",
                    "生成地形與場景",
                    "同步天氣與交通",
                    "初始化駕駛艙"
                ];
                HeaderTitle = "MSFS 2024 · 自由飛行載入";
                BadgeEstimated = "階段估算";
                BadgeWaitingBoard = "等待進艙";
                BadgeStalled = "疑似卡滯";
                BadgeInCockpit = "已進入駕駛艙";
                StageCompleteTitle = "已進入駕駛艙";
                SubtitleComplete = "載入完成，即將自動隱藏";
                NoteDone = "已通過駕駛艙組合條件校驗，全部 6 個階段完成。";
                EtaHidingIn2s = "2 秒後自動隱藏";
                NoteWalkaround = "目前處於停機位巡檢/就緒狀態，按 Shift+C 進入駕駛艙後自動顯示 100%。";
                NoteNormal = "依官方事件門控推進（未達里程碑不會虛假漲至 98%，進艙後顯示 100%）。";
                EtaHistoryTag = " (歷史)";
                SubtitleFlightLoaded = "已啟動自由飛行工作階段，正在準備環境...";
                SubtitleFltLoad = "正在載入自由飛行設定...";
                SubtitleFltLoaded = "飛行設定已載入，正在準備飛機與場景...";
                SubtitleSimStart = "正在初始化航空器與模擬迴圈...";
                SubtitleAircraftLoaded = "飛機已就緒，正在載入機場與導航資料...";
                SubtitleCoordsJump = "已定位目標機場，正在載入機場與導航資料...";
                SubtitleCam32Streaming = "正在串流生成地形與機場場景...";
                SubtitleCam30Weather = "地形場景就緒，正在同步天氣與交通...";
                SubtitleFlightStart = "世界載入完成，正在進入駕駛艙...";
                SubtitleRtcStart = "正在完成入場鏡頭與駕駛艙初始化...";
                SubtitleRtcEndWalkaround = "飛機已停靠就緒，等待進入駕駛艙（Shift+C）...";
                SubtitleRtcEndCockpit = "正在切入駕駛艙視角...";
                GateWaitFlightLoaded = "等待 FlightLoaded / FLT_LOAD";
                GateWaitAircraftLoaded = "等待 AircraftLoaded（飛機與 WASM 初始化）";
                GateWaitSceneryOrWasm = "等待場景串流載入或飛機 WASM 初始化完成";
                GateWaitFlightStart = "等待 FlightStart（飛行工作階段就緒）";
                GateWaitCockpit = "等待駕駛艙視角與模擬時鐘就緒";
                TrayInitializing = "狀態：初始化中...";
                TrayWaitingFlow = "狀態：等待 MSFS 2024（官方 Flow API 就緒）";
                TrayWaitingLegacy = "狀態：等待 MSFS 2024（降級模式，無 Flow API）";
                TrayReconnect = "狀態：等待 MSFS 2024 重新連線...";
                TrayPreview = "預覽頂部懸浮視窗 (6秒)";
                TrayOpenDataFolder = "開啟資料夾";
                TrayExit = "結束 MSFS Flight Loader";
                PreviewTag = "[預覽]";
                PreviewCompleteSubtitle = "[預覽] 載入完成，保持 2 秒後自動淡出";
                PreviewFadingSubtitle = "[預覽] 正在淡出隱藏";
                break;

            default:
                _stageLabels =
                [
                    "Prepare Flight",
                    "Load Aircraft & Livery",
                    "Load Airport & Navdata",
                    "Build Terrain & Scenery",
                    "Sync Weather & Traffic",
                    "Initialize Cockpit"
                ];
                HeaderTitle = "MSFS 2024 · Free Flight Loading";
                BadgeEstimated = "Estimated";
                BadgeWaitingBoard = "Ready to Board";
                BadgeStalled = "Possible Stall";
                BadgeInCockpit = "In Cockpit";
                StageCompleteTitle = "Entered Cockpit";
                SubtitleComplete = "Loading complete, auto-hiding...";
                NoteDone = "Cockpit entry verified. All 6 stages complete.";
                EtaHidingIn2s = "Hiding in 2s";
                NoteWalkaround = "In walkaround mode — press Shift+C to enter cockpit (100%).";
                NoteNormal = "Event-gated estimate (caps before unverified milestones; 100% in cockpit).";
                EtaHistoryTag = " (hist.)";
                SubtitleFlightLoaded = "Free Flight session started, preparing environment...";
                SubtitleFltLoad = "Loading Free Flight configuration...";
                SubtitleFltLoaded = "Flight config loaded, preparing aircraft & world...";
                SubtitleSimStart = "Initializing aircraft & simulation loop...";
                SubtitleAircraftLoaded = "Aircraft ready, loading airport & navdata...";
                SubtitleCoordsJump = "Airport located, loading airport & navdata...";
                SubtitleCam32Streaming = "Streaming terrain & airport scenery...";
                SubtitleCam30Weather = "Scenery ready, syncing weather & traffic...";
                SubtitleFlightStart = "World ready, entering cockpit...";
                SubtitleRtcStart = "Finishing intro camera & cockpit init...";
                SubtitleRtcEndWalkaround = "Aircraft ready at gate, waiting to board (Shift+C)...";
                SubtitleRtcEndCockpit = "Switching into cockpit view...";
                GateWaitFlightLoaded = "Waiting for FlightLoaded / FLT_LOAD";
                GateWaitAircraftLoaded = "Waiting for AircraftLoaded (aircraft & WASM init)";
                GateWaitSceneryOrWasm = "Waiting for scenery streaming or aircraft WASM init";
                GateWaitFlightStart = "Waiting for FlightStart (flight session ready)";
                GateWaitCockpit = "Waiting for cockpit camera & simulation clock";
                TrayInitializing = "Status: Initializing...";
                TrayWaitingFlow = "Status: Waiting for MSFS 2024 (Flow API ready)";
                TrayWaitingLegacy = "Status: Waiting for MSFS 2024 (Legacy mode, no Flow API)";
                TrayReconnect = "Status: Waiting for MSFS 2024 to reconnect...";
                TrayPreview = "Preview Top Overlay (6s)";
                TrayOpenDataFolder = "Open Data Folder";
                TrayExit = "Exit MSFS Flight Loader";
                PreviewTag = "[Preview]";
                PreviewCompleteSubtitle = "[Preview] Complete — holding 2s before fade-out";
                PreviewFadingSubtitle = "[Preview] Fading out...";
                break;
        }
    }

    public static AppStrings Current { get; private set; } = ForLanguage(DetectSystemLanguage());

    public static void SetLanguage(AppLanguage language) => Current = ForLanguage(language);

    public static AppStrings ForLanguage(AppLanguage language) => new(language);

    public static AppLanguage DetectSystemLanguage(CultureInfo? culture = null)
    {
        var c = culture ?? CultureInfo.CurrentUICulture;
        return ResolveLanguageCode(c.Name);
    }

    public static AppLanguage ResolveLanguageCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return AppLanguage.English;
        }
        string norm = code.Trim().Replace('_', '-').ToLowerInvariant();
        if (norm is "zh-tw" or "zh-hk" or "zh-mo" or "zh-hant" ||
            norm.StartsWith("zh-hant-", StringComparison.Ordinal))
        {
            return AppLanguage.TraditionalChinese;
        }
        if (norm is "zh" or "zh-cn" or "zh-sg" or "zh-hans" ||
            norm.StartsWith("zh-hans-", StringComparison.Ordinal) ||
            norm.StartsWith("zh-", StringComparison.Ordinal))
        {
            return AppLanguage.SimplifiedChinese;
        }
        return AppLanguage.English;
    }

    public string StageLabel(LoadingStage stage) => _stageLabels[(int)stage];

    public string FormatStageCounter(int stageNum, bool allComplete) => Language switch
    {
        AppLanguage.SimplifiedChinese => allComplete ? "6 / 6 已完成" : $"{stageNum} / 6 阶段",
        AppLanguage.TraditionalChinese => allComplete ? "6 / 6 已完成" : $"{stageNum} / 6 階段",
        _ => allComplete ? "6 / 6 Complete" : $"Stage {stageNum} / 6"
    };

    public string FormatPercent(int roundedPct, bool isDone) => Language switch
    {
        AppLanguage.SimplifiedChinese => isDone ? "100%" : $"约 {roundedPct}%",
        AppLanguage.TraditionalChinese => isDone ? "100%" : $"約 {roundedPct}%",
        _ => isDone ? "100%" : $"~{roundedPct}%"
    };

    public string FormatElapsed(string mmss) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"已用 {mmss}",
        AppLanguage.TraditionalChinese => $"已用 {mmss}",
        _ => $"Elapsed {mmss}"
    };

    public string FormatEta(string mmss, bool fromHistory) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"预计约 {mmss}{(fromHistory ? EtaHistoryTag : string.Empty)}",
        AppLanguage.TraditionalChinese => $"預計約 {mmss}{(fromHistory ? EtaHistoryTag : string.Empty)}",
        _ => $"Est. ~{mmss}{(fromHistory ? EtaHistoryTag : string.Empty)}"
    };

    public string FormatPendingStartSubtitle(string source) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"已检测到 {source}，正在准备飞行会话...",
        AppLanguage.TraditionalChinese => $"已偵測到 {source}，正在準備飛行工作階段...",
        _ => $"Detected {source}, preparing flight session..."
    };

    public string FormatFallbackStageSubtitle(LoadingStage stage) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"正在{StageLabel(stage)}...",
        AppLanguage.TraditionalChinese => $"正在{StageLabel(stage)}...",
        _ => $"{StageLabel(stage)}..."
    };

    public string FormatPreviewStageSubtitle(LoadingStage stage) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"{PreviewTag} 正在{StageLabel(stage)}...",
        AppLanguage.TraditionalChinese => $"{PreviewTag} 正在{StageLabel(stage)}...",
        _ => $"{PreviewTag} {StageLabel(stage)}..."
    };

    public string FormatStallDiagnostic(int seconds, string waitDesc, int? camState)
    {
        string cam = camState?.ToString(CultureInfo.InvariantCulture) ?? "?";
        return Language switch
        {
            AppLanguage.SimplifiedChinese => $"已 {seconds}s 无新里程碑 · 卡在：{waitDesc}（Cam={cam}）",
            AppLanguage.TraditionalChinese => $"已 {seconds}s 無新里程碑 · 卡在：{waitDesc}（Cam={cam}）",
            _ => $"No new milestone for {seconds}s · Blocked: {waitDesc} (Cam={cam})"
        };
    }

    public string FormatTrayConnected(string appName, bool hasFlowApi) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"状态：已连接 {appName}（{(hasFlowApi ? "Flow API" : "传统模式")}）",
        AppLanguage.TraditionalChinese => $"狀態：已連線 {appName}（{(hasFlowApi ? "Flow API" : "傳統模式")}）",
        _ => $"Status: Connected to {appName} ({(hasFlowApi ? "Flow API" : "Legacy")})"
    };

    public string FormatTrayDllFailed(string message) => Language switch
    {
        AppLanguage.SimplifiedChinese => $"状态：SimConnect.dll 加载失败 ({message})",
        AppLanguage.TraditionalChinese => $"狀態：SimConnect.dll 載入失敗 ({message})",
        _ => $"Status: Failed to load SimConnect.dll ({message})"
    };
}
