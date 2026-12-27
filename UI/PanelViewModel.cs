using NINA.Equipment.Interfaces.Mediator;
using NINA.Image.Interfaces;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Profile.Interfaces;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using PrepareImageParameters = NINA.Core.Utility.PrepareImageParameters;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>What the QSM panel shows: the last frame, the session, the frame list, and a past night when one is open.</summary>
public sealed class PanelViewModel : INotifyPropertyChanged, IDisposable {
    private const int ShownFrames = 500;
    private readonly QualitySessionRuntime runtime;
    private readonly IImagingMediator imagingMediator;
    private readonly IImageDataFactory imageDataFactory;
    private readonly IProfileService profileService;

    public PanelViewModel(QualitySessionRuntime runtime, IImagingMediator imagingMediator, IImageDataFactory imageDataFactory, IProfileService profileService) {
        this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        this.imagingMediator = imagingMediator;
        this.imageDataFactory = imageDataFactory;
        this.profileService = profileService;

        ShowLastFrameCommand = new QsmCommand(() => SelectedFrame = null);
        TurnOnCommand = new QsmCommand(() => Settings.Enabled = true);
        ResetSessionCommand = new QsmCommand(ResetSession);
        OpenReportCommand = new QsmCommand(() => OpenFile(SessionFolder, "report.html"));
        OpenSessionFolderCommand = new QsmCommand(() => OpenFolder(SessionFolder));
        OpenSelectedCommand = new QsmCommand(() => OpenInImageTabAsync(SelectedFrame));
        RestoreSelectedCommand = new QsmCommand(RestoreSelectedAsync);
        ApplyCalibrationCommand = new QsmCommand(runtime.ApplyCurrentCalibrationSuggestion);
        IgnoreCalibrationCommand = new QsmCommand(runtime.IgnoreCurrentCalibrationSuggestion);
        ReviewPastSessionCommand = new QsmCommand(ChoosePastNightAsync);
        CancelPastSessionCommand = new QsmCommand(() => pastNightCancel?.Cancel());
        ShowPastNightCommand = new QsmCommand(ShowPastNight);
        ShowLiveSessionCommand = new QsmCommand(ShowLiveSession);
        OpenPastSessionReportCommand = new QsmCommand(() => OpenFile(pastNight?.ReportFolder, "report.html"));
        OpenPastSessionFolderCommand = new QsmCommand(() => OpenFolder(pastNight?.ReportFolder));

        runtime.FrameProcessed += FrameProcessed;
        runtime.FrameReviewChanged += FrameReviewChanged;
        runtime.FramesReclassified += FramesReclassified;
        runtime.CalibrationSuggestionChanged += SuggestionChanged;
        runtime.SessionReset += SessionReset;
        Settings.PropertyChanged += SettingsChanged;
        LoadLiveFrames();
    }

    public QualitySettings Settings => runtime.Settings;
    /// <summary>The newest frames, as many as the list and the strip can show. Totals count the whole session.</summary>
    public ObservableCollection<FrameQualityResult> Frames { get; } = new();
    private IReadOnlyList<FrameQualityResult> session = Array.Empty<FrameQualityResult>();
    public ObservableCollection<FrameQualityResult> ListedFrames { get; } = new();
    public ObservableCollection<SessionEvent> Events { get; } = new();

    // Last frame

    private FrameQualityResult currentFrame;
    public FrameQualityResult CurrentFrame { get => currentFrame; private set { currentFrame = value; Raise(); } }
    /// <summary>The frame the top card explains: the one picked in the list or the strip, otherwise the newest.</summary>
    public FrameQualityResult ShownFrame => SelectedFrame ?? CurrentFrame;
    public string ShownTitle => SelectedFrame == null || ReferenceEquals(SelectedFrame, CurrentFrame) ? "Last frame" : $"Frame {SelectedFrame.FrameIndex}";
    public Visibility BackToLastVisibility => Shown(SelectedFrame != null && !ReferenceEquals(SelectedFrame, CurrentFrame));
    public Visibility HasFrame => Shown(CurrentFrame != null);
    public Visibility OffVisibility => Shown(!Settings.Enabled && !showingPastNight);
    public Visibility WaitingVisibility => Shown(Settings.Enabled && CurrentFrame == null);
    public Visibility StarPreviewVisibility => Shown(ShownFrame?.ImageEvidence?.Available == true);
    public Visibility ExpertVisibility => Shown(Settings.IsExpert);
    public Visibility SimpleVisibility => Shown(Settings.IsSimple);
    private static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public string ModeText {
        get {
            if (showingPastNight) return $"Past night, judged with the limits in use now ({Settings.StrictnessTitle}).";
            string scope = Settings.MonitoringScope == MonitoringScope.AllLights ? "every saved LIGHT frame" : "LIGHT frames of the Advanced Sequencer";
            string files = Settings.RejectedFileChoice switch {
                1 => "Rejected files get BAD_ in front of the name.",
                2 => "Rejected files move to a Rejected folder.",
                _ => "Rejected files are only marked in the report."
            };
            return $"{Settings.StrictnessTitle}. Checking {scope}. {files}";
        }
    }

    // Session

    public int Accepted => Count(FrameStatus.Accepted);
    public int Review => Count(FrameStatus.Warning);
    public int Rejected => Count(FrameStatus.Rejected);
    public int Provisional => Count(FrameStatus.Learning);
    public int NotAssessed => Count(FrameStatus.Error);
    private int Count(FrameStatus status) => session.Count(f => f.Status == status);
    public Visibility ProvisionalVisibility => Shown(Provisional > 0);
    public Visibility NotAssessedVisibility => Shown(NotAssessed > 0);
    public GridLength AcceptedShare => new(Accepted, GridUnitType.Star);
    public GridLength ReviewShare => new(Review, GridUnitType.Star);
    public GridLength RejectedShare => new(Rejected, GridUnitType.Star);
    public GridLength OtherShare => new(Provisional + NotAssessed, GridUnitType.Star);
    public string SessionTitle => showingPastNight ? "That night" : "This session";
    public string SessionLine {
        get {
            if (session.Count == 0) return "No frame yet.";
            int kept = Accepted + Review, judged = kept + Rejected;
            string line = $"{session.Count} {(session.Count == 1 ? "frame" : "frames")}";
            if (judged > 0) line += $", {100.0 * kept / judged:0}% of the judged ones kept";
            double hours = session.Where(f => f.IsUsable).Sum(f => f.ExposureSeconds) / 3600;
            if (hours > 0) line += $", {hours:0.0} h of good exposure";
            return line + ".";
        }
    }

    // Frame list

    private int frameFilter;
    /// <summary>0 all, 1 rejected, 2 to review.</summary>
    public int FrameFilter { get => frameFilter; set { frameFilter = value; Raise(); RefreshList(); } }
    private FrameQualityResult selectedFrame;
    public FrameQualityResult SelectedFrame {
        get => selectedFrame;
        set {
            if (ReferenceEquals(selectedFrame, value)) return;
            selectedFrame = value;
            RaiseSelection();
        }
    }
    public bool CanOpenSelected => SelectedFrame != null;
    public bool CanRestoreSelected => SelectedFrame?.IsBadFileApplied == true;
    private const string ListHint = "Select a frame to see above why it was kept or rejected.";
    private string listMessage = ListHint;
    public string ListMessage { get => listMessage; private set { listMessage = value ?? ""; Raise(); } }
    private void RaiseSelection() {
        foreach (string name in new[] { nameof(SelectedFrame), nameof(CanOpenSelected), nameof(CanRestoreSelected), nameof(ShownFrame), nameof(ShownTitle),
            nameof(BackToLastVisibility), nameof(StarPreviewVisibility) }) Raise(name);
    }

    private void RefreshList() {
        int? selected = SelectedFrame?.FrameIndex;
        ListedFrames.Clear();
        // Newest first: the frame just taken is the one people look for.
        foreach (var frame in Frames.Reverse().Where(f => frameFilter == 0 || (frameFilter == 1 ? f.Status == FrameStatus.Rejected : f.Status == FrameStatus.Warning))) ListedFrames.Add(frame);
        selectedFrame = ListedFrames.FirstOrDefault(f => f.FrameIndex == selected);
        RaiseSelection();
        Raise(nameof(EmptyListText));
    }
    public string EmptyListText => ListedFrames.Count > 0 ? "" : Frames.Count == 0 ? "No frame yet." : frameFilter == 1 ? "No frame was rejected." : "No frame needs a review.";

    private async Task OpenInImageTabAsync(FrameQualityResult frame) {
        if (frame == null) return;
        string path = new[] { frame.FinalPath, frame.OriginalPath }.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
        if (path == null) { ListMessage = $"The file of frame {frame.FrameIndex} is no longer there: {frame.FileName}"; return; }
        try {
            ListMessage = $"Opening {Path.GetFileName(path)}…";
            var data = await Compatibility.HostApi.LoadImage(imageDataFactory, path, false, CancellationToken.None);
            data = FrameReviewImage.Prepare(data, imageDataFactory);
            var rendered = await imagingMediator.PrepareImage(data, new PrepareImageParameters(true, false), CancellationToken.None);
            if (rendered?.Image != null) imagingMediator.SetImage(rendered.Image);
            ListMessage = $"{Path.GetFileName(path)} is open in the Image tab.";
        } catch (Exception ex) { ListMessage = $"Could not open {frame.FileName}: {ex.Message}"; }
    }

    private async Task RestoreSelectedAsync() {
        var frame = SelectedFrame;
        if (frame?.IsBadFileApplied != true) return;
        try {
            string restored = await runtime.RestoreRejectedFileAsync(frame);
            ListMessage = $"The file is back as {Path.GetFileName(restored)}. The report still says rejected.";
        } catch (Exception ex) { ListMessage = $"Could not undo it for {frame.FileName}: {ex.Message}"; }
        RaiseSelection();
    }

    // Suggested limits, Expert only

    public CalibrationSuggestion Calibration => runtime.CurrentCalibrationSuggestion;
    public bool CalibrationAvailable => Calibration?.Available == true;
    public Visibility CalibrationVisibility => Shown(Settings.IsExpert && !showingPastNight && (CalibrationAvailable || Calibration?.Applied == true));
    public string CalibrationStatus => CalibrationAvailable ? $"Worked out from {Calibration.SampleCount} steady accepted frames ({Calibration.Context})."
        : Calibration?.Applied == true ? $"In use. Your limits match {Calibration.SampleCount} steady accepted frames ({Calibration.Context})." : "";
    public string CalibrationValues => CalibrationAvailable || Calibration?.Applied == true
        ? $"Guide RMS {Calibration.SuggestedMaxGuideRms:0.00}\", long excursion {Calibration.SuggestedExcursionThreshold:0.00}\", large jump {Calibration.SuggestedHardExcursionThreshold:0.00}\", star loss {Calibration.SuggestedMaxStarLossPercent:0}%, brighter sky reviewed from +{Calibration.SuggestedBackgroundIncreasePercent:0}%." : "";

    // Session report

    public string SessionFolder => showingPastNight ? pastNight?.ReportFolder ?? "" : runtime.ActiveSessionFolder;
    public bool HasReport => !string.IsNullOrWhiteSpace(SessionFolder);
    public string ReportText => !string.IsNullOrEmpty(runtime.SessionStorageError) && !showingPastNight ? runtime.SessionStorageError
        : HasReport ? SessionFolder : "The report is written with the first checked frame.";

    private static void OpenFile(string folder, string name) {
        if (string.IsNullOrWhiteSpace(folder)) return;
        string path = Path.Combine(folder, name);
        if (File.Exists(path)) Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }
    private static void OpenFolder(string folder) {
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    private void ResetSession() {
        // It clears the live references, not the night on screen.
        if (!showingPastNight) runtime.ResetSession();
    }

    // Past night

    private CancellationTokenSource pastNightCancel;
    private SessionReviewResult pastNight;
    private bool pastNightRunning, showingPastNight;
    private double pastNightProgress;
    private string pastNightProgressText = "";
    public ObservableCollection<ReviewedFrame> PastSessionChanges { get; } = new();
    public Visibility PastNightVisibility => Shown(showingPastNight);
    public string PastNightText => showingPastNight ? $"Past night: {pastNight.Frames.Count} frames from {pastNight.Folder}. Live frames are still checked." : "";
    public bool CanShowPastNight => !showingPastNight && !pastNightRunning && pastNight?.Frames.Count > 0;
    public bool CanStartNewSession => !showingPastNight && Frames.Count > 0;
    public double PastSessionProgress { get => pastNightProgress; private set { pastNightProgress = value; Raise(); } }
    public string PastSessionProgressText { get => pastNightProgressText; private set { pastNightProgressText = value; Raise(); } }
    public string PastSessionSummary => pastNight == null ? "" : string.Join(Environment.NewLine, pastNight.Summary());
    public bool PastSessionHasReport => !pastNightRunning && !string.IsNullOrEmpty(pastNight?.ReportFolder);
    public Visibility PastSessionIdleVisibility => Shown(!pastNightRunning);
    public Visibility PastSessionRunningVisibility => Shown(pastNightRunning);
    public Visibility PastSessionResultVisibility => Shown(!pastNightRunning && pastNight != null);
    public Visibility PastSessionChangesVisibility => Shown(!pastNightRunning && PastSessionChanges.Count > 0);

    private async Task ChoosePastNightAsync() {
        if (pastNightRunning) return;
        // A review keeps processor and disk busy, and the live star checks give up after a fixed time.
        if (runtime.IsSequenceRunning) {
            pastNight = new SessionReviewResult { Problem = "A sequence is running. Review a past night when nothing is being captured, so the new frames are checked at full speed." };
            PastSessionChanges.Clear();
            RaiseAll();
            return;
        }
        // A file picker, not a folder picker: a folder picker hides the frames, so the folder looks empty.
        var dialog = new Microsoft.Win32.OpenFileDialog {
            Title = "Choose one LIGHT frame of the night. QSM checks every frame in its folder.",
            Filter = "FITS or XISF frames|*.fits;*.fit;*.fts;*.xisf|All files|*.*", Multiselect = false, CheckFileExists = true
        };
        if (dialog.ShowDialog() == true) await ReviewNightAsync(Path.GetDirectoryName(dialog.FileName), new NinaReviewPixelSource(imageDataFactory, profileService));
    }

    public async Task ReviewNightAsync(string folder, IReviewPixelSource source, string reportRoot = null, SignalWeightHistory history = null) {
        ShowLiveSession();
        pastNightCancel = new CancellationTokenSource();
        pastNight = null;
        PastSessionChanges.Clear();
        PastSessionProgress = 0;
        PastSessionProgressText = "Reading the frames in that folder…";
        pastNightRunning = true;
        RaiseAll();
        bool show = false;
        try {
            // Created here, on the panel's thread, so progress arrives on it.
            var progress = new Progress<ReviewProgress>(p => {
                PastSessionProgress = p.Total > 0 ? 100.0 * p.Done / p.Total : 0;
                PastSessionProgressText = p.Done >= p.Total ? "Writing the report…" : $"Frame {p.Done + 1} of {p.Total}: {p.File}";
            });
            var token = pastNightCancel.Token;
            pastNight = await Task.Run(() => new SessionReviewer(history ?? SignalWeightHistory.Shared).RunAsync(folder, source, Settings, progress, token, reportRoot));
            foreach (var change in pastNight.Changes) PastSessionChanges.Add(change);
            // A sequence that started meanwhile keeps the panel; the night stays one click away.
            show = pastNight.Frames.Count > 0 && !runtime.IsSequenceRunning;
        } catch (Exception ex) {
            pastNight = new SessionReviewResult { Problem = "The review could not be completed: " + ex.Message };
            NINA.Core.Utility.Logger.Error(ex);
        } finally {
            pastNightCancel.Dispose();
            pastNightCancel = null;
            pastNightRunning = false;
        }
        if (show) ShowPastNight(); else RaiseAll();
    }

    private void ShowPastNight() {
        if (pastNight == null || pastNight.Frames.Count == 0) return;
        showingPastNight = true;
        Load(pastNight.Frames.Select(f => f.Result).ToArray());
    }

    private void ShowLiveSession() {
        if (!showingPastNight) return;
        showingPastNight = false;
        LoadLiveFrames();
    }

    // Updates

    private void LoadLiveFrames() => Load(runtime.Store.Results);

    private void Load(IReadOnlyList<FrameQualityResult> frames) {
        session = frames;
        // Frame numbers repeat between nights, so a selection must not carry over.
        selectedFrame = null;
        ListMessage = ListHint;
        Frames.Clear();
        foreach (var frame in frames.TakeLast(ShownFrames)) Frames.Add(frame);
        CurrentFrame = Frames.LastOrDefault();
        Refresh();
    }

    private void Refresh() {
        RefreshList();
        var grouper = new EventGroupingEngine();
        foreach (var frame in Frames) grouper.Add(frame);
        Events.Clear();
        foreach (var e in grouper.Events.TakeLast(12)) Events.Add(e);
        RaiseAll();
    }

    private static void OnPanelThread(Action action) {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess()) dispatcher.BeginInvoke(action);
        else action();
    }

    private void FrameProcessed(object sender, FrameQualityResult frame) => OnPanelThread(() => {
        // A frame taken now matters more than an old night; the store already holds it.
        if (showingPastNight) { ShowLiveSession(); return; }
        session = runtime.Store.Results;
        Frames.Add(frame);
        while (Frames.Count > ShownFrames) Frames.RemoveAt(0);
        CurrentFrame = frame;
        Refresh();
    });
    private void FrameReviewChanged(object sender, FrameQualityResult frame) => OnPanelThread(() => { if (!showingPastNight) Refresh(); });
    private void FramesReclassified(object sender, IReadOnlyList<FrameReclassification> changes) => OnPanelThread(() => { if (!showingPastNight) LoadLiveFrames(); });
    private void SessionReset(object sender, EventArgs e) => OnPanelThread(() => { if (!showingPastNight) LoadLiveFrames(); });
    private void SuggestionChanged(object sender, EventArgs e) => OnPanelThread(RaiseAll);
    private void SettingsChanged(object sender, PropertyChangedEventArgs e) {
        // A change of level names every limit in turn; the panel only shows these.
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(QualitySettings.Enabled) or nameof(QualitySettings.StrictnessTitle)
            or nameof(QualitySettings.MonitoringScope) or nameof(QualitySettings.RejectedFileChoice)) OnPanelThread(RaiseAll);
    }

    public ICommand ShowLastFrameCommand { get; }
    public ICommand TurnOnCommand { get; }
    public ICommand ResetSessionCommand { get; }
    public ICommand OpenReportCommand { get; }
    public ICommand OpenSessionFolderCommand { get; }
    public ICommand OpenSelectedCommand { get; }
    public ICommand RestoreSelectedCommand { get; }
    public ICommand ApplyCalibrationCommand { get; }
    public ICommand IgnoreCalibrationCommand { get; }
    public ICommand ReviewPastSessionCommand { get; }
    public ICommand CancelPastSessionCommand { get; }
    public ICommand ShowPastNightCommand { get; }
    public ICommand ShowLiveSessionCommand { get; }
    public ICommand OpenPastSessionReportCommand { get; }
    public ICommand OpenPastSessionFolderCommand { get; }

    public event PropertyChangedEventHandler PropertyChanged;
    private void Raise([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    // An empty name refreshes every binding of the panel.
    private void RaiseAll() => Raise("");

    public void Dispose() {
        runtime.FrameProcessed -= FrameProcessed;
        runtime.FrameReviewChanged -= FrameReviewChanged;
        runtime.FramesReclassified -= FramesReclassified;
        runtime.CalibrationSuggestionChanged -= SuggestionChanged;
        runtime.SessionReset -= SessionReset;
        Settings.PropertyChanged -= SettingsChanged;
    }
}
