using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Image.Interfaces;
using NINA.Plugin.QualitySessionMeter.Core;
using NINA.Plugin.QualitySessionMeter.Settings;
using NINA.Profile;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.ViewModel;
using System;
using System.ComponentModel.Composition;

namespace NINA.Plugin.QualitySessionMeter.UI;

/// <summary>The dockable N.I.N.A. creates. Everything it shows lives in <see cref="PanelViewModel"/>.</summary>
[Export(typeof(IDockableVM))]
public sealed class QualitySessionMeterDockable : DockableVM, IDisposable {
    public PanelViewModel Panel { get; }
    public override bool IsTool { get; } = true;

    [ImportingConstructor]
    public QualitySessionMeterDockable(IProfileService profileService, IImageSaveMediator imageSaveMediator, IGuiderMediator guiderMediator,
        ISequenceMediator sequenceMediator, IImagingMediator imagingMediator, IImageDataFactory imageDataFactory) : base(profileService) {
        Title = PluginConstants.DisplayName;
        ImageGeometry = PluginIcon.CreateMeterGeometry();
        var settings = new QualitySettings(new PluginOptionsAccessor(profileService, PluginConstants.Identifier));
        var runtime = QualitySessionRuntimeRegistry.GetOrCreate(profileService, imageSaveMediator, guiderMediator, sequenceMediator, settings);
        Panel = new PanelViewModel(runtime, imagingMediator, imageDataFactory, profileService);
    }

    public void Dispose() => Panel.Dispose();
}
