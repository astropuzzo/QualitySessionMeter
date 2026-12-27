using System.Reflection;
using System.Runtime.InteropServices;

[assembly: Guid("bf861692-b3de-4fdc-8a74-d2b97434f49d")]
#if NETFRAMEWORK
[assembly: AssemblyMetadata("MinimumApplicationVersion", "2.1.0.9001")]
#else
[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.1.0.9001")]
#endif
[assembly: AssemblyMetadata("License", "Apache-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.apache.org/licenses/LICENSE-2.0")]
[assembly: AssemblyMetadata("Repository", "https://github.com/astropuzzo/QualitySessionMeter")]
[assembly: AssemblyMetadata("Homepage", "https://github.com/astropuzzo/QualitySessionMeter")]
[assembly: AssemblyMetadata("Tags", "Quality,Subframe,Guiding,Clouds,Session,Imaging,Monitoring")]
[assembly: AssemblyMetadata("ChangelogURL", "https://github.com/astropuzzo/QualitySessionMeter/releases")]
[assembly: AssemblyMetadata("LongDescription", "QualitySessionMeter evaluates completed LIGHT frames using exposure-specific guiding, star shape and stellar signal. Multi-region analysis verifies guide flags and compares stellar signal with clean references for the same target and imaging setup. Background changes are reported separately and cannot reject a frame alone. QSM provides frame review with debayered color display, session reports, Valid Frame Target and a read-only local Web Dashboard. Rejected-file actions are reversible. The Web Dashboard is disabled by default and provides no remote control.")]
[assembly: AssemblyMetadata("FeaturedImageURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/featured.png")]
[assembly: AssemblyMetadata("ScreenshotURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/nina-panel.png")]
[assembly: AssemblyMetadata("AltScreenshotURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/web-dashboard.png")]
[assembly: ComVisible(false)]
