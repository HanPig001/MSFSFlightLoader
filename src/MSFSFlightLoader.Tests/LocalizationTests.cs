using System.Globalization;
using System.Text.RegularExpressions;
using MSFSFlightLoader.Core.Localization;
using MSFSFlightLoader.Core.SimConnect;
using MSFSFlightLoader.Core.StateMachine;
using Xunit;

namespace MSFSFlightLoader.Tests;

public sealed class LocalizationTests
{
    private static readonly Regex CjkRegex = new(@"[\u4E00-\u9FFF]", RegexOptions.Compiled);

    [Theory]
    [InlineData("zh-CN", AppLanguage.SimplifiedChinese)]
    [InlineData("zh_CN", AppLanguage.SimplifiedChinese)]
    [InlineData("zh-SG", AppLanguage.SimplifiedChinese)]
    [InlineData("zh-Hans", AppLanguage.SimplifiedChinese)]
    [InlineData("zh-Hans-CN", AppLanguage.SimplifiedChinese)]
    [InlineData("zh", AppLanguage.SimplifiedChinese)]
    [InlineData("zh-TW", AppLanguage.TraditionalChinese)]
    [InlineData("zh-HK", AppLanguage.TraditionalChinese)]
    [InlineData("zh-MO", AppLanguage.TraditionalChinese)]
    [InlineData("zh-Hant", AppLanguage.TraditionalChinese)]
    [InlineData("zh-Hant-TW", AppLanguage.TraditionalChinese)]
    [InlineData("en-US", AppLanguage.English)]
    [InlineData("en-GB", AppLanguage.English)]
    [InlineData("en", AppLanguage.English)]
    [InlineData("de-DE", AppLanguage.English)]
    [InlineData("fr-FR", AppLanguage.English)]
    [InlineData("ja-JP", AppLanguage.English)]
    [InlineData("", AppLanguage.English)]
    [InlineData(null, AppLanguage.English)]
    public void ResolveLanguageCode_MapsSystemLocalesCorrectly(string? code, AppLanguage expected)
    {
        Assert.Equal(expected, AppStrings.ResolveLanguageCode(code));
    }

    [Fact]
    public void DetectSystemLanguage_UsesCultureInfoName()
    {
        Assert.Equal(AppLanguage.SimplifiedChinese, AppStrings.DetectSystemLanguage(new CultureInfo("zh-CN")));
        Assert.Equal(AppLanguage.TraditionalChinese, AppStrings.DetectSystemLanguage(new CultureInfo("zh-TW")));
        Assert.Equal(AppLanguage.TraditionalChinese, AppStrings.DetectSystemLanguage(new CultureInfo("zh-HK")));
        Assert.Equal(AppLanguage.English, AppStrings.DetectSystemLanguage(new CultureInfo("en-US")));
        Assert.Equal(AppLanguage.English, AppStrings.DetectSystemLanguage(new CultureInfo("ja-JP")));
    }

    [Fact]
    public void EnglishCatalog_ProducesZeroCjkCharacters_InEngineSnapshotsAndStallDiagnostics()
    {
        var en = AppStrings.ForLanguage(AppLanguage.English);
        var engine = new LoadingStateEngine(strings: en);
        var t0 = DateTimeOffset.Parse("2026-12-23T12:50:00Z");

        engine.OnTelemetry(new SimTelemetrySnapshot(t0, 12, 0, 0, false, true, 47.5, -122.3, "A320neo"));
        engine.OnCtrlEnter(t0.AddSeconds(1));
        var pending = engine.GetSnapshot(t0.AddSeconds(1.2));
        Assert.DoesNotMatch(CjkRegex, pending.CurrentStageLabel);
        Assert.DoesNotMatch(CjkRegex, pending.StatusSubtitle);

        engine.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(2));
        engine.OnFilenameEvent(ProbeSystemEventId.AircraftLoaded, @"C:\...\aircraft.cfg", t0.AddSeconds(5));
        engine.OnTelemetry(new SimTelemetrySnapshot(t0.AddSeconds(6), 32, 1.0, 1.0, false, true, 27.9, 120.8, "A320neo"));

        var stalled = engine.GetSnapshot(t0.AddSeconds(90));
        Assert.True(stalled.IsStalled);
        Assert.DoesNotMatch(CjkRegex, stalled.CurrentStageLabel);
        Assert.DoesNotMatch(CjkRegex, stalled.StatusSubtitle);
        Assert.DoesNotMatch(CjkRegex, stalled.StallDiagnostic);
        Assert.All(stalled.Stages, s => Assert.DoesNotMatch(CjkRegex, s.Label));
        Assert.Contains("Blocked:", stalled.StallDiagnostic);
        Assert.Contains("WASM", stalled.StallDiagnostic);
    }

    [Fact]
    public void TraditionalAndSimplifiedChinese_ProduceExpectedLocalizedStrings()
    {
        var zhHans = AppStrings.ForLanguage(AppLanguage.SimplifiedChinese);
        var zhHant = AppStrings.ForLanguage(AppLanguage.TraditionalChinese);

        Assert.Equal("加载飞机与涂装", zhHans.StageLabel(LoadingStage.LoadAircraft));
        Assert.Equal("載入飛機與塗裝", zhHant.StageLabel(LoadingStage.LoadAircraft));
        Assert.Equal("疑似卡滞", zhHans.BadgeStalled);
        Assert.Equal("疑似卡滯", zhHant.BadgeStalled);

        var engineTw = new LoadingStateEngine(strings: zhHant);
        var t0 = DateTimeOffset.Parse("2026-12-23T12:50:00Z");
        engineTw.OnTelemetry(new SimTelemetrySnapshot(t0, 12, 0, 0, false, true, 47.5, -122.3, "A320neo"));
        engineTw.OnFilenameEvent(ProbeSystemEventId.FlightLoaded, @"C:\...\CustomFlight.FLT", t0.AddSeconds(1));
        var snapTw = engineTw.GetSnapshot(t0.AddSeconds(60));
        Assert.True(snapTw.IsStalled);
        Assert.Contains("無新里程碑", snapTw.StallDiagnostic);
    }
}
