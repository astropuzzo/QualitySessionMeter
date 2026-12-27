using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin;
using NINA.Plugin.Interfaces;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter;

[Export(typeof(IPluginManifest))]
public sealed class QualitySessionMeterPlugin : PluginBase, INotifyPropertyChanged {
    private readonly IProfileService profileService;
#if !NETFRAMEWORK
    private readonly QualitySessionMobileBridge mobileBridge;
#endif
    private readonly LatestLightPreviewCache previewCache;
    private readonly QualitySessionHttpBridge httpBridge;
    private readonly QualitySessionWebServer webServer;
    private readonly QualitySessionRuntime runtime;

    public IPluginOptionsAccessor PluginSettings { get; }
    public QualitySettings Settings { get; }
    public string SessionReportFolder => runtime?.Store.SessionFolder ?? "";
    public string SessionReportStatus => !string.IsNullOrEmpty(runtime?.SessionStorageError) ? runtime.SessionStorageError
        : string.IsNullOrEmpty(SessionReportFolder) ? "No session saved yet." : "Session reports saved.";

    // The Options UI displays this value in a read-only TextBox so the URL remains selectable.
    // WPF TextBox.Text binds TwoWay by default, therefore a public no-op setter is intentionally
    // provided as a compatibility guard. The value itself is always derived from the active LAN/port.
    public string WebDashboardAddress {
        get => LanAddressResolver.BuildDashboardUrl(webServer?.Port > 0 ? webServer.Port : Settings.WebDashboardPort);
        set { }
    }

    public string GuideLimitsInPixels {
        get { var (focal, pixel) = ImagingSetup(); return GuideScale.Limits(focal, pixel, Settings.MaxGuideRms, Settings.ExcursionThreshold, Settings.HardExcursionThreshold); }
    }

    public string GuideCapsInPixels {
        get { var (focal, pixel) = ImagingSetup(); return GuideScale.Caps(focal, pixel, Settings.AutoSafetyMaxGuideRms, Settings.AutoSafetyMaxExcursion, Settings.AutoSafetyMaxHardExcursion); }
    }

    private (double FocalLength, double PixelSize) ImagingSetup() {
        try {
            var profile = profileService?.ActiveProfile;
            return (profile?.TelescopeSettings?.FocalLength ?? double.NaN, profile?.CameraSettings?.PixelSize ?? double.NaN);
        } catch { return (double.NaN, double.NaN); }
    }

    public string WebDashboardStatus => !Settings.WebDashboardEnabled
        ? "Disabled"
        : webServer?.Enabled == true
            ? "Running"
            : string.IsNullOrWhiteSpace(webServer?.LastError) ? "Stopped" : $"Stopped: {webServer.LastError}";

    [ImportingConstructor]
    public QualitySessionMeterPlugin(
        IProfileService profileService,
        IImageSaveMediator imageSaveMediator,
        IGuiderMediator guiderMediator,
        ISequenceMediator sequenceMediator,
#if NETFRAMEWORK
        IWeatherDataMediator weatherDataMediator) {
#else
        IWeatherDataMediator weatherDataMediator,
        IMessageBroker messageBroker) {
#endif

        this.profileService = profileService;
        PluginSettings = new PluginOptionsAccessor(profileService, PluginConstants.Identifier);
        runtime = QualitySessionRuntimeRegistry.GetOrCreate(
            profileService,
            imageSaveMediator,
            guiderMediator,
            sequenceMediator,
            new QualitySettings(PluginSettings));
        // The panel may have created the runtime first. Both must share one settings object, or a change made here would not reach it.
        Settings = runtime.Settings;
        UpdateImageScale();
        runtime.AttachWeatherMediator(weatherDataMediator);
        runtime.FrameProcessed += SessionFrameProcessed;
        runtime.SessionReset += SessionReset;

#if !NETFRAMEWORK
        // Read-only in-process companion contract for N.I.N.A. plugins.
        mobileBridge = new QualitySessionMobileBridge(messageBroker);
#endif

        // Capture each real saved LIGHT exactly once. Both web frontends consume this same
        // in-memory JPEG snapshot, so the universal dashboard and OpenAstro cannot diverge.
        previewCache = new LatestLightPreviewCache(imageSaveMediator);

        // Existing tokenized OpenAstro/companion bridge. API routes and token behaviour remain
        // backward compatible; only the internal preview source is now shared.
        httpBridge = new QualitySessionHttpBridge(previewCache);

        // Optional self-contained browser dashboard for a user's own LAN/VPN.
        // This has independent settings and does not require OpenAstro or QSM_REMOTE_TOKEN.
        webServer = new QualitySessionWebServer(previewCache, Settings);

        profileService.ProfileChanged += ProfileChanged;
        Settings.PropertyChanged += SettingsChanged;
    }

    private void SettingsChanged(object sender, PropertyChangedEventArgs e) {
        if (e == null || string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName == nameof(QualitySettings.MaxGuideRms) ||
            e.PropertyName == nameof(QualitySettings.ExcursionThreshold) ||
            e.PropertyName == nameof(QualitySettings.HardExcursionThreshold)) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GuideLimitsInPixels)));
        }
        if (e == null || string.IsNullOrEmpty(e.PropertyName) || e.PropertyName.StartsWith("AutoSafetyMax", StringComparison.Ordinal)) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GuideCapsInPixels)));
        }
        if (e == null || string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName == nameof(QualitySettings.WebDashboardEnabled) ||
            e.PropertyName == nameof(QualitySettings.WebDashboardPort) ||
            e.PropertyName == nameof(QualitySettings.WebDashboardRequirePassword) ||
            e.PropertyName == nameof(QualitySettings.WebDashboardPasswordConfigured)) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WebDashboardAddress)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WebDashboardStatus)));
        }
    }

    private void SessionFrameProcessed(object sender, Models.FrameQualityResult frame) => SessionReset(sender, EventArgs.Empty);

    private void SessionReset(object sender, EventArgs e) {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SessionReportFolder)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SessionReportStatus)));
    }

    private void UpdateImageScale() {
        var (focal, pixel) = ImagingSetup();
        Settings.SetImageScale(GuideScale.ArcsecPerPixel(focal, pixel));
    }

    private void ProfileChanged(object sender, EventArgs e) {
        UpdateImageScale();
        Settings.NotifyProfileChanged();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    public override Task Teardown() {
        profileService.ProfileChanged -= ProfileChanged;
        Settings.PropertyChanged -= SettingsChanged;
        runtime.FrameProcessed -= SessionFrameProcessed;
        runtime.SessionReset -= SessionReset;
        webServer?.Dispose();
        httpBridge?.Dispose();
        previewCache?.Dispose();
#if !NETFRAMEWORK
        mobileBridge?.Dispose();
#endif
        QualitySessionRuntimeRegistry.DisposeCurrent();
        return base.Teardown();
    }

    public event PropertyChangedEventHandler PropertyChanged;
}
