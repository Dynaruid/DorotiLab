using System.Text;
using System.Text.Json;

namespace Doroti.Ui;

internal static class WebViewScripts
{
    internal const int MaximumBytes = 2 * 1024 * 1024;
    internal static string Quote(string value) => "\"" + JsonEncodedText.Encode(value) + "\"";

    internal static string Evaluate(string source, bool awaitPromise = false, bool stringify = false, string? documentMarker = null)
    {
        var evaluation = awaitPromise ? "await (0,eval)(source)" : "(0,eval)(source)";
        var thenable = awaitPromise ? "" : """
            if (v && typeof v.then === "function") {
                Promise.resolve(v).catch(() => {});
                return { code: 2, error: "Promise results are unsupported in immediate mode." };
            }
            """;
        var expression = $$"""
            ({{(awaitPromise ? "async " : "")}}(source) => {
                {{(documentMarker is null ? "" : $"if (window.__dorotiWebViewMarker !== {Quote(documentMarker)}) return {{ code: 4, error: 'The target document was replaced.' }};")}}
                let v;
                try {
                    v = {{evaluation}};
                    {{thenable}}
                } catch (error) {
                    return { code: 5, error: String(error) };
                }
                if (v === undefined) return { undefined: true };
                try {
                    const json = JSON.stringify(v);
                    if (json === undefined) throw new Error("Value has no JSON representation.");
                    return { json };
                } catch (error) {
                    return { code: 8, error: String(error) };
                }
            })({{Quote(source)}})
            """;
        if (awaitPromise)
        {
            return $"return JSON.stringify(await ({expression}));";
        }
        return stringify ? $"JSON.stringify({expression})" : expression;
    }

    internal static (string? Json, bool Undefined) ReadResult(string? text)
    {
        try
        {
            using var document = JsonDocument.Parse(text ?? "null");
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new WebViewException(WebViewError.JavaScript, "Missing JavaScript result.");
            }
            if (root.TryGetProperty("error", out var error))
            {
                var code = root.TryGetProperty("code", out var kind)
                    ? (WebViewError)kind.GetInt32()
                    : WebViewError.JavaScript;
                throw new WebViewException(code, error.GetString() ?? "JavaScript evaluation failed.");
            }
            if (root.TryGetProperty("undefined", out var undefined) && undefined.GetBoolean())
            {
                return (null, true);
            }
            var json = root.GetProperty("json").GetString();
            if (json is null || Encoding.UTF8.GetByteCount(json) > MaximumBytes)
            {
                throw new WebViewException(WebViewError.Serialization, "Result has no JSON representation or exceeds 2 MiB.");
            }
            return (json, false);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            throw new WebViewException(WebViewError.Serialization, "Invalid JavaScript result envelope.");
        }
    }

    internal static void ObserveFault(Task task) =>
        _ = task.ContinueWith(static complete => _ = complete.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}
