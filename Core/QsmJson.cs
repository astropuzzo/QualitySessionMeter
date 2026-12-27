using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using System;

namespace NINA.Plugin.QualitySessionMeter.Core;

/// <summary>JSON for reports, saved history and the web pages. N.I.N.A. 2 and 3 both ship Newtonsoft.Json, so nothing extra is installed.</summary>
public static class QsmJson {
    private static readonly JsonSerializerSettings Compact = new() { Converters = { new FiniteDoubleJsonConverter() } };
    private static readonly JsonSerializerSettings Report = new() { Formatting = Formatting.Indented, Converters = { new StringEnumConverter(), new FiniteDoubleJsonConverter() } };

    public static string Serialize(object value) => JsonConvert.SerializeObject(value, Compact);
    public static string SerializeReport(object value) => JsonConvert.SerializeObject(value, Report);
    public static T Deserialize<T>(string json) => JsonConvert.DeserializeObject<T>(json, Compact);
}

/// <summary>JSON has no NaN. A value that was not measured is written as null and read back as NaN.</summary>
public sealed class FiniteDoubleJsonConverter : JsonConverter<double> {
    public override double ReadJson(JsonReader reader, Type objectType, double existingValue, bool hasExistingValue, JsonSerializer serializer) => reader.TokenType switch {
        JsonToken.Null => double.NaN,
        JsonToken.Float or JsonToken.Integer => Convert.ToDouble(reader.Value, System.Globalization.CultureInfo.InvariantCulture),
        _ => throw new JsonSerializationException($"Unexpected token {reader.TokenType} for a number.")
    };

    public override void WriteJson(JsonWriter writer, double value, JsonSerializer serializer) {
        if (double.IsFinite(value)) writer.WriteValue(value); else writer.WriteNull();
    }
}
