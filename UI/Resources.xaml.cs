using System.ComponentModel.Composition;
using System.Windows;

namespace NINA.Plugin.QualitySessionMeter.UI;

[Export(typeof(ResourceDictionary))]
public partial class Resources : ResourceDictionary {
    public Resources() {
        InitializeComponent();
        // N.I.N.A. looks up the options page of a plugin under this key.
        this["QualitySessionMeter_Options"] = new OptionsHelpResources()["QualitySessionMeter_OptionsPage"];
    }
}
