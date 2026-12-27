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
[assembly: AssemblyMetadata("LongDescription", "QualitySessionMeter looks at every LIGHT frame as soon as it is saved and says whether it is worth keeping, and why. Six checks: guiding, star shape, star width, clouds and sky, halo around bright stars, and signal weight. Choose how strict it is with Tolerant, Balanced or Strict, or set every limit in Expert. Rejected files can be marked, renamed or moved, never deleted, and the panel can undo it. It can also judge a night already on disk, repeat a sequence block until enough good frames are taken, write a report for each session, and show the session on a phone with a read-only local page that is off by default.")]
[assembly: AssemblyMetadata("FeaturedImageURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/featured.png")]
[assembly: AssemblyMetadata("ScreenshotURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/nina-panel.png")]
[assembly: AssemblyMetadata("AltScreenshotURL", "https://raw.githubusercontent.com/astropuzzo/QualitySessionMeter/main/docs/store/web-dashboard.png")]
[assembly: ComVisible(false)]
