using System.Text.Json;
using System.Text.Json.Serialization;

namespace Doroti.Host.Web;

/// <summary>
/// Serializer options for diagnostics exported to JavaScript. Frame traces carry
/// non-finite values (an unbounded scroll view's max extent is +Infinity), which
/// the default number handling rejects. JSON has no such literals, so they are
/// written as null. Property naming is unchanged from the default options.
/// </summary>
internal static class BrowserDiagnosticsJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        // A converter for T also applies to T? through the built-in nullable converter.
        Converters = { new FiniteDoubleConverter(), new FiniteSingleConverter() },
    };

    private sealed class FiniteDoubleConverter : JsonConverter<double>
    {
        public override double Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => reader.GetDouble();

        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options)
        {
            if (double.IsFinite(value))
                writer.WriteNumberValue(value);
            else
                writer.WriteNullValue();
        }
    }

    private sealed class FiniteSingleConverter : JsonConverter<float>
    {
        public override float Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => reader.GetSingle();

        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
        {
            if (float.IsFinite(value))
                writer.WriteNumberValue(value);
            else
                writer.WriteNullValue();
        }
    }
}
