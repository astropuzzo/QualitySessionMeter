using CommunityToolkit.Mvvm.Input;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using PrepareImageParameters = NINA.Core.Utility.PrepareImageParameters;
using NINA.Image.Interfaces;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.ViewModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NINA.Plugin.QualitySessionMeter.UI;

[Export(typeof(IDockableVM))]
public sealed class QualitySessionMeterDockable : DockableVM, IDisposable {
    private readonly QualitySessionRuntime runtime;
    private readonly IImagingMediator imagingMediator;
    private readonly IImageDataFactory imageDataFactory;
#if QSM_DEVELOPMENT
    private bool lastSyntheticMode;
#endif

    public override bool IsTool { get; } = true;

    public ObservableCollection<FrameQualityResult> Frames { get; } = new();
    public ObservableCollection<SessionEvent> Events { get; } = new();
    public ObservableCollection<FrameQualityResult> BestAccepted { get; } = new();
    public ObservableCollection<FrameQualityResult> WorstAccepted { get; } = new();
    public ObservableCollection<FrameQualityResult> RejectedFrames { get; } = new();
    public QualitySettings Settings => runtime.Settings;

    public CalibrationSuggestion Calibration => runtime.CurrentCalibrationSuggestion;
    public bool CalibrationAvailable => Calibration?.Available == true;
    private bool CalibrationApplied => Calibration?.Applied == true;
    public Visibility CalibrationSuggestionVisibility => !showingPastNight && (CalibrationAvailable || CalibrationApplied) ? Visibility.Visible : Visibility.Collapsed;
    public string CalibrationStatus => CalibrationAvailable
        ? $"Worked out from {Calibration.SampleCount} stable accepted frames ({Calibration.Context})."
        : CalibrationApplied ? $"In use. The limits match {Calibration.SampleCount} stable accepted frames ({Calibration.Context})."
        : Calibration?.Reason ?? "No suggestion yet.";
    public string CalibrationValues => CalibrationAvailable || CalibrationApplied
        ? $"Guide RMS {Calibration.SuggestedMaxGuideRms:0.00}\", long excursion {Calibration.SuggestedExcursionThreshold:0.00}\", large jump {Calibration.SuggestedHardExcursionThreshold:0.00}\", star loss {Calibration.SuggestedMaxStarLossPercent:0.0}%, brighter sky reviewed from +{Calibration.SuggestedBackgroundIncreasePercent:0.0}%."
        : "";

    private FrameQualityResult selectedRejectedFrame;
    public FrameQualityResult SelectedRejectedFrame {
        get => selectedRejectedFrame;
        set {
            if (ReferenceEquals(selectedRejectedFrame, value)) return;
            selectedRejectedFrame = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(CanReviewSelectedRejected));
            RaisePropertyChanged(nameof(CanRestoreSelectedRejected));
            if (value != null) _ = OpenFrameInImageTabAsync(value);
        }
    }

    private string reviewMessage = "Select a rejected frame to review it in N.I.N.A.'s Image view.";
    public string ReviewMessage {
        get => reviewMessage;
        private set { reviewMessage = value ?? ""; RaisePropertyChanged(); }
    }

    public bool CanReviewSelectedRejected => SelectedRejectedFrame != null && !SelectedRejectedFrame.IsSyntheticFile;
    public bool CanRestoreSelectedRejected => CanReviewSelectedRejected && SelectedRejectedFrame.IsBadFileApplied;

    private FrameQualityResult currentFrame;
    public FrameQualityResult CurrentFrame {
        get => currentFrame;
        private set { currentFrame = value; RaisePropertyChanged(); RaisePropertyChanged(nameof(VerdictBrush)); RaisePropertyChanged(nameof(StarPreviewVisibility)); RaiseAllSummary(); }
    }

#if QSM_DEVELOPMENT
    private int syntheticDelayMs = 150;
    public int SyntheticDelayMs {
        get => syntheticDelayMs;
        set { syntheticDelayMs = Math.Clamp(value, 0, 5000); RaisePropertyChanged(); }
    }

#endif
    public System.Collections.Generic.IEnumerable<FrameQualityResult> SecondPassFrames => Frames.Where(x => x.ImageEvidence.Attempted).Reverse().Take(50);
    public int Captured => Frames.Count;
    public int Accepted => Frames.Count(x => x.Status == FrameStatus.Accepted);
    public int Warning => Frames.Count(x => x.Status == FrameStatus.Warning);
    public int Rejected => Frames.Count(x => x.Status == FrameStatus.Rejected);
    public int Learning => Frames.Count(x => x.Status == FrameStatus.Learning);
    public int Errors => Frames.Count(x => x.Status == FrameStatus.Error);
    public int Usable => Frames.Count(x => x.IsUsable);
    public int EventCount => Events.Count;
    public double AcceptanceRate => Usable + Rejected == 0 ? 0 : Usable * 100.0 / (Usable + Rejected);
    public double SessionQuality => Frames.Where(x => x.IsUsable).Select(x => x.OverallQuality).DefaultIfEmpty(0).Average();
    public double SessionConfidence => Frames.Where(x => x.IsUsable && !double.IsNaN(x.ConfidenceScore) && !double.IsInfinity(x.ConfidenceScore)).Select(x => x.ConfidenceScore).DefaultIfEmpty(0).Average();
    public string SessionFolder => showingPastNight ? pastSessionResult?.ReportFolder ?? "" : runtime.ActiveSessionFolder;
#if QSM_DEVELOPMENT
    public bool IsSyntheticMode => runtime.IsSyntheticMode;
    public bool IsSyntheticRunning => runtime.IsSyntheticRunning;
    public bool IsLiveMode => !runtime.IsSyntheticMode;
    public string SyntheticStatus => runtime.SyntheticStatus;
    public string SyntheticProgress => runtime.SyntheticTotal <= 0 ? "0 / 0" : $"{runtime.SyntheticProcessed} / {runtime.SyntheticTotal}";
    public string SyntheticLastScenario => runtime.SyntheticLastScenario;
    public string SyntheticFailureSummary => runtime.SyntheticFailureSummary;
#endif
    public string ModeText {
        get {
#if QSM_DEVELOPMENT
            if (runtime.IsSyntheticMode) return "SYNTHETIC LAB — NO CAMERA / NO REAL FILES";
#endif
            if (showingPastNight) return "A past night, checked with the limits in use now. No file in it was renamed or moved.";
            if (!Settings.Enabled) return "QSM is off. No frame is checked.";
            if (Settings.MonitorOnly) return $"Checking {ScopeText}. Monitor only: no file is renamed or moved.";
            return $"Checking {ScopeText}. A rejected file {RejectedFileText}.";
        }
    }

    private string ScopeText => Settings.MonitoringScope == MonitoringScope.AllLights
        ? "every saved LIGHT frame"
        : "Advanced Sequencer LIGHT frames";

    private string RejectedFileText => Settings.RejectedFileAction switch {
        RejectedFileAction.PrefixBad => "gets BAD_ in front of its name",
        RejectedFileAction.MoveToRejectedFolder => "is moved to a Rejected folder",
        _ => "stays where it is"
    };

    // Frozen brushes are free-threaded, so the panel can bind to them from any dispatcher.
    private static readonly Brush AcceptedBrush = Frozen(0x81, 0xC9, 0x95), ReviewBrush = Frozen(0xFD, 0xD6, 0x63),
        RejectedBrush = Frozen(0xF2, 0x8B, 0x82), NeutralBrush = Frozen(0x9A, 0xA0, 0xA6);
    private static Brush Frozen(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    public Brush VerdictBrush => CurrentFrame?.Status switch {
        FrameStatus.Accepted => AcceptedBrush,
        FrameStatus.Warning => ReviewBrush,
        FrameStatus.Rejected => RejectedBrush,
        _ => NeutralBrush
    };

    public Visibility StarPreviewVisibility => CurrentFrame?.ImageEvidence?.Available == true ? Visibility.Visible : Visibility.Collapsed;

    // Review of a past night.
    private CancellationTokenSource pastSessionCancel;
    private SessionReviewResult pastSessionResult;
    private bool pastSessionRunning;
    private double pastSessionProgress;
    private string pastSessionProgressText = "";
    public ObservableCollection<ReviewedFrame> PastSessionChanges { get; } = new();
    // While true, every card shows the reviewed night instead of the live session.
    private bool showingPastNight;
    public bool ShowingPastNight => showingPastNight;
    public Visibility PastNightVisibility => showingPastNight ? Visibility.Visible : Visibility.Collapsed;
    public string PastNightText => !showingPastNight || pastSessionResult == null ? ""
        : $"Showing a past night: {pastSessionResult.Frames.Count} frames from {pastSessionResult.Folder}. Live frames are still checked and recorded.";
    public bool CanShowPastNight => !showingPastNight && !PastSessionRunning && pastSessionResult?.Frames.Count > 0;
    public bool CanStartNewSession => !showingPastNight;
    public bool PastSessionRunning { get => pastSessionRunning; private set { pastSessionRunning = value; RaisePastSession(); } }
    public double PastSessionProgress { get => pastSessionProgress; private set { pastSessionProgress = value; RaisePropertyChanged(); } }
    public string PastSessionProgressText { get => pastSessionProgressText; private set { pastSessionProgressText = value ?? ""; RaisePropertyChanged(); } }
    public string PastSessionSummary => pastSessionResult == null ? "" : string.Join(Environment.NewLine, pastSessionResult.Summary());
    public bool PastSessionHasReport => !PastSessionRunning && !string.IsNullOrEmpty(pastSessionResult?.ReportFolder);
    public Visibility PastSessionIdleVisibility => PastSessionRunning ? Visibility.Collapsed : Visibility.Visible;
    public Visibility PastSessionRunningVisibility => PastSessionRunning ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PastSessionResultVisibility => !PastSessionRunning && pastSessionResult != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PastSessionChangesVisibility => !PastSessionRunning && PastSessionChanges.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void RaisePastSession() {
        RaisePropertyChanged(nameof(PastSessionRunning));
        RaisePropertyChanged(nameof(CanShowPastNight));
        RaisePropertyChanged(nameof(PastSessionSummary));
        RaisePropertyChanged(nameof(PastSessionHasReport));
        RaisePropertyChanged(nameof(PastSessionIdleVisibility));
        RaisePropertyChanged(nameof(PastSessionRunningVisibility));
        RaisePropertyChanged(nameof(PastSessionResultVisibility));
        RaisePropertyChanged(nameof(PastSessionChangesVisibility));
    }

    private async Task ReviewPastSessionAsync() {
        if (PastSessionRunning) return;
        // A review keeps processor and disk busy, and the live star checks give up after a fixed time.
        if (runtime.IsSequenceRunning) {
            pastSessionResult = new SessionReviewResult { Problem = "A sequence is running. Review a past night when no sequence is capturing, so the frames being taken now are checked at full speed." };
            PastSessionChanges.Clear();
            RaisePastSession();
            return;
        }
        // A file picker, not a folder picker: a folder picker hides the frames, so the folder looks empty.
        var dialog = new Microsoft.Win32.OpenFileDialog {
            Title = "Choose one LIGHT frame of the night. QSM checks every frame in its folder.",
            Filter = "FITS or XISF frames|*.fits;*.fit;*.fts;*.xisf|All files|*.*", Multiselect = false, CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;
        string folder = Path.GetDirectoryName(dialog.FileName);
        if (showingPastNight) ShowLiveSession();

        pastSessionCancel = new CancellationTokenSource();
        pastSessionResult = null;
        PastSessionChanges.Clear();
        PastSessionProgress = 0;
        PastSessionProgressText = "Reading the frames in that folder…";
        PastSessionRunning = true;
        try {
            // Created here, on the panel's thread, so progress arrives on it.
            var progress = new Progress<ReviewProgress>(p => {
                PastSessionProgress = p.Total > 0 ? 100.0 * p.Done / p.Total : 0;
                PastSessionProgressText = p.Done >= p.Total ? "Writing the report…" : $"Frame {p.Done + 1} of {p.Total}: {p.File}";
            });
            var source = new NinaReviewPixelSource(imageDataFactory, profileService);
            pastSessionResult = await Task.Run(() => new SessionReviewer(SignalWeightHistory.Shared).RunAsync(folder, source, Settings, progress, pastSessionCancel.Token));
            foreach (var change in pastSessionResult.Changes) PastSessionChanges.Add(change);
            // A sequence that started meanwhile keeps the panel; the night stays one click away.
            if (pastSessionResult.Frames.Count > 0 && !runtime.IsSequenceRunning) showNightWhenDone = true;
        } catch (Exception ex) {
            pastSessionResult = new SessionReviewResult { Problem = "The review could not be completed: " + ex.Message };
            NINA.Core.Utility.Logger.Error(ex);
        } finally {
            pastSessionCancel.Dispose();
            pastSessionCancel = null;
            PastSessionRunning = false;
        }
        if (showNightWhenDone) { showNightWhenDone = false; ShowPastNight(); }
    }

    private bool showNightWhenDone;

    private void ShowPastNight() {
        if (pastSessionResult == null || pastSessionResult.Frames.Count == 0) return;
        showingPastNight = true;
        ShowFrames(pastSessionResult.Frames.Select(f => f.Result));
    }

    private void ShowLiveSession() {
        if (!showingPastNight) return;
        showingPastNight = false;
        ShowFrames(runtime.Store.Results);
    }

    private void ShowFrames(IEnumerable<FrameQualityResult> frames) {
        // A selection from the other session must not survive: frame numbers repeat between nights.
        selectedRejectedFrame = null;
        ReviewMessage = "Select a rejected frame to review it in N.I.N.A.'s Image view.";
        Frames.Clear();
        foreach (var frame in frames.TakeLast(500)) Frames.Add(frame);
        CurrentFrame = Frames.LastOrDefault();
        RefreshDerivedViews();
        RaiseAllSummary();
        RaiseCalibrationSummary();
        RaisePastSession();
        RaisePropertyChanged(nameof(ShowingPastNight));
        RaisePropertyChanged(nameof(PastNightVisibility));
        RaisePropertyChanged(nameof(PastNightText));
        RaisePropertyChanged(nameof(CanStartNewSession));
    }

    private void CancelPastSession() => pastSessionCancel?.Cancel();

    private void OpenPastSessionReport() {
        string folder = pastSessionResult?.ReportFolder;
        if (string.IsNullOrWhiteSpace(folder)) return;
        string report = Path.Combine(folder, "report.html");
        if (File.Exists(report)) Process.Start(new ProcessStartInfo { FileName = report, UseShellExecute = true });
    }

    private void OpenPastSessionFolder() {
        string folder = pastSessionResult?.ReportFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    public ICommand ReviewPastSessionCommand { get; }
    public ICommand ShowPastNightCommand { get; }
    public ICommand ShowLiveSessionCommand { get; }
    public ICommand CancelPastSessionCommand { get; }
    public ICommand OpenPastSessionReportCommand { get; }
    public ICommand OpenPastSessionFolderCommand { get; }

    public ICommand ResetSessionCommand { get; }
    public ICommand OpenSessionFolderCommand { get; }
    public ICommand OpenReportCommand { get; }
    public ICommand OpenSelectedRejectedCommand { get; }
    public ICommand RestoreSelectedRejectedCommand { get; }
    public ICommand ApplyCalibrationCommand { get; }
    public ICommand IgnoreCalibrationCommand { get; }
#if QSM_DEVELOPMENT
    public ICommand RunSyntheticSessionCommand { get; }
    public ICommand StopSyntheticSessionCommand { get; }
    public ICommand ReturnToLiveCommand { get; }
#endif

    [ImportingConstructor]
    public QualitySessionMeterDockable(
        IProfileService profileService,
        IImageSaveMediator imageSaveMediator,
        IGuiderMediator guiderMediator,
        ISequenceMediator sequenceMediator,
        IImagingMediator imagingMediator,
        IImageDataFactory imageDataFactory) : base(profileService) {

        Title = PluginConstants.DisplayName;
        ImageGeometry = PluginIcon.CreateMeterGeometry();
        this.imagingMediator = imagingMediator ?? throw new ArgumentNullException(nameof(imagingMediator));
        this.imageDataFactory = imageDataFactory ?? throw new ArgumentNullException(nameof(imageDataFactory));

        var accessor = new PluginOptionsAccessor(profileService, PluginConstants.Identifier);
        var settings = new QualitySettings(accessor);
        runtime = QualitySessionRuntimeRegistry.GetOrCreate(profileService, imageSaveMediator, guiderMediator, sequenceMediator, settings);
#if QSM_DEVELOPMENT
        lastSyntheticMode = runtime.IsSyntheticMode;
#endif

        ReloadLiveFrames();

        runtime.FrameProcessed += RuntimeFrameProcessed;
        runtime.FrameReviewChanged += RuntimeFrameReviewChanged;
        runtime.FramesReclassified += RuntimeFramesReclassified;
        runtime.CalibrationSuggestionChanged += RuntimeCalibrationSuggestionChanged;
#if QSM_DEVELOPMENT
        runtime.SyntheticStateChanged += RuntimeSyntheticStateChanged;
#endif
        Settings.PropertyChanged += SettingsChanged;

        ResetSessionCommand = new RelayCommand(ResetSession);
        OpenSessionFolderCommand = new RelayCommand(OpenSessionFolder);
        OpenReportCommand = new RelayCommand(OpenReport);
        OpenSelectedRejectedCommand = new AsyncRelayCommand(OpenSelectedRejectedAsync);
        RestoreSelectedRejectedCommand = new AsyncRelayCommand(RestoreSelectedRejectedAsync);
        ApplyCalibrationCommand = new RelayCommand(runtime.ApplyCurrentCalibrationSuggestion);
        ReviewPastSessionCommand = new AsyncRelayCommand(ReviewPastSessionAsync);
        ShowPastNightCommand = new RelayCommand(ShowPastNight);
        ShowLiveSessionCommand = new RelayCommand(ShowLiveSession);
        CancelPastSessionCommand = new RelayCommand(CancelPastSession);
        OpenPastSessionReportCommand = new RelayCommand(OpenPastSessionReport);
        OpenPastSessionFolderCommand = new RelayCommand(OpenPastSessionFolder);
        IgnoreCalibrationCommand = new RelayCommand(runtime.IgnoreCurrentCalibrationSuggestion);
#if QSM_DEVELOPMENT
        RunSyntheticSessionCommand = new AsyncRelayCommand(RunSyntheticSessionAsync);
        StopSyntheticSessionCommand = new RelayCommand(runtime.StopSyntheticSession);
        ReturnToLiveCommand = new RelayCommand(ReturnToLive);
#endif
    }

#if QSM_DEVELOPMENT
    private async Task RunSyntheticSessionAsync() {
        if (!runtime.IsSyntheticMode) {
            Frames.Clear();
            CurrentFrame = null;
            RefreshDerivedViews();
        }
        await runtime.RunCanonicalSyntheticSessionAsync(SyntheticDelayMs);
        RefreshDerivedViews();
        RaiseAllSummary();
    }

    private void ReturnToLive() => runtime.ExitSyntheticMode();

#endif
    private async Task OpenSelectedRejectedAsync() {
        if (SelectedRejectedFrame == null) return;
        await OpenFrameInImageTabAsync(SelectedRejectedFrame);
    }

    private async Task OpenFrameInImageTabAsync(FrameQualityResult frame) {
        if (frame == null) return;
        if (frame.IsSyntheticFile) {
            ReviewMessage = "Synthetic frame: there is no FITS/XISF file to load into the Image view.";
            return;
        }

        var path = ResolveExistingFramePath(frame);
        if (string.IsNullOrWhiteSpace(path)) {
            ReviewMessage = $"File not found for frame #{frame.FrameIndex}: {frame.FileName}";
            return;
        }

        try {
            ReviewMessage = $"Loading {Path.GetFileName(path)} into N.I.N.A. Image…";
            var data = await imageDataFactory.CreateFromFile(path, 16, false, CancellationToken.None);
            data = FrameReviewImage.Prepare(data, imageDataFactory);
            var rendered = await imagingMediator.PrepareImage(data, new PrepareImageParameters(true, false), CancellationToken.None);
            if (rendered?.Image != null) imagingMediator.SetImage(rendered.Image);
            ReviewMessage = $"Loaded {Path.GetFileName(path)} · {frame.StatusLabel} · {frame.ReasonText}";
        } catch (Exception ex) {
            ReviewMessage = $"Could not load {frame.FileName}: {ex.Message}";
        }
    }

    private async Task RestoreSelectedRejectedAsync() {
        var frame = SelectedRejectedFrame;
        if (frame == null) return;
        if (frame.IsSyntheticFile) {
            ReviewMessage = "Synthetic frames do not have a real BAD_ file to restore.";
            return;
        }
        if (!frame.IsBadFileApplied) {
            ReviewMessage = $"{frame.FileName} was not renamed or moved; nothing to undo.";
            return;
        }

        try {
            var restored = await runtime.RestoreRejectedFileAsync(frame);
            ReviewMessage = $"File restored as {Path.GetFileName(restored)}. The recorded verdict stays REJECTED.";
            RefreshDerivedViews();
            RaisePropertyChanged(nameof(CanRestoreSelectedRejected));
        } catch (Exception ex) {
            ReviewMessage = $"Could not restore {frame.FileName}: {ex.Message}";
        }
    }

    private static string ResolveExistingFramePath(FrameQualityResult frame) {
        foreach (var candidate in new[] { frame?.FinalPath, frame?.OriginalPath }) {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return candidate;
        }
        return "";
    }

    private void RuntimeFrameReviewChanged(object sender, FrameQualityResult frame) {
        void Apply() {
            if (showingPastNight) return;
            RefreshDerivedViews();
            RaisePropertyChanged(nameof(CanRestoreSelectedRejected));
            RaiseAllSummary();
        }
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke((Action)Apply);
        else Apply();
    }

    private void RuntimeFramesReclassified(object sender, IReadOnlyList<FrameReclassification> changes) {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke((Action)ReloadLiveFrames);
        else ReloadLiveFrames();
    }

    private void RuntimeCalibrationSuggestionChanged(object sender, EventArgs e) {
        void Apply() => RaiseCalibrationSummary();
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke((Action)Apply);
        else Apply();
    }

    private void RaiseCalibrationSummary() {
        RaisePropertyChanged(nameof(Calibration));
        RaisePropertyChanged(nameof(CalibrationAvailable));
        RaisePropertyChanged(nameof(CalibrationSuggestionVisibility));
        RaisePropertyChanged(nameof(CalibrationStatus));
        RaisePropertyChanged(nameof(CalibrationValues));
    }

    private void ReloadLiveFrames() {
        if (showingPastNight) { ShowLiveSession(); return; }
        Frames.Clear();
        foreach (var frame in runtime.Store.Results.TakeLast(500)) Frames.Add(frame);
        CurrentFrame = Frames.LastOrDefault();
        RefreshDerivedViews();
        RaiseAllSummary();
    }

    private void RuntimeFrameProcessed(object sender, FrameQualityResult frame) {
        void Apply() {
            // A frame taken now matters more than an old night; the store already holds it.
            if (showingPastNight) { ShowLiveSession(); return; }
            Frames.Add(frame);
            while (Frames.Count > 500) Frames.RemoveAt(0);
            CurrentFrame = frame;
            RefreshDerivedViews();
            RaiseAllSummary();
            RaiseCalibrationSummary();
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke((Action)Apply);
        else Apply();
    }

#if QSM_DEVELOPMENT
    private void RuntimeSyntheticStateChanged(object sender, EventArgs e) {
        void Apply() {
            bool nowSynthetic = runtime.IsSyntheticMode;
            if (nowSynthetic && showingPastNight) ShowLiveSession();
            if (nowSynthetic && !lastSyntheticMode) {
                Frames.Clear();
                CurrentFrame = null;
                RefreshDerivedViews();
            } else if (!nowSynthetic && lastSyntheticMode) {
                lastSyntheticMode = false;
                ReloadLiveFrames();
                return;
            }

            lastSyntheticMode = nowSynthetic;
            RaisePropertyChanged(nameof(IsSyntheticMode));
            RaisePropertyChanged(nameof(IsSyntheticRunning));
            RaisePropertyChanged(nameof(IsLiveMode));
            RaisePropertyChanged(nameof(SyntheticStatus));
            RaisePropertyChanged(nameof(SyntheticProgress));
            RaisePropertyChanged(nameof(SyntheticLastScenario));
            RaisePropertyChanged(nameof(SyntheticFailureSummary));
            RaisePropertyChanged(nameof(SessionFolder));
            RaisePropertyChanged(nameof(ModeText));
            RaiseCalibrationSummary();
            RaiseAllSummary();
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke((Action)Apply);
        else Apply();
    }

#endif

    private void SettingsChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e) {
        RaisePropertyChanged(nameof(ModeText));
        RaiseCalibrationSummary();
    }

    private void RefreshDerivedViews() {
        RaisePropertyChanged(nameof(SecondPassFrames));
        BestAccepted.Clear();
        foreach (var frame in Frames.Where(x => x.Status == FrameStatus.Accepted)
                     .OrderByDescending(x => x.OverallQuality).ThenByDescending(x => x.ConfidenceScore).Take(5)) BestAccepted.Add(frame);

        WorstAccepted.Clear();
        foreach (var frame in Frames.Where(x => x.Status == FrameStatus.Accepted)
                     .OrderBy(x => x.OverallQuality).ThenBy(x => x.ConfidenceScore).Take(5)) WorstAccepted.Add(frame);

        var selectedIndex = SelectedRejectedFrame?.FrameIndex;
        RejectedFrames.Clear();
        foreach (var frame in Frames.Where(x => x.Status == FrameStatus.Rejected).OrderByDescending(x => x.FrameIndex).Take(80)) RejectedFrames.Add(frame);
        if (selectedIndex.HasValue) selectedRejectedFrame = RejectedFrames.FirstOrDefault(x => x.FrameIndex == selectedIndex.Value);
        RaisePropertyChanged(nameof(SelectedRejectedFrame));
        RaisePropertyChanged(nameof(CanReviewSelectedRejected));
        RaisePropertyChanged(nameof(CanRestoreSelectedRejected));

        var grouper = new EventGroupingEngine();
        foreach (var frame in Frames) grouper.Add(frame);
        Events.Clear();
        foreach (var e in grouper.Events.TakeLast(12)) Events.Add(e);

        RaisePropertyChanged(nameof(EventCount));
        RaisePropertyChanged(nameof(SessionConfidence));
    }

    private void ResetSession() {
        // It clears the live references, not the night on screen.
        if (showingPastNight) return;
#if QSM_DEVELOPMENT
        if (runtime.IsSyntheticMode) return;
#endif
        runtime.ResetSession();
        Frames.Clear();
        CurrentFrame = null;
        RefreshDerivedViews();
        RaiseAllSummary();
        RaiseCalibrationSummary();
    }

    private void OpenSessionFolder() {
        var path = SessionFolder;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }

    private void OpenReport() {
        var folder = SessionFolder;
        if (string.IsNullOrWhiteSpace(folder)) return;
        var path = Path.Combine(folder, "report.html");
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }

    private void RaiseAllSummary() {
        RaisePropertyChanged(nameof(Captured));
        RaisePropertyChanged(nameof(Accepted));
        RaisePropertyChanged(nameof(Warning));
        RaisePropertyChanged(nameof(Rejected));
        RaisePropertyChanged(nameof(Learning));
        RaisePropertyChanged(nameof(Errors));
        RaisePropertyChanged(nameof(Usable));
        RaisePropertyChanged(nameof(EventCount));
        RaisePropertyChanged(nameof(AcceptanceRate));
        RaisePropertyChanged(nameof(SessionQuality));
        RaisePropertyChanged(nameof(SessionConfidence));
        RaisePropertyChanged(nameof(SessionFolder));
        RaisePropertyChanged(nameof(ModeText));
#if QSM_DEVELOPMENT
        RaisePropertyChanged(nameof(IsSyntheticMode));
        RaisePropertyChanged(nameof(IsSyntheticRunning));
        RaisePropertyChanged(nameof(IsLiveMode));
        RaisePropertyChanged(nameof(SyntheticStatus));
        RaisePropertyChanged(nameof(SyntheticProgress));
        RaisePropertyChanged(nameof(SyntheticLastScenario));
        RaisePropertyChanged(nameof(SyntheticFailureSummary));
#endif
    }

    public void Dispose() {
        runtime.FrameProcessed -= RuntimeFrameProcessed;
        runtime.FrameReviewChanged -= RuntimeFrameReviewChanged;
        runtime.FramesReclassified -= RuntimeFramesReclassified;
        runtime.CalibrationSuggestionChanged -= RuntimeCalibrationSuggestionChanged;
#if QSM_DEVELOPMENT
        runtime.SyntheticStateChanged -= RuntimeSyntheticStateChanged;
#endif
        Settings.PropertyChanged -= SettingsChanged;
    }
}
