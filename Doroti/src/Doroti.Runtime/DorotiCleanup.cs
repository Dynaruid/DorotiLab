namespace Doroti.Runtime;

/// <summary>Attempts every owned cleanup, preserving all failures for the caller.</summary>
public static class DorotiCleanup
{
    public static void Run(params Action[] actions)
    {
        List<Exception>? failures = null;
        foreach (var action in actions)
        {
            try { action(); }
            catch (Exception error) { (failures ??= []).Add(error); }
        }
        if (failures is not null) throw new AggregateException("Owner cleanup failed.", failures);
    }

    /// <summary>Disposes both, in order, like <see cref="Run"/> with two actions but
    /// without allocating: for scopes entered and left many times a frame.</summary>
    public static void Dispose(IDisposable? first, IDisposable? second)
    {
        List<Exception>? failures = null;
        try { first?.Dispose(); }
        catch (Exception error) { (failures ??= []).Add(error); }
        try { second?.Dispose(); }
        catch (Exception error) { (failures ??= []).Add(error); }
        if (failures is not null) throw new AggregateException("Owner cleanup failed.", failures);
    }
}
