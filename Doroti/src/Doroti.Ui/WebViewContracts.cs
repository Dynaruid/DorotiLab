using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Doroti.Ui;

public enum WebViewProfile
{
    Ephemeral,
    SharedPersistent,
    BrowserDefault,
}

public enum WebViewError
{
    NotReady,
    Closed,
    Unsupported,
    InvalidRequest,
    NavigationChanged,
    JavaScript,
    ProcessFailed,
    Busy,
    Serialization,
    Timeout,
    NavigationFailed,
    NavigationStopped,
    PageFunction,
}

public sealed class WebViewException(WebViewError code, string message) : Exception(message)
{
    public WebViewError Code { get; } = code;
    public int? NativeStatus { get; init; }
    public string? NativeOperation { get; init; }
    public ulong? NativeOwner { get; init; }
}

public enum WebViewOperation
{
    Features,
    State,
    Navigate,
    LoadHtml,
    Reload,
    Stop,
    Back,
    Forward,
    EvaluateJavaScript,
    ClearData,
    CallPage,
}

public enum WebViewEventKind
{
    Started,
    Committed,
    Completed,
    Failed,
    ProcessFailed,
    Message,
    StateChanged,
    LoadUnverified,
    BridgeReady,
    Diagnostic,
}

public enum WebViewRecovery
{
    None,
    Retry,
    Reload,
    Recreate,
}

public enum WebViewJavaScriptMode
{
    PlatformDefault,
    Immediate,
    AwaitPromise,
}

public sealed record WebViewEvent(
    PlatformViewHandle Handle,
    long NavigationId,
    long DocumentGeneration,
    WebViewEventKind Kind,
    string? Url,
    string? Error = null,
    string? MessageName = null,
    string? MessageJson = null,
    long MessageRequestId = 0
)
{
    public long NavigationRequestId { get; init; }
    public WebViewError? FailureCode { get; init; }
    public WebViewRecovery Recovery { get; init; }
    public bool? DocumentReady { get; init; }
}

public sealed record WebViewCommand(
    WebViewOperation Operation,
    string? Text = null,
    long DocumentGeneration = 0
)
{
    public long NavigationRequestId { get; init; }
    public WebViewJavaScriptMode JavaScriptMode { get; init; }
    public string? FunctionName { get; init; }
}

public sealed record WebViewFeatures(
    bool Navigation,
    bool JavaScript,
    bool EphemeralProfile,
    bool SharedPersistentProfile,
    bool ClearAllData,
    bool ScriptMessages = false,
    bool AppContentScheme = false,
    bool IsolatedPersistentProfile = false,
    bool FirstContentFrame = false
)
{
    public bool BrowserDefaultProfile { get; init; }
    public bool BackForward { get; init; }
    public bool? Reload { get; init; }
    public bool? Stop { get; init; }
    public bool JavaScriptPromises { get; init; }
    public bool PageCalls { get; init; }
    public bool Supports(WebViewOperation operation) => operation switch
    {
        WebViewOperation.Features or WebViewOperation.State => true,
        WebViewOperation.Navigate or WebViewOperation.LoadHtml => Navigation,
        WebViewOperation.Reload => Reload ?? Navigation,
        WebViewOperation.Stop => Stop ?? Navigation,
        WebViewOperation.Back or WebViewOperation.Forward => Navigation && BackForward,
        WebViewOperation.EvaluateJavaScript => JavaScript,
        WebViewOperation.ClearData => ClearAllData,
        WebViewOperation.CallPage => PageCalls,
        _ => false,
    };
}

public sealed record WebViewResult(
    long RequestId,
    long NavigationId,
    long DocumentGeneration,
    string? Json = null,
    bool IsUndefined = false,
    string? Url = null,
    string? Title = null,
    bool IsLoading = false,
    bool CanGoBack = false,
    bool CanGoForward = false,
    WebViewFeatures? Features = null
)
{
    // Additive properties preserve native backends' existing constructor/deconstruction ABI.
    public bool HistoryKnown { get; init; } = true;
    public bool NavigationStateKnown { get; init; } = true;
    public bool? DocumentReady { get; init; }
    public bool BridgeReady { get; init; }
    public WebViewRecovery Recovery { get; init; }
}

/// <summary>A document observed by one WebView controller.</summary>
public sealed record WebViewDocument(
    PlatformViewHandle Handle,
    long NavigationId,
    long DocumentGeneration,
    string? Url,
    bool NavigationStateKnown
);

/// <summary>JSON null is a value. JavaScript undefined has no JSON representation.</summary>
public sealed record WebViewJavaScriptResult<T>(T? Value, bool IsUndefined);

public sealed record WebViewResource(string ResourceKey, string MimeType);

/// <summary>Copied, versioned creation settings. Default profile is private and isolated per view.
/// Browser hosts require explicit BrowserDefault and reject native private-profile requests.
/// Remote navigation is limited to HTTP(S). AllowedOrigins null leaves the origin
/// restriction unset; an empty list denies all HTTP(S) controller navigation.
/// HTML/app content has its own policy. No file access, popup or external protocol launch.</summary>
public sealed record WebViewOptions(
    string? Html = null,
    WebViewProfile Profile = WebViewProfile.Ephemeral,
    string[]? AllowedOrigins = null,
    Dictionary<string, WebViewResource>? Resources = null,
    string[]? MessageOrigins = null
)
{
    public const string Prefix = "doroti-webview:1\n";

    public ReadOnlyMemory<byte> Encode()
    {
        Validate();
        return Encoding.UTF8.GetBytes(
            Prefix + JsonSerializer.Serialize(this, WebViewJsonContext.Default.WebViewOptions)
        );
    }

    public void Validate()
    {
        if (Profile == WebViewProfile.BrowserDefault && !OperatingSystem.IsBrowser())
        {
            throw new WebViewException(
                WebViewError.Unsupported,
                "BrowserDefault is only available in a browser host."
            );
        }

        if (!Enum.IsDefined(Profile) || Encoding.UTF8.GetByteCount(Html ?? "") > 2 * 1024 * 1024)
        {
            throw new WebViewException(
                WebViewError.InvalidRequest,
                "Invalid WebView profile or HTML larger than 2 MiB."
            );
        }

        if (
            (Resources?.Count ?? 0) > 256
            || (AllowedOrigins?.Length ?? 0) > 128
            || (MessageOrigins?.Length ?? 0) > 128
        )
        {
            throw new WebViewException(
                WebViewError.InvalidRequest,
                "Too many content routes or origins."
            );
        }

        foreach (var (path, resource) in Resources ?? [])
        {
            if (
                resource is null
                || !path.StartsWith('/')
                || path.Contains("..")
                || path.IndexOfAny(['%', '\\', '?', '#']) >= 0
                || string.IsNullOrWhiteSpace(resource.ResourceKey)
                || string.IsNullOrWhiteSpace(resource.MimeType)
                || resource.MimeType.Any(char.IsControl)
            )
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "App content requires an exact absolute URL path and a manifest resource key/MIME type."
                );
            }
        }

        foreach (var origin in MessageOrigins ?? [])
        {
            if (
                origin != "doroti-app://content"
                && (
                    !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                    || uri.Scheme is not ("https" or "http")
                    || uri.GetLeftPart(UriPartial.Authority) != origin
                )
            )
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "MessageOrigins must contain canonical HTTP(S) or doroti-app://content origins."
                );
            }
        }

        foreach (var origin in AllowedOrigins ?? [])
        {
            if (
                !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("https" or "http")
                || uri.GetLeftPart(UriPartial.Authority) != origin
            )
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "AllowedOrigins must contain canonical HTTP(S) origins without paths."
                );
            }
        }
    }
}

public interface IWebViewHostCapability
{
    Task<WebViewResult> ExecuteWebViewAsync(
        PlatformViewHandle handle,
        WebViewCommand command,
        CancellationToken cancellationToken = default
    );
    event Action<WebViewEvent>? WebViewChanged;
}

[JsonSerializable(typeof(WebViewOptions))]
[JsonSerializable(typeof(WebViewResult))]
public sealed partial class WebViewJsonContext : JsonSerializerContext;
