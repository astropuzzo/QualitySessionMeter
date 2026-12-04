using NINA.Profile.Interfaces;
using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace NINA.Plugin.QualitySessionMeter.Settings;

/// <summary>
/// Reads through to the real plugin options and keeps every write to itself. A session review runs on
/// the user's current limits and can switch rules off for its own run without touching the profile.
/// </summary>
public sealed class OverlayOptionsAccessor : IPluginOptionsAccessor {
    private readonly IPluginOptionsAccessor source;
    private readonly Dictionary<string, object> local = new(StringComparer.Ordinal);

    public OverlayOptionsAccessor(IPluginOptionsAccessor source) => this.source = source ?? throw new ArgumentNullException(nameof(source));

    private bool TryGet<T>(string name, out T value) {
        if (local.TryGetValue(name, out var stored) && stored is T typed) { value = typed; return true; }
        value = default; return false;
    }

    public T GetValueEnum<T>(string name, T defaultValue) where T : struct, Enum => TryGet<T>(name, out var value) ? value : source.GetValueEnum(name, defaultValue);
    public void SetValueEnum<T>(string name, T value) where T : struct, Enum => local[name] = value;
    public Color GetValueColor(string name, Color defaultValue) => TryGet<Color>(name, out var value) ? value : source.GetValueColor(name, defaultValue);
    public void SetValueColor(string name, Color value) => local[name] = value;
    public bool GetValueBoolean(string name, bool defaultValue) => TryGet<bool>(name, out var value) ? value : source.GetValueBoolean(name, defaultValue);
    public void SetValueBoolean(string name, bool value) => local[name] = value;
    public byte GetValueByte(string name, byte defaultValue) => TryGet<byte>(name, out var value) ? value : source.GetValueByte(name, defaultValue);
    public void SetValueByte(string name, byte value) => local[name] = value;
    public sbyte GetValueSByte(string name, sbyte defaultValue) => TryGet<sbyte>(name, out var value) ? value : source.GetValueSByte(name, defaultValue);
    public void SetValueSByte(string name, sbyte value) => local[name] = value;
    public char GetValueChar(string name, char defaultValue) => TryGet<char>(name, out var value) ? value : source.GetValueChar(name, defaultValue);
    public void SetValueChar(string name, char value) => local[name] = value;
    public decimal GetValueDecimal(string name, decimal defaultValue) => TryGet<decimal>(name, out var value) ? value : source.GetValueDecimal(name, defaultValue);
    public void SetValueDecimal(string name, decimal value) => local[name] = value;
    public double GetValueDouble(string name, double defaultValue) => TryGet<double>(name, out var value) ? value : source.GetValueDouble(name, defaultValue);
    public void SetValueDouble(string name, double value) => local[name] = value;
    public float GetValueSingle(string name, float defaultValue) => TryGet<float>(name, out var value) ? value : source.GetValueSingle(name, defaultValue);
    public void SetValueSingle(string name, float value) => local[name] = value;
    public int GetValueInt32(string name, int defaultValue) => TryGet<int>(name, out var value) ? value : source.GetValueInt32(name, defaultValue);
    public void SetValueInt32(string name, int value) => local[name] = value;
    public uint GetValueUInt32(string name, uint defaultValue) => TryGet<uint>(name, out var value) ? value : source.GetValueUInt32(name, defaultValue);
    public void SetValueUInt32(string name, uint value) => local[name] = value;
    public long GetValueInt64(string name, long defaultValue) => TryGet<long>(name, out var value) ? value : source.GetValueInt64(name, defaultValue);
    public void SetValueInt64(string name, long value) => local[name] = value;
    public ulong GetValueUInt64(string name, ulong defaultValue) => TryGet<ulong>(name, out var value) ? value : source.GetValueUInt64(name, defaultValue);
    public void SetValueUInt64(string name, ulong value) => local[name] = value;
    public short GetValueInt16(string name, short defaultValue) => TryGet<short>(name, out var value) ? value : source.GetValueInt16(name, defaultValue);
    public void SetValueInt16(string name, short value) => local[name] = value;
    public ushort GetValueUInt16(string name, ushort defaultValue) => TryGet<ushort>(name, out var value) ? value : source.GetValueUInt16(name, defaultValue);
    public void SetValueUInt16(string name, ushort value) => local[name] = value;
    public string GetValueString(string name, string defaultValue) => TryGet<string>(name, out var value) ? value : source.GetValueString(name, defaultValue);
    public void SetValueString(string name, string value) => local[name] = value;
    public DateTime GetValueDateTime(string name, DateTime defaultValue) => TryGet<DateTime>(name, out var value) ? value : source.GetValueDateTime(name, defaultValue);
    public void SetValueDateTime(string name, DateTime value) => local[name] = value;
    public Guid GetValueGuid(string name, Guid defaultValue) => TryGet<Guid>(name, out var value) ? value : source.GetValueGuid(name, defaultValue);
    public void SetValueGuid(string name, Guid value) => local[name] = value;
}
