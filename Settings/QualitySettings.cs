using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Profile.Interfaces;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace NINA.Plugin.QualitySessionMeter.Settings;

public sealed class QualitySettings : INotifyPropertyChanged {
    private const int DashboardPasswordIterations = 120000;
    private const int DashboardPasswordHashBytes = 32;
    private const string SignalDefaultsVersionKey = "SignalThresholdDefaultsVersion";
    private readonly IPluginOptionsAccessor accessor;

    public QualitySettings(IPluginOptionsAccessor accessor) {
        this.accessor = accessor;

        // MonitoringScope value 0 existed in pre-store builds as a controlled-block-only
        // mode. That mode no longer exists: migrate the raw legacy value to the normal
        // Advanced Sequencer scope without keeping it in the public model.
        if (accessor.GetValueInt32(nameof(MonitoringScope), (int)NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights) == 0) {
            accessor.SetValueInt32(nameof(MonitoringScope), (int)NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights);
        }

        // 1.4.2.1 relaxes the factory signal limits after field validation. Migrate only
        // the complete former default triplet, so an intentionally customized profile
        // is left untouched. The marker makes the migration a one-time operation.
        if (accessor.GetValueInt32(SignalDefaultsVersionKey, 0) < 1) {
            double combined = accessor.GetValueDouble(nameof(MaxCloudSignalLossPercent), 20);
            double direct = accessor.GetValueDouble(nameof(MaxMeasuredFluxLossPercent), 35);
            double session = accessor.GetValueDouble(nameof(MinimumSessionSignalPercent), 40);
            if (Math.Abs(combined - 20) < .000001 && Math.Abs(direct - 35) < .000001 && Math.Abs(session - 40) < .000001) {
                accessor.SetValueDouble(nameof(MaxCloudSignalLossPercent), 35);
                accessor.SetValueDouble(nameof(MaxMeasuredFluxLossPercent), 50);
                accessor.SetValueDouble(nameof(MinimumSessionSignalPercent), 35);
            }
            accessor.SetValueInt32(SignalDefaultsVersionKey, 1);
        }
    }

    public bool Enabled {
        get => accessor.GetValueBoolean(nameof(Enabled), false);
        set { accessor.SetValueBoolean(nameof(Enabled), value); Raise(); }
    }

    public MonitoringScope MonitoringScope {
        get {
            var stored = accessor.GetValueInt32(
                nameof(MonitoringScope),
                (int)NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights);
            return stored == (int)NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights
                ? NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights
                : NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights;
        }
        set {
            var normalized = value == NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights
                ? NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights
                : NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights;
            accessor.SetValueInt32(nameof(MonitoringScope), (int)normalized);
            Raise();
            Raise(nameof(MonitoringScopeIndex));
        }
    }

    // UI index is intentionally only 0/1: Advanced Sequencer LIGHTs or all saved LIGHTs.
    public int MonitoringScopeIndex {
        get => MonitoringScope == NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights ? 1 : 0;
        set => MonitoringScope = value == 1
            ? NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AllLights
            : NINA.Plugin.QualitySessionMeter.Models.MonitoringScope.AdvancedSequencerLights;
    }

    public bool MonitorOnly {
        get => accessor.GetValueBoolean(nameof(MonitorOnly), true);
        set { accessor.SetValueBoolean(nameof(MonitorOnly), value); Raise(); }
    }

    public int SessionStorageModeIndex {
        get => Clamp(accessor.GetValueInt32(nameof(SessionStorageModeIndex), 2), 0, 2);
        set { accessor.SetValueInt32(nameof(SessionStorageModeIndex), Clamp(value, 0, 2)); Raise(); }
    }
    public string SessionOutputDirectory {
        get => accessor.GetValueString(nameof(SessionOutputDirectory), "");
        set { accessor.SetValueString(nameof(SessionOutputDirectory), value?.Trim() ?? ""); Raise(); }
    }

    public AdaptiveThresholdMode AdaptiveThresholdMode {
        get => (AdaptiveThresholdMode)Clamp(accessor.GetValueInt32(nameof(AdaptiveThresholdMode), (int)NINA.Plugin.QualitySessionMeter.Models.AdaptiveThresholdMode.SuggestOnly), 0, 2);
        set { accessor.SetValueInt32(nameof(AdaptiveThresholdMode), Clamp((int)value, 0, 2)); Raise(); Raise(nameof(AdaptiveThresholdModeIndex)); }
    }
    public int AdaptiveThresholdModeIndex { get => (int)AdaptiveThresholdMode; set => AdaptiveThresholdMode = (AdaptiveThresholdMode)Clamp(value, 0, 2); }

    public int CalibrationWindow {
        get => Clamp(accessor.GetValueInt32(nameof(CalibrationWindow), 12), 8, 50);
        set { accessor.SetValueInt32(nameof(CalibrationWindow), Clamp(value, 8, 50)); Raise(); }
    }

    public double AutoSafetyMaxGuideRms {
        get => SafeShapeValue(nameof(AutoSafetyMaxGuideRms), 2.50, 0.5, 10);
        set { accessor.SetValueDouble(nameof(AutoSafetyMaxGuideRms), double.IsFinite(value) ? Clamp(value, 0.5, 10) : 2.50); Raise(); }
    }
    public double AutoSafetyMaxExcursion {
        get => SafeShapeValue(nameof(AutoSafetyMaxExcursion), 4.0, 1, 20);
        set { accessor.SetValueDouble(nameof(AutoSafetyMaxExcursion), double.IsFinite(value) ? Clamp(value, 1, 20) : 4.0); Raise(); }
    }
    public double AutoSafetyMaxHardExcursion {
        get => SafeShapeValue(nameof(AutoSafetyMaxHardExcursion), Math.Max(8.0, AutoSafetyMaxExcursion), AutoSafetyMaxExcursion, 30);
        set { accessor.SetValueDouble(nameof(AutoSafetyMaxHardExcursion), double.IsFinite(value) ? Clamp(value, AutoSafetyMaxExcursion, 30) : Math.Max(8.0, AutoSafetyMaxExcursion)); Raise(); }
    }
    public double AutoSafetyMaxStarLossPercent {
        get => SafeShapeValue(nameof(AutoSafetyMaxStarLossPercent), 45.0, 10, 80);
        set { accessor.SetValueDouble(nameof(AutoSafetyMaxStarLossPercent), double.IsFinite(value) ? Clamp(value, 10, 80) : 45.0); Raise(); }
    }
    public double AutoSafetyMaxBackgroundPercent {
        get => SafeShapeValue(nameof(AutoSafetyMaxBackgroundPercent), 45.0, 10, 100);
        set { accessor.SetValueDouble(nameof(AutoSafetyMaxBackgroundPercent), double.IsFinite(value) ? Clamp(value, 10, 100) : 45.0); Raise(); }
    }

    public bool PredictiveWarningsEnabled {
        get => accessor.GetValueBoolean(nameof(PredictiveWarningsEnabled), true);
        set { accessor.SetValueBoolean(nameof(PredictiveWarningsEnabled), value); Raise(); }
    }

    public bool EnvironmentalCorrelationEnabled {
        get => accessor.GetValueBoolean(nameof(EnvironmentalCorrelationEnabled), true);
        set { accessor.SetValueBoolean(nameof(EnvironmentalCorrelationEnabled), value); Raise(); }
    }

#if QSM_DEVELOPMENT
    internal bool LegacyAssessmentForRegression { get; set; }
#endif
    public bool UseExposureAssessment { get {
#if QSM_DEVELOPMENT
        return !LegacyAssessmentForRegression;
#else
        return true;
#endif
    } }

    public bool ImageEvidenceEnabled {
        get => accessor.GetValueBoolean(nameof(ImageEvidenceEnabled), true);
        set { accessor.SetValueBoolean(nameof(ImageEvidenceEnabled), value); Raise(); }
    }
    public int ShapeTargetStars {
        get => Clamp(accessor.GetValueInt32(nameof(ShapeTargetStars), 100), 20, 200);
        set { accessor.SetValueInt32(nameof(ShapeTargetStars), Clamp(value, 20, 200)); Raise(); }
    }
    public bool RejectSignalDegradation {
        get => accessor.GetValueBoolean(nameof(RejectSignalDegradation), true);
        set { accessor.SetValueBoolean(nameof(RejectSignalDegradation), value); Raise(); }
    }
    public double MaxCloudSignalLossPercent {
        get => SafeShapeValue(nameof(MaxCloudSignalLossPercent),35,10,50);
        set { accessor.SetValueDouble(nameof(MaxCloudSignalLossPercent),double.IsFinite(value)?Clamp(value,10,50):35);Raise(); }
    }
    public bool RejectWideStars {
        get => accessor.GetValueBoolean(nameof(RejectWideStars), true);
        set { accessor.SetValueBoolean(nameof(RejectWideStars), value); Raise(); Raise(nameof(StarSizeExample)); }
    }
    /// <summary>The two limits turned into pixels for a 3.0 px star, as shown under the fields.</summary>
    public string StarSizeExample {
        get {
            const double sharpest = 3.0;
            string review = $"Example with your values: if the sharpest stars of the night are {sharpest:0.0} px wide, a frame is marked for review from {sharpest * StarSizeReviewRatio:0.0} px";
            return RejectWideStars && MaxStarSizeRatio > StarSizeReviewRatio
                ? $"{review} and rejected from {sharpest * MaxStarSizeRatio:0.0} px."
                : RejectWideStars ? $"Example with your values: if the sharpest stars of the night are {sharpest:0.0} px wide, a frame is rejected from {sharpest * MaxStarSizeRatio:0.0} px."
                : $"{review}. No frame is rejected for star width.";
        }
    }
    public double MaxStarSizeRatio {
        get => SafeShapeValue(nameof(MaxStarSizeRatio),2.0,1.2,4);
        set { accessor.SetValueDouble(nameof(MaxStarSizeRatio),double.IsFinite(value)?Clamp(value,1.2,4):2.0);Raise();Raise(nameof(StarSizeReviewRatio));Raise(nameof(StarSizeExample)); }
    }
    // Review can never start above the rejection limit.
    public double StarSizeReviewRatio {
        get => Math.Min(SafeShapeValue(nameof(StarSizeReviewRatio),1.5,1.1,4), MaxStarSizeRatio);
        set { accessor.SetValueDouble(nameof(StarSizeReviewRatio),double.IsFinite(value)?Clamp(value,1.1,4):1.5);Raise();Raise(nameof(StarSizeExample)); }
    }
    public bool RejectLowSignalWeight {
        get => accessor.GetValueBoolean(nameof(RejectLowSignalWeight), true);
        set { accessor.SetValueBoolean(nameof(RejectLowSignalWeight), value); Raise(); Raise(nameof(SignalWeightExample)); }
    }
    public double MinSignalWeightPercent {
        get => SafeShapeValue(nameof(MinSignalWeightPercent),33,5,95);
        set { accessor.SetValueDouble(nameof(MinSignalWeightPercent),double.IsFinite(value)?Clamp(value,5,95):33);Raise();Raise(nameof(SignalWeightReviewPercent));Raise(nameof(SignalWeightExample)); }
    }
    // Review always starts at or above the rejection limit.
    public double SignalWeightReviewPercent {
        get => Math.Max(SafeShapeValue(nameof(SignalWeightReviewPercent),45,5,100), MinSignalWeightPercent);
        set { accessor.SetValueDouble(nameof(SignalWeightReviewPercent),double.IsFinite(value)?Clamp(value,5,100):45);Raise();Raise(nameof(SignalWeightExample)); }
    }
    // Off: each night is compared with its own best frames only, as before.
    public bool CompareSignalWithEarlierNights {
        get => accessor.GetValueBoolean(nameof(CompareSignalWithEarlierNights), true);
        set { accessor.SetValueBoolean(nameof(CompareSignalWithEarlierNights), value); Raise(); }
    }
    // A target taken again after months starts from its new nights instead of last season's best.
    public double EarlierNightsDays {
        get => SafeShapeValue(nameof(EarlierNightsDays),30,1,365);
        set { accessor.SetValueDouble(nameof(EarlierNightsDays),double.IsFinite(value)?Clamp(value,1,365):30);Raise(); }
    }
    /// <summary>What the two limits mean for a stack weighted by signal weight.</summary>
    public string SignalWeightExample {
        get {
            double review = SignalWeightReviewPercent / 100, reject = MinSignalWeightPercent / 100;
            string adds = $"A frame at {review:0%} of the best adds to a weighted stack about {review:0%} of what a best frame adds";
            return RejectLowSignalWeight && reject < review ? $"{adds}. Below {reject:0%} a frame is rejected."
                : RejectLowSignalWeight ? $"Below {reject:0%} of the best a frame is rejected."
                : $"{adds}. No frame is rejected for signal weight.";
        }
    }
    public bool RejectStellarHalo {
        get => accessor.GetValueBoolean(nameof(RejectStellarHalo), true);
        set { accessor.SetValueBoolean(nameof(RejectStellarHalo), value); Raise(); }
    }
    public double MaxHaloRatio {
        get => SafeShapeValue(nameof(MaxHaloRatio),4,2,20);
        set { accessor.SetValueDouble(nameof(MaxHaloRatio),double.IsFinite(value)?Clamp(value,2,20):4);Raise();Raise(nameof(HaloReviewRatio)); }
    }
    // Review can never start above the rejection limit.
    public double HaloReviewRatio {
        get => Math.Min(SafeShapeValue(nameof(HaloReviewRatio),2,1.5,20), MaxHaloRatio);
        set { accessor.SetValueDouble(nameof(HaloReviewRatio),double.IsFinite(value)?Clamp(value,1.5,20):2);Raise(); }
    }
    public double MinimumSessionSignalPercent {
        get => SafeShapeValue(nameof(MinimumSessionSignalPercent),35,5,80);
        set { accessor.SetValueDouble(nameof(MinimumSessionSignalPercent),double.IsFinite(value)?Clamp(value,5,80):35);Raise(); }
    }
    public bool VerifyStarCountWithFlux {
        get => accessor.GetValueBoolean(nameof(VerifyStarCountWithFlux), true);
        set { accessor.SetValueBoolean(nameof(VerifyStarCountWithFlux), value); Raise(); }
    }
    public double ShapeMaxRemotePeakPercent {
        get => SafeShapeValue(nameof(ShapeMaxRemotePeakPercent), .5, .2, 5);
        set { accessor.SetValueDouble(nameof(ShapeMaxRemotePeakPercent), double.IsFinite(value) ? Clamp(value,.2,5) : .5); Raise(); }
    }
    public double MaxMeasuredFluxLossPercent {
        get => SafeShapeValue(nameof(MaxMeasuredFluxLossPercent),50,5,80);
        set { accessor.SetValueDouble(nameof(MaxMeasuredFluxLossPercent),double.IsFinite(value)?Clamp(value,5,80):50);Raise(); }
    }
    public double ShapeMaxEccentricity {
        get => SafeShapeValue(nameof(ShapeMaxEccentricity), .60, .30, .90);
        set { accessor.SetValueDouble(nameof(ShapeMaxEccentricity), double.IsFinite(value) ? Clamp(value, .30, .90) : .60); Raise(); }
    }
    public double ShapeMaxTailPercent {
        get => SafeShapeValue(nameof(ShapeMaxTailPercent), 2, .5, 10);
        set { accessor.SetValueDouble(nameof(ShapeMaxTailPercent), double.IsFinite(value) ? Clamp(value, .5, 10) : 2); Raise(); }
    }
    public double ShapeMaxDoublePeakPercent {
        get => SafeShapeValue(nameof(ShapeMaxDoublePeakPercent), 8, 2, 30);
        set { accessor.SetValueDouble(nameof(ShapeMaxDoublePeakPercent), double.IsFinite(value) ? Clamp(value, 2, 30) : 8); Raise(); }
    }
    private double SafeShapeValue(string name, double fallback, double min, double max) {
        double value = accessor.GetValueDouble(name, fallback);
        return double.IsFinite(value) ? Clamp(value, min, max) : fallback;
    }
    public StarShapeLimits GetStarShapeLimits() => new() {
        TargetStars = ShapeTargetStars, MaxEccentricity = ShapeMaxEccentricity,
        MaxTailPercent = ShapeMaxTailPercent, MaxDoublePeakPercent = ShapeMaxDoublePeakPercent, MaxRemotePeakPercent = ShapeMaxRemotePeakPercent
    };

    public bool EnableGuideRms {
        get => accessor.GetValueBoolean(nameof(EnableGuideRms), true);
        set { accessor.SetValueBoolean(nameof(EnableGuideRms), value); Raise(); }
    }
    public double MaxGuideRms {
        get => SafeShapeValue(nameof(MaxGuideRms), 1.50, 0.05, 20);
        set { accessor.SetValueDouble(nameof(MaxGuideRms), double.IsFinite(value) ? Clamp(value, 0.05, 20) : 1.50); Raise(); }
    }

    public bool EnableSustainedExcursion {
        get => accessor.GetValueBoolean(nameof(EnableSustainedExcursion), true);
        set { accessor.SetValueBoolean(nameof(EnableSustainedExcursion), value); Raise(); }
    }
    public double ExcursionThreshold {
        get => SafeShapeValue(nameof(ExcursionThreshold), 2.00, 0.05, 50);
        set {
            var clamped = double.IsFinite(value) ? Clamp(value, 0.05, 50) : 2.00;
            accessor.SetValueDouble(nameof(ExcursionThreshold), clamped);
            if (HardExcursionThreshold < clamped) {
                accessor.SetValueDouble(nameof(HardExcursionThreshold), clamped);
                Raise(nameof(HardExcursionThreshold));
            }
            Raise();
        }
    }
    public double ExcursionMinimumDuration {
        get => SafeShapeValue(nameof(ExcursionMinimumDuration), 2.0, 0.1, 60);
        set { accessor.SetValueDouble(nameof(ExcursionMinimumDuration), double.IsFinite(value) ? Clamp(value, 0.1, 60) : 2.0); Raise(); }
    }

    public bool EnableHardExcursion {
        get => accessor.GetValueBoolean(nameof(EnableHardExcursion), true);
        set { accessor.SetValueBoolean(nameof(EnableHardExcursion), value); Raise(); }
    }
    public double HardExcursionThreshold {
        get => SafeShapeValue(nameof(HardExcursionThreshold), Math.Max(5.0, ExcursionThreshold), ExcursionThreshold, 100);
        set { accessor.SetValueDouble(nameof(HardExcursionThreshold), double.IsFinite(value) ? Clamp(value, ExcursionThreshold, 100) : Math.Max(5.0, ExcursionThreshold)); Raise(); }
    }

    public bool EnableStarCount {
        get => accessor.GetValueBoolean(nameof(EnableStarCount), true);
        set { accessor.SetValueBoolean(nameof(EnableStarCount), value); Raise(); }
    }
    public double MaxStarLossPercent {
        get => SafeShapeValue(nameof(MaxStarLossPercent), 35.0, 1, 95);
        set { accessor.SetValueDouble(nameof(MaxStarLossPercent), double.IsFinite(value) ? Clamp(value, 1, 95) : 35.0); Raise(); }
    }

    public bool EnableBackground {
        get => accessor.GetValueBoolean(nameof(EnableBackground), true);
        set { accessor.SetValueBoolean(nameof(EnableBackground), value); Raise(); }
    }
    public double MaxBackgroundIncreasePercent {
        get => SafeShapeValue(nameof(MaxBackgroundIncreasePercent), 30.0, 1, 500);
        set { accessor.SetValueDouble(nameof(MaxBackgroundIncreasePercent), double.IsFinite(value) ? Clamp(value, 1, 500) : 30.0); Raise(); }
    }
    public double MaxBackgroundDecreasePercent {
        get => SafeShapeValue(nameof(MaxBackgroundDecreasePercent), 30.0, 1, 95);
        set { accessor.SetValueDouble(nameof(MaxBackgroundDecreasePercent), double.IsFinite(value) ? Clamp(value, 1, 95) : 30.0); Raise(); }
    }

    public int BaselineWindow {
        get => Clamp(accessor.GetValueInt32(nameof(BaselineWindow), 8), 4, 50);
        set {
            var clamped = Clamp(value, 4, 50);
            accessor.SetValueInt32(nameof(BaselineWindow), clamped);
            var minLearning = accessor.GetValueInt32(nameof(MinimumLearningFrames), 4);
            if (minLearning > clamped) {
                accessor.SetValueInt32(nameof(MinimumLearningFrames), clamped);
                Raise(nameof(MinimumLearningFrames));
            }
            Raise();
        }
    }
    public int MinimumLearningFrames {
        get => Clamp(accessor.GetValueInt32(nameof(MinimumLearningFrames), 4), 2, BaselineWindow);
        set { accessor.SetValueInt32(nameof(MinimumLearningFrames), Clamp(value, 2, BaselineWindow)); Raise(); }
    }

    public double WorstMetricWeight {
        get => SafeShapeValue(nameof(WorstMetricWeight), 0.70, 0.50, 0.95);
        set { accessor.SetValueDouble(nameof(WorstMetricWeight), double.IsFinite(value) ? Clamp(value, 0.50, 0.95) : 0.70); Raise(); }
    }

    public RejectedFileAction RejectedFileAction {
        get => (RejectedFileAction)Clamp(accessor.GetValueInt32(nameof(RejectedFileAction), 0), 0, 2);
        set { accessor.SetValueInt32(nameof(RejectedFileAction), Clamp((int)value, 0, 2)); Raise(); Raise(nameof(RejectedFileActionIndex)); }
    }
    public int RejectedFileActionIndex { get => (int)RejectedFileAction; set => RejectedFileAction = (RejectedFileAction)Clamp(value, 0, 2); }

    public bool WebDashboardEnabled {
        get => accessor.GetValueBoolean(nameof(WebDashboardEnabled), false);
        set { accessor.SetValueBoolean(nameof(WebDashboardEnabled), value); Raise(); }
    }

    public int WebDashboardPort {
        get => Clamp(accessor.GetValueInt32(nameof(WebDashboardPort), 18974), 1024, 65535);
        set { accessor.SetValueInt32(nameof(WebDashboardPort), Clamp(value, 1024, 65535)); Raise(); }
    }

    public bool WebDashboardRequirePassword {
        get => accessor.GetValueBoolean(nameof(WebDashboardRequirePassword), false);
        set { accessor.SetValueBoolean(nameof(WebDashboardRequirePassword), value); Raise(); }
    }

    public bool WebDashboardPasswordConfigured =>
        !string.IsNullOrWhiteSpace(accessor.GetValueString("WebDashboardPasswordSalt", string.Empty)) &&
        !string.IsNullOrWhiteSpace(accessor.GetValueString("WebDashboardPasswordHash", string.Empty));

    public string WebDashboardPasswordStatus => WebDashboardPasswordConfigured ? "Password configured" : "No password configured";

    public void SetWebDashboardPassword(string password) {
        if (string.IsNullOrEmpty(password)) return;
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            DashboardPasswordIterations,
            HashAlgorithmName.SHA256,
            DashboardPasswordHashBytes);
        accessor.SetValueString("WebDashboardPasswordSalt", Convert.ToBase64String(salt));
        accessor.SetValueString("WebDashboardPasswordHash", Convert.ToBase64String(hash));
        Raise(nameof(WebDashboardPasswordConfigured));
        Raise(nameof(WebDashboardPasswordStatus));
    }

    public void ClearWebDashboardPassword() {
        accessor.SetValueString("WebDashboardPasswordSalt", string.Empty);
        accessor.SetValueString("WebDashboardPasswordHash", string.Empty);
        Raise(nameof(WebDashboardPasswordConfigured));
        Raise(nameof(WebDashboardPasswordStatus));
    }

    public bool VerifyWebDashboardPassword(string password) {
        if (!WebDashboardPasswordConfigured || password == null) return false;
        try {
            var salt = Convert.FromBase64String(accessor.GetValueString("WebDashboardPasswordSalt", string.Empty));
            var expected = Convert.FromBase64String(accessor.GetValueString("WebDashboardPasswordHash", string.Empty));
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                DashboardPasswordIterations,
                HashAlgorithmName.SHA256,
                expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        } catch {
            return false;
        }
    }

    public void NotifyProfileChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    public event PropertyChangedEventHandler PropertyChanged;
    /// <summary>The current limits for a session review: same values, no file action, and nothing written back.</summary>
    public QualitySettings CreateReviewCopy() => new(new OverlayOptionsAccessor(accessor)) { Enabled = true, MonitorOnly = true };

    private void Raise([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
}
