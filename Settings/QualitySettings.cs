using NINA.Plugin.QualitySessionMeter.Models;
using NINA.Profile.Interfaces;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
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
        Migrate();
    }

    // Runs for every profile the user opens, not only for the one active when N.I.N.A. started.
    private void Migrate() {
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

        // Limits a user changed before Simple mode existed stay in force: such a profile opens in Expert.
        if (accessor.GetValueInt32(nameof(Mode), -1) < 0)
            accessor.SetValueInt32(nameof(Mode), (int)(HasOwnLimits() ? SettingsMode.Expert : SettingsMode.Simple));
    }

    private bool HasOwnLimits() {
        foreach (string name in LimitPresets.Names) {
            double stored = accessor.GetValueDouble(name, double.NaN);
            if (double.IsFinite(stored) && Math.Abs(stored - LimitPresets.Balanced(name)) > 1e-6
                && !(name == nameof(MaxHaloRatio) && Math.Abs(stored - 4) < 1e-6)) return true;
        }
        return RuleSwitches.Any(name => !accessor.GetValueBoolean(name, true));
    }

    // Turning a check off is an Expert choice. Simple mode runs all of them.
    private static readonly string[] RuleSwitches = {
        nameof(EnableGuideRms), nameof(EnableSustainedExcursion), nameof(EnableHardExcursion), nameof(EnableStarCount), nameof(VerifyStarCountWithFlux),
        nameof(EnableBackground), nameof(ImageEvidenceEnabled), nameof(RejectSignalDegradation), nameof(RejectWideStars), nameof(RejectLowSignalWeight), nameof(RejectStellarHalo)
    };

    public SettingsMode Mode {
        get => accessor.GetValueInt32(nameof(Mode), 0) == 1 ? SettingsMode.Expert : SettingsMode.Simple;
        set {
            if (value == Mode) return;
            accessor.SetValueInt32(nameof(Mode), (int)value);
            RaiseLimits();
        }
    }
    public bool IsExpert { get => Mode == SettingsMode.Expert; set => Mode = value ? SettingsMode.Expert : SettingsMode.Simple; }
    public bool IsSimple { get => !IsExpert; set => IsExpert = !value; }

    public Strictness Strictness {
        get => (Strictness)Clamp(accessor.GetValueInt32(nameof(Strictness), (int)Settings.Strictness.Balanced), 0, 2);
        set {
            if (value == Strictness) return;
            accessor.SetValueInt32(nameof(Strictness), Clamp((int)value, 0, 2));
            RaiseLimits();
        }
    }
    public bool IsTolerant { get => Strictness == Settings.Strictness.Tolerant; set { if (value) Strictness = Settings.Strictness.Tolerant; } }
    public bool IsBalanced { get => Strictness == Settings.Strictness.Balanced; set { if (value) Strictness = Settings.Strictness.Balanced; } }
    public bool IsStrict { get => Strictness == Settings.Strictness.Strict; set { if (value) Strictness = Settings.Strictness.Strict; } }
    public string StrictnessTitle => IsExpert ? "Your own limits" : LimitPresets.Title(Strictness);

    /// <summary>What the chosen level rejects, one sentence per check.</summary>
    public IReadOnlyList<string> LevelLines {
        get {
            string Pixels(double arcsec) => ArcsecPerPixel > 0 ? FormattableString.Invariant($" ({arcsec / ArcsecPerPixel:0.0} px)") : "";
            return new[] {
                FormattableString.Invariant($"Guiding: an average error above {MaxGuideRms:0.0#} arcseconds{Pixels(MaxGuideRms)} or a jump above {HardExcursionThreshold:0.0#}{Pixels(HardExcursionThreshold)}, unless the stars are still round."),
                FormattableString.Invariant($"Star shape: elongation of {ShapeMaxEccentricity:0.00} or more, tails and double stars."),
                FormattableString.Invariant($"Star width: stars {MaxStarSizeRatio:0.0#} times as wide as the sharpest of the night."),
                FormattableString.Invariant($"Clouds: {MaxStarLossPercent:0}% fewer stars than the last good frames, or stars that lose {MaxMeasuredFluxLossPercent:0}% of their light."),
                FormattableString.Invariant($"Halo: a glow around bright stars {MaxHaloRatio:0.0#} times the normal one."),
                FormattableString.Invariant($"Signal weight: less than {MinSignalWeightPercent:0}% of the best frames of this target.")
            };
        }
    }

    /// <summary>Arcseconds per image pixel of the current setup, NaN when unknown. Never saved.</summary>
    public double ArcsecPerPixel { get; private set; } = double.NaN;
    public void SetImageScale(double arcsecPerPixel) {
        if (arcsecPerPixel.Equals(ArcsecPerPixel)) return;
        ArcsecPerPixel = arcsecPerPixel;
        RaiseLimits();
    }

    /// <summary>Writes one level's values into the Expert limits and turns every check on.</summary>
    public void CopyToExpert(Strictness strictness) {
        foreach (string name in LimitPresets.Names) accessor.SetValueDouble(name, LimitPresets.Value(name, strictness, ArcsecPerPixel));
        foreach (string name in RuleSwitches) accessor.SetValueBoolean(name, true);
        accessor.SetValueInt32(nameof(Mode), (int)SettingsMode.Expert);
        RaiseLimits();
    }

    // Changing a single limit means wanting own limits, so it leaves Simple mode with that level as the starting point.
    private void LeaveSimpleMode() { if (IsSimple) CopyToExpert(Strictness); }

    private double Limit(string name, double min, double max) {
        if (IsSimple) return LimitPresets.Value(name, Strictness, ArcsecPerPixel);
        double value = accessor.GetValueDouble(name, LimitPresets.Balanced(name));
        return double.IsFinite(value) ? Clamp(value, min, max) : LimitPresets.Balanced(name);
    }

    private void SetLimit(string name, double value, double min, double max) {
        LeaveSimpleMode();
        accessor.SetValueDouble(name, double.IsFinite(value) ? Clamp(value, min, max) : LimitPresets.Balanced(name));
        Raise(name);
    }

    private bool Rule(string name) => IsSimple || accessor.GetValueBoolean(name, true);
    private void SetRule(string name, bool value) {
        if (IsSimple && value) return;
        LeaveSimpleMode();
        accessor.SetValueBoolean(name, value);
        Raise(name);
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
        set { accessor.SetValueBoolean(nameof(MonitorOnly), value); Raise(); Raise(nameof(RejectedFileChoice)); }
    }

    public int SessionStorageModeIndex {
        get => Clamp(accessor.GetValueInt32(nameof(SessionStorageModeIndex), 2), 0, 2);
        set { accessor.SetValueInt32(nameof(SessionStorageModeIndex), Clamp(value, 0, 2)); Raise(); Raise(nameof(UsesChosenFolder)); }
    }
    public bool UsesChosenFolder => SessionStorageModeIndex == 1;
    public string SessionOutputDirectory {
        get => accessor.GetValueString(nameof(SessionOutputDirectory), "");
        set { accessor.SetValueString(nameof(SessionOutputDirectory), value?.Trim() ?? ""); Raise(); }
    }

    public AdaptiveThresholdMode AdaptiveThresholdMode {
        // Simple mode has fixed levels, so there is nothing to suggest.
        get => IsSimple ? NINA.Plugin.QualitySessionMeter.Models.AdaptiveThresholdMode.Off
            : (AdaptiveThresholdMode)Clamp(accessor.GetValueInt32(nameof(AdaptiveThresholdMode), (int)NINA.Plugin.QualitySessionMeter.Models.AdaptiveThresholdMode.SuggestOnly), 0, 1);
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

    public bool ImageEvidenceEnabled {
        get => Rule(nameof(ImageEvidenceEnabled));
        set { SetRule(nameof(ImageEvidenceEnabled), value); }
    }
    public int ShapeTargetStars {
        get => IsSimple ? 100 : Clamp(accessor.GetValueInt32(nameof(ShapeTargetStars), 100), 60, 200);
        set { accessor.SetValueInt32(nameof(ShapeTargetStars), Clamp(value, 60, 200)); Raise(); }
    }
    public bool RejectSignalDegradation {
        get => Rule(nameof(RejectSignalDegradation));
        set { SetRule(nameof(RejectSignalDegradation), value); }
    }
    public double MaxCloudSignalLossPercent {
        get => Limit(nameof(MaxCloudSignalLossPercent), 10, 50);
        set { SetLimit(nameof(MaxCloudSignalLossPercent), value, 10, 50); }
    }
    public bool RejectWideStars {
        get => Rule(nameof(RejectWideStars));
        set { SetRule(nameof(RejectWideStars), value); Raise(nameof(StarSizeExample)); }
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
        get => Limit(nameof(MaxStarSizeRatio), 1.2, 4);
        set { SetLimit(nameof(MaxStarSizeRatio), value, 1.2, 4);Raise(nameof(StarSizeReviewRatio));Raise(nameof(StarSizeExample)); }
    }
    // Review can never start above the rejection limit.
    public double StarSizeReviewRatio {
        get => Math.Min(Limit(nameof(StarSizeReviewRatio), 1.1, 4), MaxStarSizeRatio);
        set { SetLimit(nameof(StarSizeReviewRatio), value, 1.1, 4);Raise(nameof(StarSizeExample)); }
    }
    public bool RejectLowSignalWeight {
        get => Rule(nameof(RejectLowSignalWeight));
        set { SetRule(nameof(RejectLowSignalWeight), value); Raise(nameof(SignalWeightExample)); }
    }
    public double MinSignalWeightPercent {
        get => Limit(nameof(MinSignalWeightPercent), 5, 95);
        set { SetLimit(nameof(MinSignalWeightPercent), value, 5, 95);Raise(nameof(SignalWeightReviewPercent));Raise(nameof(SignalWeightExample)); }
    }
    // Review always starts at or above the rejection limit.
    public double SignalWeightReviewPercent {
        get => Math.Max(Limit(nameof(SignalWeightReviewPercent), 5, 100), MinSignalWeightPercent);
        set { SetLimit(nameof(SignalWeightReviewPercent), value, 5, 100);Raise(nameof(SignalWeightExample)); }
    }
    // Off: each night is compared with its own best frames only, as before.
    public bool CompareSignalWithEarlierNights {
        get => accessor.GetValueBoolean(nameof(CompareSignalWithEarlierNights), true);
        set { accessor.SetValueBoolean(nameof(CompareSignalWithEarlierNights), value); Raise(); Raise(nameof(JudgeNightAlone)); }
    }
    /// <summary>The same choice in the words of Simple mode.</summary>
    public bool JudgeNightAlone { get => !CompareSignalWithEarlierNights; set => CompareSignalWithEarlierNights = !value; }
    // A target taken again after months starts from its new nights instead of last season's best.
    public double EarlierNightsDays {
        get => IsSimple ? 30 : SafeShapeValue(nameof(EarlierNightsDays),30,1,365);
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
        get => Rule(nameof(RejectStellarHalo));
        set { SetRule(nameof(RejectStellarHalo), value); }
    }
    public double MaxHaloRatio {
        get => Limit(nameof(MaxHaloRatio), 1.5, 20);
        set { SetLimit(nameof(MaxHaloRatio), value, 1.5, 20);Raise(nameof(HaloReviewRatio)); }
    }
    // Review can never start above the rejection limit.
    public double HaloReviewRatio {
        get => Math.Min(Limit(nameof(HaloReviewRatio), 1.3, 20), MaxHaloRatio);
        set { SetLimit(nameof(HaloReviewRatio), value, 1.3, 20); }
    }
    public double MinimumSessionSignalPercent {
        get => Limit(nameof(MinimumSessionSignalPercent), 5, 80);
        set { SetLimit(nameof(MinimumSessionSignalPercent), value, 5, 80); }
    }
    public bool VerifyStarCountWithFlux {
        get => Rule(nameof(VerifyStarCountWithFlux));
        set { SetRule(nameof(VerifyStarCountWithFlux), value); }
    }
    public double ShapeMaxRemotePeakPercent {
        get => Limit(nameof(ShapeMaxRemotePeakPercent), .2, 5);
        set { SetLimit(nameof(ShapeMaxRemotePeakPercent), value, .2, 5); }
    }
    public double MaxMeasuredFluxLossPercent {
        get => Limit(nameof(MaxMeasuredFluxLossPercent), 5, 80);
        set { SetLimit(nameof(MaxMeasuredFluxLossPercent), value, 5, 80); }
    }
    public double ShapeMaxEccentricity {
        get => Limit(nameof(ShapeMaxEccentricity), .30, .90);
        set { SetLimit(nameof(ShapeMaxEccentricity), value, .30, .90); }
    }
    public double ShapeMaxTailPercent {
        get => Limit(nameof(ShapeMaxTailPercent), .5, 10);
        set { SetLimit(nameof(ShapeMaxTailPercent), value, .5, 10); }
    }
    public double ShapeMaxDoublePeakPercent {
        get => Limit(nameof(ShapeMaxDoublePeakPercent), 2, 30);
        set { SetLimit(nameof(ShapeMaxDoublePeakPercent), value, 2, 30); }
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
        get => Rule(nameof(EnableGuideRms));
        set { SetRule(nameof(EnableGuideRms), value); }
    }
    public double MaxGuideRms {
        get => Limit(nameof(MaxGuideRms), 0.05, 20);
        set { SetLimit(nameof(MaxGuideRms), value, 0.05, 20); }
    }

    public bool EnableSustainedExcursion {
        get => Rule(nameof(EnableSustainedExcursion));
        set { SetRule(nameof(EnableSustainedExcursion), value); }
    }
    public double ExcursionThreshold {
        get => Limit(nameof(ExcursionThreshold), 0.05, 50);
        // The large jump follows, because it can never be the smaller of the two.
        set { SetLimit(nameof(ExcursionThreshold), value, 0.05, 50); Raise(nameof(HardExcursionThreshold)); }
    }
    public double ExcursionMinimumDuration {
        get => Limit(nameof(ExcursionMinimumDuration), 0.1, 60);
        set { SetLimit(nameof(ExcursionMinimumDuration), value, 0.1, 60); }
    }

    public bool EnableHardExcursion {
        get => Rule(nameof(EnableHardExcursion));
        set { SetRule(nameof(EnableHardExcursion), value); }
    }
    public double HardExcursionThreshold {
        get => Math.Max(ExcursionThreshold, Limit(nameof(HardExcursionThreshold), 0.05, 100));
        set => SetLimit(nameof(HardExcursionThreshold), double.IsFinite(value) ? Math.Max(value, ExcursionThreshold) : value, 0.05, 100);
    }

    public bool EnableStarCount {
        get => Rule(nameof(EnableStarCount));
        set { SetRule(nameof(EnableStarCount), value); }
    }
    public double MaxStarLossPercent {
        get => Limit(nameof(MaxStarLossPercent), 1, 95);
        set { SetLimit(nameof(MaxStarLossPercent), value, 1, 95); }
    }

    public bool EnableBackground {
        get => Rule(nameof(EnableBackground));
        set { SetRule(nameof(EnableBackground), value); }
    }
    public double MaxBackgroundIncreasePercent {
        get => Limit(nameof(MaxBackgroundIncreasePercent), 1, 500);
        set { SetLimit(nameof(MaxBackgroundIncreasePercent), value, 1, 500); }
    }
    public double MaxBackgroundDecreasePercent {
        get => SafeShapeValue(nameof(MaxBackgroundDecreasePercent), 30.0, 1, 95);
        set { accessor.SetValueDouble(nameof(MaxBackgroundDecreasePercent), double.IsFinite(value) ? Clamp(value, 1, 95) : 30.0); Raise(); }
    }

    public int BaselineWindow {
        get => IsSimple ? 8 : Clamp(accessor.GetValueInt32(nameof(BaselineWindow), 8), 4, 50);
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
        get => IsSimple ? 4 : Clamp(accessor.GetValueInt32(nameof(MinimumLearningFrames), 4), 2, BaselineWindow);
        set { accessor.SetValueInt32(nameof(MinimumLearningFrames), Clamp(value, 2, BaselineWindow)); Raise(); }
    }

    public double WorstMetricWeight {
        get => SafeShapeValue(nameof(WorstMetricWeight), 0.70, 0.50, 0.95);
        set { accessor.SetValueDouble(nameof(WorstMetricWeight), double.IsFinite(value) ? Clamp(value, 0.50, 0.95) : 0.70); Raise(); }
    }

    public RejectedFileAction RejectedFileAction {
        get => (RejectedFileAction)Clamp(accessor.GetValueInt32(nameof(RejectedFileAction), 0), 0, 2);
        set { accessor.SetValueInt32(nameof(RejectedFileAction), Clamp((int)value, 0, 2)); Raise(); Raise(nameof(RejectedFileActionIndex)); Raise(nameof(RejectedFileChoice)); }
    }
    public int RejectedFileActionIndex { get => (int)RejectedFileAction; set => RejectedFileAction = (RejectedFileAction)Clamp(value, 0, 2); }

    /// <summary>What happens to a rejected file, as one choice: 0 nothing, 1 BAD_ prefix, 2 Rejected folder.</summary>
    public int RejectedFileChoice {
        get => MonitorOnly || RejectedFileAction == RejectedFileAction.KeepInPlace ? 0 : (int)RejectedFileAction;
        set {
            int choice = Clamp(value, 0, 2);
            if (choice > 0) RejectedFileAction = (RejectedFileAction)choice;
            MonitorOnly = choice == 0;
            Raise();
        }
    }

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

    public void NotifyProfileChanged() {
        Migrate();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    // The web page restarts on a full refresh, so a change of level names only what it changes.
    private void RaiseLimits() {
        foreach (string name in LimitPresets.Names.Concat(RuleSwitches).Concat(new[] {
            nameof(Mode), nameof(IsExpert), nameof(IsSimple), nameof(Strictness), nameof(IsTolerant), nameof(IsBalanced), nameof(IsStrict), nameof(StrictnessTitle), nameof(LevelLines),
            nameof(StarSizeExample), nameof(SignalWeightExample), nameof(AdaptiveThresholdMode), nameof(AdaptiveThresholdModeIndex),
            nameof(ShapeTargetStars), nameof(BaselineWindow), nameof(MinimumLearningFrames), nameof(EarlierNightsDays) })) Raise(name);
    }
    public event PropertyChangedEventHandler PropertyChanged;
    /// <summary>The current limits for a session review: same values, no file action, and nothing written back.</summary>
    public QualitySettings CreateReviewCopy() => new(new OverlayOptionsAccessor(accessor)) { Enabled = true, MonitorOnly = true, ArcsecPerPixel = ArcsecPerPixel };

    private void Raise([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
}
