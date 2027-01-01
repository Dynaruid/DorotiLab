using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Doroti.Ui;

namespace Doroti.Host.Web;

/// <summary>
/// JSON the host exchanges with its JavaScript side, written without reflection so
/// it survives trimming. A writer with default options escapes text and formats
/// numbers the same way JsonSerializer does.
/// </summary>
internal static class BrowserJson
{
    public static string Text<TState>(TState state, Action<Utf8JsonWriter, TState> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer, state);
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static byte[] Bytes<TState>(TState state, Action<Utf8JsonWriter, TState> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            write(writer, state);
        }
        return buffer.WrittenSpan.ToArray();
    }

    public static void WriteNumberOrNull(this Utf8JsonWriter writer, string name, double? value)
    {
        if (value is { } number) writer.WriteNumber(name, number);
        else writer.WriteNull(name);
    }

    public static void WriteNumberOrNull(this Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number) writer.WriteNumber(name, number);
        else writer.WriteNull(name);
    }

    public static void WriteNumbers(this Utf8JsonWriter writer, ReadOnlySpan<double> values)
    {
        writer.WriteStartArray();
        foreach (var value in values) writer.WriteNumberValue(value);
        writer.WriteEndArray();
    }
}

/// <summary>Contracts read from the JavaScript side, whose property names are camel case.</summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    Converters = [typeof(DorotiResizeEpochJsonConverter)]
)]
[JsonSerializable(typeof(BrowserHostSnapshot))]
[JsonSerializable(typeof(DorotiResizeTraceEntry[]))]
[JsonSerializable(typeof(BrowserJavaScriptPluginResponse))]
internal sealed partial class BrowserHostJsonContext : JsonSerializerContext;

/// <summary>Framework contracts embedded in host requests, with the serializer's default options.</summary>
[JsonSerializable(typeof(WebViewCommand))]
internal sealed partial class BrowserRequestJsonContext : JsonSerializerContext;

internal sealed record BrowserJavaScriptPluginResponse(bool HasValue, string Base64);

/// <summary>
/// Reads a resize epoch as its JSON constructor defines it: the JavaScript side sends one
/// devicePixelRatio, which that constructor copies to both device scales. Generated
/// metadata cannot be used for this type. It assigns DeviceScaleX and DeviceScaleY after
/// construction even when the JSON has neither, which resets both to zero.
/// </summary>
internal sealed class DorotiResizeEpochJsonConverter : JsonConverter<DorotiResizeEpoch>
{
    public override DorotiResizeEpoch Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("A resize epoch must be a JSON object.");

        long generation = 0, timestampMicroseconds = 0;
        double logicalWidth = 0, logicalHeight = 0, devicePixelRatio = 0;
        int physicalWidth = 0, physicalHeight = 0;
        double? deviceScaleX = null, deviceScaleY = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString()!;
            reader.Read();
            if (Is(name, "generation")) generation = reader.GetInt64();
            else if (Is(name, "logicalWidth")) logicalWidth = reader.GetDouble();
            else if (Is(name, "logicalHeight")) logicalHeight = reader.GetDouble();
            else if (Is(name, "physicalWidth")) physicalWidth = reader.GetInt32();
            else if (Is(name, "physicalHeight")) physicalHeight = reader.GetInt32();
            else if (Is(name, "devicePixelRatio")) devicePixelRatio = reader.GetDouble();
            else if (Is(name, "timestampMicroseconds")) timestampMicroseconds = reader.GetInt64();
            else if (Is(name, "deviceScaleX")) deviceScaleX = reader.GetDouble();
            else if (Is(name, "deviceScaleY")) deviceScaleY = reader.GetDouble();
            else reader.Skip();
        }

        var epoch = new DorotiResizeEpoch(
            generation,
            logicalWidth,
            logicalHeight,
            physicalWidth,
            physicalHeight,
            devicePixelRatio,
            timestampMicroseconds
        );
        return deviceScaleX is null && deviceScaleY is null
            ? epoch
            : epoch with
            {
                DeviceScaleX = deviceScaleX ?? epoch.DeviceScaleX,
                DeviceScaleY = deviceScaleY ?? epoch.DeviceScaleY,
            };
    }

    // The host only reads epochs; nothing it sends to JavaScript contains one.
    public override void Write(
        Utf8JsonWriter writer,
        DorotiResizeEpoch value,
        JsonSerializerOptions options
    ) => throw new NotSupportedException("The browser host reads resize epochs and does not write them.");

    private static bool Is(string name, string member) =>
        string.Equals(name, member, StringComparison.OrdinalIgnoreCase);
}
