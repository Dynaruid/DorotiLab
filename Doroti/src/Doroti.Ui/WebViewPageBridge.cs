using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Doroti.Ui;

/// <summary>Document-scoped requests on the main-frame, origin-checked message transport.</summary>
internal sealed class WebViewPageBridge(Action ready)
{
    private readonly Dictionary<long, TaskCompletionSource<(string? Json, bool Undefined)>> _calls = [];
    private string? _nonce;
    private string? _origin;
    private long _generation;
    private long _lastMessage;
    public bool Ready { get; private set; }

    public string Install(long generation, string origin, string send)
    {
        _generation = generation;
        _nonce = Guid.NewGuid().ToString("N");
        _origin = origin;
        return $$"""
            (() => {
                if (location.protocol + "//" + location.host !== {{WebViewScripts.Quote(origin)}}) return false;
                const send = {{send}};
                const documentGeneration = {{generation.ToString(CultureInfo.InvariantCulture)}};
                const nonce = {{WebViewScripts.Quote(_nonce)}};
                const functions = new Map();
                let requestId = 0;
                function post(message) {
                    send({ ...message, version: 1, documentGeneration, nonce });
                }
                window.doroti = {
                    postMessage(name, payload) { post({ name, payload, requestId: ++requestId }); },
                    register(name, callback) {
                        if (typeof name !== "string" || !name || name.length > 128 ||
                            typeof callback !== "function") throw new TypeError("Invalid page function.");
                        functions.set(name, callback);
                    },
                    ready() { post({ kind: "ready" }); },
                    _invoke(token, id, name, args) {
                        if (token !== nonce) return false;
                        (async () => {
                            let value;
                            try {
                                if (!functions.has(name)) throw new Error("Page function is not registered.");
                                value = await functions.get(name)(args);
                            } catch (error) {
                                post({ kind: "reply", requestId: id, code: 12, error: String(error).slice(0, 4096) });
                                return;
                            }
                            try {
                                if (value === undefined) {
                                    post({ kind: "reply", requestId: id, undefined: true });
                                    return;
                                }
                                const json = JSON.stringify(value);
                                if (json === undefined ||
                                    new TextEncoder().encode(JSON.stringify(json)).length > 64000)
                                    throw new Error("Page result has no JSON representation or exceeds the message limit.");
                                post({ kind: "reply", requestId: id, json });
                            } catch (error) {
                                post({ kind: "reply", requestId: id, code: 8, error: String(error).slice(0, 4096) });
                            }
                        })();
                        return true;
                    }
                };
                window.dispatchEvent(new Event("doroti-ready"));
                return true;
            })()
            """;
    }

    public (string Name, string Json, long Id)? Receive(string text, string origin)
    {
        if (_nonce is null || _origin != origin || Encoding.UTF8.GetByteCount(text) > 64 * 1024)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var value = document.RootElement;
            if (value.GetProperty("version").GetInt32() != 1 ||
                value.GetProperty("documentGeneration").GetInt64() != _generation ||
                value.GetProperty("nonce").GetString() != _nonce)
            {
                return null;
            }

            if (value.TryGetProperty("kind", out var kind))
            {
                if (kind.GetString() == "ready" && !Ready)
                {
                    Ready = true;
                    ready();
                }
                else if (kind.GetString() == "reply" &&
                    _calls.Remove(value.GetProperty("requestId").GetInt64(), out var completion))
                {
                    try
                    {
                        completion.TrySetResult(WebViewScripts.ReadResult(text));
                    }
                    catch (WebViewException error)
                    {
                        completion.TrySetException(error);
                    }
                }
                return null;
            }

            var name = value.GetProperty("name").GetString();
            var id = value.GetProperty("requestId").GetInt64();
            if (string.IsNullOrEmpty(name) || name.Length > 128 || id <= _lastMessage)
            {
                return null;
            }
            var payload = value.GetProperty("payload").GetRawText();
            _lastMessage = id;
            return (name, payload, id);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or
            KeyNotFoundException or FormatException or OverflowException)
        {
            return null;
        }
    }

    public async Task<(string? Json, bool Undefined)> CallAsync(
        long id, WebViewCommand command, Func<string, Task<bool>> send, CancellationToken token)
    {
        if (!Ready || _nonce is null)
        {
            throw new WebViewException(WebViewError.NotReady, "Wait for the page bridge to acknowledge readiness.");
        }
        if (string.IsNullOrEmpty(command.FunctionName) || command.FunctionName.Length > 128)
        {
            throw new WebViewException(WebViewError.InvalidRequest, "A page function name must contain 1 to 128 characters.");
        }
        if (_calls.Count >= 16)
        {
            throw new WebViewException(WebViewError.Busy, "At most 16 page calls may be pending.");
        }
        var args = command.Text ?? "null";
        try
        {
            using var _ = JsonDocument.Parse(args);
        }
        catch (JsonException)
        {
            throw new WebViewException(WebViewError.InvalidRequest, "Page call arguments must be JSON.");
        }

        var completion = new TaskCompletionSource<(string? Json, bool Undefined)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _calls.Add(id, completion);
        var script = $$"""
            window.doroti?._invoke({{WebViewScripts.Quote(_nonce)}}, {{id.ToString(CultureInfo.InvariantCulture)}},
                {{WebViewScripts.Quote(command.FunctionName)}}, JSON.parse({{WebViewScripts.Quote(args)}})) === true
            """;
        _ = Deliver();
        try
        {
            return await completion.Task.WaitAsync(TimeSpan.FromSeconds(15), token);
        }
        catch (TimeoutException)
        {
            throw new WebViewException(WebViewError.Timeout, "Page function exceeded 15 seconds.");
        }
        finally
        {
            if (!completion.Task.IsCompletedSuccessfully) WebViewScripts.ObserveFault(completion.Task);
        }

        async Task Deliver()
        {
            try
            {
                if (!await send(script))
                {
                    throw new WebViewException(WebViewError.NavigationChanged, "The target page bridge is no longer active.");
                }
            }
            catch (Exception error)
            {
                if (_calls.Remove(id))
                {
                    completion.TrySetException(error);
                }
            }
        }
    }

    public void Retire(WebViewError code)
    {
        Ready = false;
        _nonce = null;
        _origin = null;
        _lastMessage = 0;
        foreach (var completion in _calls.Values)
        {
            completion.TrySetException(new WebViewException(code, "The page bridge was retired."));
        }
        _calls.Clear();
    }
}
