using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MSFSFlightLoader.Core.Localization;
using MSFSFlightLoader.Core.StateMachine;
using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;

namespace MSFSFlightLoader.App;

public partial class OverlayWindow : Window
{
    private readonly record struct StageRowUi(Border Container, TextBlock Marker, TextBlock Label);
    private readonly StageRowUi[] _stageRows = new StageRowUi[6];
    private readonly AppStrings _strings;
    private bool _isShownViaWin32;
    private double _lastPercent = -1;

    private static readonly WpfBrush BrushTransparent = System.Windows.Media.Brushes.Transparent;
    private static readonly WpfBrush BrushNowBg = new SolidColorBrush(WpfColor.FromArgb(0x26, 0x38, 0xBD, 0xF8));
    private static readonly WpfBrush BrushPendingText = new SolidColorBrush(WpfColor.FromRgb(0x6F, 0x84, 0x98));
    private static readonly WpfBrush BrushNowText = new SolidColorBrush(WpfColor.FromRgb(0xE0, 0xF2, 0xFE));
    private static readonly WpfBrush BrushDoneText = new SolidColorBrush(WpfColor.FromRgb(0x86, 0xE5, 0xC0));
    private static readonly WpfBrush BrushNowMarker = new SolidColorBrush(WpfColor.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly WpfBrush BrushDoneMarker = new SolidColorBrush(WpfColor.FromRgb(0x34, 0xD3, 0x99));
    private static readonly WpfBrush BrushNormalNote = new SolidColorBrush(WpfColor.FromRgb(0xC9, 0xB3, 0x7D));
    private static readonly WpfBrush BrushStallNote = new SolidColorBrush(WpfColor.FromRgb(0xFC, 0xA5, 0xA5));
    private static readonly WpfBrush BrushDoneNote = new SolidColorBrush(WpfColor.FromRgb(0x9F, 0xE8, 0xC9));

    private static readonly WpfBrush BadgeEstBg = new SolidColorBrush(WpfColor.FromArgb(0x33, 0xD9, 0x9E, 0x24));
    private static readonly WpfBrush BadgeEstBorder = new SolidColorBrush(WpfColor.FromArgb(0x66, 0xFB, 0xBF, 0x24));
    private static readonly WpfBrush BadgeEstFg = new SolidColorBrush(WpfColor.FromRgb(0xFD, 0xE6, 0x8A));

    private static readonly WpfBrush BadgeStallBg = new SolidColorBrush(WpfColor.FromArgb(0x40, 0xEF, 0x44, 0x44));
    private static readonly WpfBrush BadgeStallBorder = new SolidColorBrush(WpfColor.FromArgb(0x88, 0xF8, 0x71, 0x71));
    private static readonly WpfBrush BadgeStallFg = new SolidColorBrush(WpfColor.FromRgb(0xFE, 0xCA, 0xCA));

    private static readonly WpfBrush BadgeWaitBg = new SolidColorBrush(WpfColor.FromArgb(0x33, 0x0E, 0xA5, 0xE9));
    private static readonly WpfBrush BadgeWaitBorder = new SolidColorBrush(WpfColor.FromArgb(0x66, 0x38, 0xBD, 0xF8));
    private static readonly WpfBrush BadgeWaitFg = new SolidColorBrush(WpfColor.FromRgb(0xBA, 0xE6, 0xFD));

    private static readonly WpfBrush BadgeDoneBg = new SolidColorBrush(WpfColor.FromArgb(0x3B, 0x10, 0xB9, 0x81));
    private static readonly WpfBrush BadgeDoneBorder = new SolidColorBrush(WpfColor.FromArgb(0x80, 0x6E, 0xE7, 0xB7));
    private static readonly WpfBrush BadgeDoneFg = new SolidColorBrush(WpfColor.FromRgb(0xD1, 0xFA, 0xE5));

    private static readonly LinearGradientBrush AccentLoading = CreateGradient("#0284C7", "#38BDF8", "#67E8F9");
    private static readonly LinearGradientBrush AccentDone = CreateGradient("#059669", "#34D399", "#6EE7B7");
    private static readonly LinearGradientBrush FillLoading = CreateGradient("#0EA5E9", "#38BDF8", "#7DD3FC");
    private static readonly LinearGradientBrush FillDone = CreateGradient("#10B981", "#34D399", "#6EE7B7");

    public OverlayWindow(AppStrings? strings = null)
    {
        _strings = strings ?? AppStrings.Current;
        InitializeComponent();
        HeaderTitleText.Text = _strings.HeaderTitle;
        BuildStageGrid();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        OverlayWin32.ApplyClickThroughNoActivate(this);
        OverlayWin32.PositionTopCenterForSim(this);
    }

    private void BuildStageGrid()
    {
        StageGrid.Children.Clear();
        for (int i = 0; i < LoadingStageCatalog.Definitions.Count; i++)
        {
            var def = LoadingStageCatalog.Definitions[i];
            var marker = new TextBlock
            {
                Text = "○",
                Width = 16,
                TextAlignment = TextAlignment.Center,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"),
                FontSize = 12,
                Foreground = BrushPendingText,
                VerticalAlignment = VerticalAlignment.Center
            };
            var label = new TextBlock
            {
                Text = _strings.StageLabel(def.Stage),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"),
                FontSize = 11.5,
                Foreground = BrushPendingText,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var panel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            panel.Children.Add(marker);
            panel.Children.Add(label);

            var border = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(2, 2, 4, 2),
                Background = BrushTransparent,
                Child = panel
            };

            StageGrid.Children.Add(border);
            _stageRows[i] = new StageRowUi(border, marker, label);
        }
    }

    public void RenderSnapshot(LoaderSnapshot snapshot)
    {
        if (!snapshot.IsVisible)
        {
            if (_isShownViaWin32)
            {
                OverlayWin32.HideNoActivate(this);
                _isShownViaWin32 = false;
            }
            return;
        }

        if (!_isShownViaWin32)
        {
            if (!IsLoaded)
            {
                // Realize HWND once without activating
                Opacity = 0;
                Show();
                OverlayWin32.ApplyClickThroughNoActivate(this);
            }
            OverlayWin32.PositionTopCenterForSim(this);
            OverlayWin32.ShowTopMostNoActivate(this);
            _isShownViaWin32 = true;
        }

        Opacity = snapshot.Opacity;

        bool isDone = snapshot.LifecycleState is LoaderLifecycleState.CompletedHold or LoaderLifecycleState.FadingOut;
        int roundedPct = isDone ? 100 : (int)Math.Round(Math.Clamp(snapshot.EstimatedPercent, 0, 98));

        PercentText.Text = _strings.FormatPercent(roundedPct, isDone);
        ElapsedText.Text = _strings.FormatElapsed(FormatMmSs(snapshot.Elapsed));
        CurrentStageText.Text = snapshot.CurrentStageLabel;
        SubtitleText.Text = snapshot.StatusSubtitle;

        if (isDone)
        {
            StageCounterText.Text = _strings.FormatStageCounter(6, allComplete: true);
            AccentStrip.Background = AccentDone;
            ProgressFill.Background = FillDone;
            ModeBadgeBorder.Background = BadgeDoneBg;
            ModeBadgeBorder.BorderBrush = BadgeDoneBorder;
            ModeBadgeText.Foreground = BadgeDoneFg;
            ModeBadgeText.Text = _strings.BadgeInCockpit;
            NoteText.Foreground = BrushDoneNote;
            NoteText.Text = _strings.NoteDone;
            EtaText.Text = _strings.EtaHidingIn2s;
        }
        else
        {
            int stageNum = (int)snapshot.CurrentStage + 1;
            StageCounterText.Text = _strings.FormatStageCounter(stageNum, allComplete: false);
            AccentStrip.Background = AccentLoading;
            ProgressFill.Background = FillLoading;

            if (snapshot.IsStalled)
            {
                ModeBadgeBorder.Background = BadgeStallBg;
                ModeBadgeBorder.BorderBrush = BadgeStallBorder;
                ModeBadgeText.Foreground = BadgeStallFg;
                ModeBadgeText.Text = _strings.BadgeStalled;
            }
            else if (snapshot.WaitingForCockpitBoard)
            {
                ModeBadgeBorder.Background = BadgeWaitBg;
                ModeBadgeBorder.BorderBrush = BadgeWaitBorder;
                ModeBadgeText.Foreground = BadgeWaitFg;
                ModeBadgeText.Text = _strings.BadgeWaitingBoard;
            }
            else
            {
                ModeBadgeBorder.Background = BadgeEstBg;
                ModeBadgeBorder.BorderBrush = BadgeEstBorder;
                ModeBadgeText.Foreground = BadgeEstFg;
                ModeBadgeText.Text = _strings.BadgeEstimated;
            }

            if (snapshot.IsStalled)
            {
                NoteText.Foreground = BrushStallNote;
                NoteText.Text = snapshot.StallDiagnostic;
            }
            else
            {
                NoteText.Foreground = BrushNormalNote;
                NoteText.Text = snapshot.WaitingForCockpitBoard
                    ? _strings.NoteWalkaround
                    : _strings.NoteNormal;
            }
            EtaText.Text = _strings.FormatEta(FormatMmSs(snapshot.ExpectedTotal), snapshot.ExpectedFromHistory);
        }

        double trackWidth = ProgressTrack.ActualWidth > 0 ? ProgressTrack.ActualWidth : 510.0;
        double targetFill = Math.Max(8.0, trackWidth * Math.Clamp(snapshot.EstimatedPercent, 0, 100) / 100.0);
        if (Math.Abs(snapshot.EstimatedPercent - _lastPercent) > 0.01 || Math.Abs(ProgressFill.Width - targetFill) > 0.5)
        {
            ProgressFill.Width = targetFill;
            _lastPercent = snapshot.EstimatedPercent;
        }

        for (int i = 0; i < snapshot.Stages.Count && i < _stageRows.Length; i++)
        {
            var item = snapshot.Stages[i];
            var row = _stageRows[i];
            switch (item.Status)
            {
                case StageItemStatus.Completed:
                    row.Container.Background = BrushTransparent;
                    row.Marker.Text = "✓";
                    row.Marker.Foreground = BrushDoneMarker;
                    row.Label.Foreground = BrushDoneText;
                    row.Label.FontWeight = FontWeights.Normal;
                    break;

                case StageItemStatus.InProgress:
                    row.Container.Background = BrushNowBg;
                    row.Marker.Text = "●";
                    row.Marker.Foreground = BrushNowMarker;
                    row.Label.Foreground = BrushNowText;
                    row.Label.FontWeight = FontWeights.SemiBold;
                    break;

                default:
                    row.Container.Background = BrushTransparent;
                    row.Marker.Text = "○";
                    row.Marker.Foreground = BrushPendingText;
                    row.Label.Foreground = BrushPendingText;
                    row.Label.FontWeight = FontWeights.Normal;
                    break;
            }
        }
    }

    private static string FormatMmSs(TimeSpan span)
    {
        int totalSec = Math.Max(0, (int)span.TotalSeconds);
        int min = totalSec / 60;
        int sec = totalSec % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{min:00}:{sec:00}");
    }

    private static LinearGradientBrush CreateGradient(string c0, string c1, string c2)
    {
        var brush = new LinearGradientBrush { StartPoint = new WpfPoint(0, 0), EndPoint = new WpfPoint(1, 0) };
        brush.GradientStops.Add(new GradientStop((WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(c0), 0));
        brush.GradientStops.Add(new GradientStop((WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(c1), 0.55));
        brush.GradientStops.Add(new GradientStop((WpfColor)System.Windows.Media.ColorConverter.ConvertFromString(c2), 1));
        brush.Freeze();
        return brush;
    }
}
