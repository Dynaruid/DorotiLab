namespace Doroti.Ui;

/// <summary>Owner-thread state for hosts that report the request and document lifecycle separately.</summary>
internal sealed class WebViewNavigation(PlatformViewHandle handle, Action<WebViewEvent> changed)
{
    public long Id { get; private set; }
    public long RequestId { get; private set; }
    public long Generation { get; private set; }
    public bool Loading { get; private set; }
    public bool Committed { get; private set; }
    public bool Ready { get; private set; }
    public string? Url { get; private set; }
    public WebViewRecovery Recovery { get; private set; }
    public event Action<WebViewError>? DocumentRetired;

    public long Begin(string? url, long request = 0)
    {
        Fail(WebViewError.NavigationChanged, "Navigation was replaced by a newer request.");
        Id++;
        RequestId = request;
        Loading = true;
        Committed = false;
        Emit(WebViewEventKind.Started, url: url);
        return Id;
    }

    public void Commit(string? url)
    {
        if (!Loading || Committed)
        {
            return;
        }

        Committed = true;
        Url = url;
        Retire(WebViewError.NavigationChanged);
        Emit(WebViewEventKind.Committed);
    }

    public void Complete(string? url)
    {
        if (!Loading)
        {
            return;
        }

        Loading = false;
        Ready = true;
        Recovery = WebViewRecovery.None;
        Url = url;
        Emit(WebViewEventKind.Completed);
    }

    public void Fail(WebViewError code, string? message)
    {
        if (!Loading)
        {
            return;
        }

        Loading = false;
        Emit(WebViewEventKind.Failed, message, code);
    }

    public void Observe(string? url)
    {
        Url = url;
        Emit(WebViewEventKind.StateChanged);
    }

    public void ProcessIssue(string message, WebViewRecovery recovery, bool lostDocument)
    {
        Recovery = recovery;
        if (lostDocument)
        {
            Retire(WebViewError.ProcessFailed);
            Fail(WebViewError.ProcessFailed, message);
        }
        Emit(lostDocument ? WebViewEventKind.ProcessFailed : WebViewEventKind.Diagnostic,
            message, lostDocument ? WebViewError.ProcessFailed : null);
    }

    private void Retire(WebViewError error)
    {
        Generation++;
        Ready = false;
        DocumentRetired?.Invoke(error);
    }

    public void Emit(WebViewEventKind kind, string? error = null, WebViewError? code = null, string? url = null) =>
        changed(new(handle, Id, Generation, kind, url ?? Url, error)
        {
            NavigationRequestId = RequestId,
            FailureCode = code,
            DocumentReady = Ready,
            Recovery = Recovery,
        });
}
