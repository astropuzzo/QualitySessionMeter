using System;
using System.Collections.Generic;
using System.Globalization;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>
/// Gives frames without a target name a name of their own by where the telescope points, so two unnamed fields
/// are never compared with each other. The names last for one session.
/// </summary>
public sealed class FieldNames {
    public const string Prefix = "@";
    private const double SameFieldDegrees = 0.5;
    private readonly List<(double Ra, double Dec, string Name)> fields = new();

    public string Resolve(string target, double raDegrees, double decDegrees) {
        if (!string.IsNullOrWhiteSpace(target)) return target;
        if (!double.IsFinite(raDegrees) || !double.IsFinite(decDegrees)) return "";
        foreach (var field in fields) {
            double ra = Math.Abs(field.Ra - raDegrees) % 360; if (ra > 180) ra = 360 - ra;
            double x = ra * Math.Cos(decDegrees * Math.PI / 180), y = field.Dec - decDegrees;
            if (x * x + y * y <= SameFieldDegrees * SameFieldDegrees) return field.Name;
        }
        string name = Prefix + raDegrees.ToString("0.0", CultureInfo.InvariantCulture) + decDegrees.ToString("+0.0;-0.0", CultureInfo.InvariantCulture);
        fields.Add((raDegrees, decDegrees, name));
        return name;
    }

    public void Clear() => fields.Clear();
}
