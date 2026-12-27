using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Image.ImageData;
using NINA.Image.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.QualitySessionMeter.Compatibility;

/// <summary>
/// The N.I.N.A. calls whose parameters changed between 2.1 and 3.3. They are looked up in the running N.I.N.A.,
/// so one plugin file works in every version of the same generation.
/// </summary>
public static class HostApi {
    private static readonly MethodInfo CreateFromFile = typeof(IImageDataFactory).GetMethods().FirstOrDefault(m =>
        m.Name == "CreateFromFile" && m.GetParameters().Length >= 4 && m.GetParameters()[0].ParameterType == typeof(string));
    private static readonly MethodInfo RunningItems = typeof(ISequenceMediator).GetMethod("GetAdvancedSequencerCurrentRunningItems", Type.EmptyTypes);

    public static Task<IImageData> LoadImage(IImageDataFactory factory, string path, bool bayered, CancellationToken token) {
        if (CreateFromFile == null) throw new NotSupportedException("This N.I.N.A. version cannot open an image file for a plugin.");
        var arguments = CreateFromFile.GetParameters().Select(p =>
            p.ParameterType == typeof(string) ? path
            : p.ParameterType == typeof(int) ? 16
            : p.ParameterType == typeof(bool) ? bayered
            : p.ParameterType == typeof(CancellationToken) ? token
            // The raw converter matters only for camera raw files; QSM opens FITS and XISF.
            : p.ParameterType.IsEnum ? Enum.ToObject(p.ParameterType, 0)
            : (object)null).ToArray();
        try { return (Task<IImageData>)CreateFromFile.Invoke(factory, arguments); }
        catch (TargetInvocationException ex) when (ex.InnerException != null) { throw ex.InnerException; }
    }

    /// <summary>Arcseconds per guide camera pixel, or NaN when the guider does not report it.</summary>
    public static double GuidePixelScale(IGuiderMediator mediator) {
#if NETFRAMEWORK
        double scale = (mediator.GetDevice() as IGuider)?.PixelScale ?? double.NaN;
#else
        double scale = mediator.GetInfo()?.PixelScale ?? double.NaN;
#endif
        return scale > 0 ? scale : double.NaN;
    }

    public static int ReadoutMode(CameraParameter camera) {
#if NETFRAMEWORK
        return -1;
#else
        return camera?.ReadoutModeIndex ?? -1;
#endif
    }

    public static bool IsSequenceRunning(ISequenceMediator mediator) {
#if NETFRAMEWORK
        // N.I.N.A. 2 does not say whether a sequence runs. A running target container does.
        return mediator.Initialized && mediator.GetAllTargetsInAdvancedSequence()?.Any(t => t.Status == NINA.Core.Enum.SequenceEntityStatus.RUNNING) == true;
#else
        if (!mediator.IsAdvancedSequenceRunning()) return false;
        // Older versions only say that the sequence runs. Newer ones also list the running items.
        return RunningItems == null || (RunningItems.Invoke(mediator, null) as IEnumerable)?.Cast<object>().Any() == true;
#endif
    }
}
