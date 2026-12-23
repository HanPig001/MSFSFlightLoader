namespace MSFSFlightLoader.Core.StateMachine;

public enum LoaderLifecycleState
{
    Idle = 0,
    PendingStart = 1,
    Loading = 2,
    CompletedHold = 3,
    FadingOut = 4
}

public enum LoadingStage
{
    PrepareFlight = 0,
    LoadAircraft = 1,
    LoadAirportNav = 2,
    BuildTerrainScenery = 3,
    SyncWeatherTraffic = 4,
    InitializeCockpit = 5
}

public enum StageItemStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2
}

public sealed record StageDefinition(
    LoadingStage Stage,
    string Label,
    double StartPercent,
    double EndPercent,
    double FractionStart,
    double FractionEnd);

public sealed record StageItemView(
    LoadingStage Stage,
    string Label,
    StageItemStatus Status);

public sealed record LoaderSnapshot(
    LoaderLifecycleState LifecycleState,
    bool IsVisible,
    double Opacity,
    double EstimatedPercent,
    LoadingStage CurrentStage,
    string CurrentStageLabel,
    string StatusSubtitle,
    string TriggerSource,
    bool WaitingForCockpitBoard,
    bool IsStalled,
    string StallDiagnostic,
    TimeSpan Elapsed,
    TimeSpan ExpectedTotal,
    bool ExpectedFromHistory,
    IReadOnlyList<StageItemView> Stages);

public static class LoadingStageCatalog
{
    public static readonly IReadOnlyList<StageDefinition> Definitions =
    [
        new(LoadingStage.PrepareFlight,       "准备飞行",         2.0,  12.0, 0.00, 0.10),
        new(LoadingStage.LoadAircraft,        "加载飞机与涂装",    12.0, 28.0, 0.10, 0.24),
        new(LoadingStage.LoadAirportNav,      "加载机场与导航数据", 28.0, 46.0, 0.24, 0.42),
        new(LoadingStage.BuildTerrainScenery, "生成地形与场景",    46.0, 72.0, 0.42, 0.70),
        new(LoadingStage.SyncWeatherTraffic,  "同步天气与交通",    72.0, 86.0, 0.70, 0.86),
        new(LoadingStage.InitializeCockpit,   "初始化驾驶舱",      86.0, 96.0, 0.86, 1.00)
    ];

    public static StageDefinition Get(LoadingStage stage) => Definitions[(int)stage];
}
