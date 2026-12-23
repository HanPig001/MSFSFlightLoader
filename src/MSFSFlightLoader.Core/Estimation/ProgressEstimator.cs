using MSFSFlightLoader.Core.StateMachine;

namespace MSFSFlightLoader.Core.Estimation;

/// <summary>
/// Monotonic 6-stage progress estimator with hard official-event gate ceilings and adaptive median history.
/// Never moves backwards, never crosses an unverified event gate, and never reaches 100% until cockpit verified.
/// </summary>
public sealed class ProgressEstimator
{
    public const double MaxPreCompletePercent = 98.0;
    public static readonly TimeSpan DefaultExpectedDuration = TimeSpan.FromSeconds(35);
    public static readonly TimeSpan MinExpectedDuration = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MaxExpectedDuration = TimeSpan.FromSeconds(180);
    public static readonly TimeSpan MinRecordableDuration = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan MaxRecordableDuration = TimeSpan.FromSeconds(300);
    public const int MaxHistoryCount = 6;

    private readonly List<double> _historySeconds = [];
    private double _highWaterPercent;
    private LoadingStage _highWaterStage = LoadingStage.PrepareFlight;

    public TimeSpan ExpectedDuration { get; private set; } = DefaultExpectedDuration;
    public bool ExpectedFromHistory => _historySeconds.Count > 0;
    public IReadOnlyList<double> HistorySeconds => _historySeconds;

    public ProgressEstimator(IEnumerable<double>? initialHistorySeconds = null)
    {
        if (initialHistorySeconds is not null)
        {
            foreach (double sec in initialHistorySeconds)
            {
                if (double.IsFinite(sec) && sec >= MinRecordableDuration.TotalSeconds && sec <= MaxRecordableDuration.TotalSeconds)
                {
                    _historySeconds.Add(sec);
                }
            }
            while (_historySeconds.Count > MaxHistoryCount)
            {
                _historySeconds.RemoveAt(0);
            }
            RecalculateExpected();
        }
    }

    public void ResetSession()
    {
        _highWaterPercent = 0.0;
        _highWaterStage = LoadingStage.PrepareFlight;
    }

    public void RecordCompletedDuration(TimeSpan duration)
    {
        if (duration < MinRecordableDuration || duration > MaxRecordableDuration)
        {
            return;
        }
        _historySeconds.Add(duration.TotalSeconds);
        while (_historySeconds.Count > MaxHistoryCount)
        {
            _historySeconds.RemoveAt(0);
        }
        RecalculateExpected();
    }

    /// <summary>
    /// Computes strictly monotonic estimated progress bounded above by the current official event gate ceiling.
    /// </summary>
    public (double Percent, LoadingStage Stage) Evaluate(
        TimeSpan elapsed,
        LoadingStage anchoredStage,
        bool isComplete,
        LoadingStage maxAllowedStage = LoadingStage.InitializeCockpit,
        double maxAllowedPercent = MaxPreCompletePercent)
    {
        if (isComplete)
        {
            _highWaterStage = LoadingStage.InitializeCockpit;
            _highWaterPercent = 100.0;
            return (100.0, LoadingStage.InitializeCockpit);
        }

        double elapsedSec = Math.Max(0.0, elapsed.TotalSeconds);
        double expectedSec = Math.Max(MinExpectedDuration.TotalSeconds, ExpectedDuration.TotalSeconds);
        double ratio = elapsedSec / expectedSec;

        (double timePercent, LoadingStage timeStage) = EvaluateTimeCurve(ratio, elapsedSec, expectedSec);

        // Enforce hard gate ceiling: time alone cannot advance past maxAllowedStage / maxAllowedPercent
        LoadingStage cappedTimeStage = (LoadingStage)Math.Min((int)timeStage, (int)maxAllowedStage);
        LoadingStage effectiveAnchor = (LoadingStage)Math.Min((int)anchoredStage, (int)maxAllowedStage);

        LoadingStage stage = (LoadingStage)Math.Max(
            Math.Max((int)_highWaterStage, (int)effectiveAnchor),
            (int)cappedTimeStage);

        var stageDef = LoadingStageCatalog.Get(stage);
        double ceiling = Math.Clamp(maxAllowedPercent, stageDef.StartPercent, MaxPreCompletePercent);

        // Asymptotic slow creep when approaching a gate ceiling so it doesn't abruptly slam into the cap
        double boundedTimePct = timePercent;
        if (timePercent > ceiling - 3.0)
        {
            double excess = timePercent - (ceiling - 3.0);
            boundedTimePct = (ceiling - 3.0) + 3.0 * (1.0 - Math.Exp(-excess / 6.0));
        }

        double candidate = Math.Max(boundedTimePct, stageDef.StartPercent);
        candidate = Math.Min(ceiling, Math.Max(_highWaterPercent, candidate));

        _highWaterStage = stage;
        _highWaterPercent = candidate;
        return (candidate, stage);
    }

    private static (double Percent, LoadingStage Stage) EvaluateTimeCurve(double ratio, double elapsedSec, double expectedSec)
    {
        if (ratio >= 1.0)
        {
            double extra = elapsedSec - expectedSec;
            double pct = 96.0 + 2.0 * (1.0 - Math.Exp(-extra / (expectedSec * 0.65)));
            return (Math.Min(MaxPreCompletePercent, pct), LoadingStage.InitializeCockpit);
        }

        for (int i = 0; i < LoadingStageCatalog.Definitions.Count; i++)
        {
            var def = LoadingStageCatalog.Definitions[i];
            if (ratio <= def.FractionEnd || i == LoadingStageCatalog.Definitions.Count - 1)
            {
                double span = Math.Max(1e-6, def.FractionEnd - def.FractionStart);
                double localT = Math.Clamp((ratio - def.FractionStart) / span, 0.0, 1.0);
                double eased = 0.4 * localT + 0.6 * (1.0 - Math.Pow(1.0 - localT, 2.0));
                double pct = def.StartPercent + (def.EndPercent - def.StartPercent) * eased;
                return (Math.Clamp(pct, def.StartPercent, def.EndPercent), def.Stage);
            }
        }

        return (LoadingStageCatalog.Definitions[0].StartPercent, LoadingStage.PrepareFlight);
    }

    private void RecalculateExpected()
    {
        if (_historySeconds.Count == 0)
        {
            ExpectedDuration = DefaultExpectedDuration;
            return;
        }
        var sorted = _historySeconds.OrderBy(x => x).ToArray();
        int mid = sorted.Length / 2;
        double median = sorted.Length % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) / 2.0;

        double clamped = Math.Clamp(median, MinExpectedDuration.TotalSeconds, MaxExpectedDuration.TotalSeconds);
        ExpectedDuration = TimeSpan.FromSeconds(clamped);
    }
}
