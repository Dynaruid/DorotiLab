namespace Doroti.Riverpod;

/// <summary>Owns cached provider values and their subscriptions on one execution context.</summary>
public sealed class ProviderContainer : IDisposable
{
    private readonly Dictionary<ProviderBase, ProviderOverride> _overrides;
    private readonly Dictionary<ProviderBase, ProviderEntry> _entries = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<ProviderContainer> _children = [];
    private readonly HashSet<ProviderSubscription> _subscriptions = [];
    private bool _disposed;

    public ProviderContainer(ProviderContainer? parent = null, IEnumerable<ProviderOverride>? overrides = null)
    {
        parent?.ThrowIfDisposed();
        _overrides = new Dictionary<ProviderBase, ProviderOverride>(ReferenceEqualityComparer.Instance);
        foreach (var replacement in overrides ?? []) _overrides.Add(replacement.Provider, replacement);
        Parent = parent;
        Updates = parent?.Updates ?? new ProviderUpdates();
        parent?._children.Add(this);
    }

    public ProviderContainer? Parent { get; }
    internal ProviderUpdates Updates { get; }

    public T Read<T>(Provider<T> provider) => (T)GetEntry(provider).Read()!;

    public IDisposable Listen<T>(Provider<T> provider, Action<T> listener, bool fireImmediately = false)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var entry = GetEntry(provider);
        var current = entry.Read();
        var subscription = entry.Listen(value => listener((T)value!), _subscriptions);
        try
        {
            if (fireImmediately) listener((T)current!);
            return subscription;
        }
        catch
        {
            subscription.Dispose();
            throw;
        }
    }

    public void Invalidate(ProviderBase provider)
    {
        var owner = FindOwner(provider);
        if (owner._entries.TryGetValue(provider, out var entry)) Updates.Invalidate(entry);
    }

    public T Refresh<T>(Provider<T> provider)
    {
        Invalidate(provider);
        return Read(provider);
    }

    internal ProviderEntry GetEntry(ProviderBase provider)
    {
        var owner = FindOwner(provider);
        if (!owner._entries.TryGetValue(provider, out var entry))
        {
            owner._overrides.TryGetValue(provider, out var replacement);
            entry = new ProviderEntry(owner, provider, replacement);
            owner._entries.Add(provider, entry);
        }
        return entry;
    }

    private ProviderContainer FindOwner(ProviderBase provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ThrowIfDisposed();
        return Parent is null || _overrides.ContainsKey(provider) || provider.ScopedDependencies.Any(_overrides.ContainsKey)
            ? this
            : Parent.FindOwner(provider);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var errors = new List<Exception>();
        foreach (var child in _children.ToArray()) ProviderCallbacks.Run(child.Dispose, errors);
        foreach (var subscription in _subscriptions.ToArray()) subscription.Dispose();
        foreach (var entry in _entries.Values) DisposeDependentsFirst(entry, errors);
        _entries.Clear();
        Parent?._children.Remove(this);
        ProviderCallbacks.Throw(errors);
    }

    private void DisposeDependentsFirst(ProviderEntry entry, List<Exception> errors)
    {
        if (entry.IsDisposed) return;
        foreach (var dependent in entry.Dependents.ToArray())
        {
            if (ReferenceEquals(dependent.Container, this)) DisposeDependentsFirst(dependent, errors);
        }
        ProviderCallbacks.Run(entry.Dispose, errors);
    }
}

/// <summary>Reads dependencies and registers cleanup for one provider build.</summary>
public sealed class Ref
{
    private readonly ProviderEntry _entry;
    private readonly List<Action> _cleanup = [];
    private bool _built;
    private bool _disposed;

    internal Ref(ProviderEntry entry) => _entry = entry;
    internal HashSet<ProviderEntry> Dependencies { get; } = [];

    public T Read<T>(Provider<T> provider)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _entry.Container.Read(provider);
    }

    public T Watch<T>(Provider<T> provider)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_built) throw new InvalidOperationException("Watch dependencies while building a provider.");
        var dependency = _entry.Container.GetEntry(provider);
        var value = (T)dependency.Read()!;
        Dependencies.Add(dependency);
        return value;
    }

    public void OnDispose(Action cleanup)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _cleanup.Add(cleanup);
    }

    internal void FinishBuild() => _built = true;

    internal void EnsureCanPublish()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_built) throw new InvalidOperationException("Return the initial state from Build before assigning State.");
    }

    internal void Publish<T>(T value) => _entry.Publish(value);

    internal void Dispose()
    {
        _disposed = true;
        var errors = new List<Exception>();
        for (var index = _cleanup.Count - 1; index >= 0; index--) ProviderCallbacks.Run(_cleanup[index], errors);
        _cleanup.Clear();
        ProviderCallbacks.Throw(errors);
    }
}

internal sealed class ProviderEntry(ProviderContainer container, ProviderBase provider, ProviderOverride? replacement)
{
    private readonly List<Action<object?>> _listeners = [];
    private Ref? _reference;
    private Action? _unsubscribe;
    private bool _dirty = true;
    private bool _building;

    public ProviderContainer Container { get; } = container;
    public ProviderBase Provider { get; } = provider;
    public HashSet<ProviderEntry> Dependents { get; } = [];
    public object? Value { get; private set; }
    public bool HasListeners => _listeners.Count > 0;
    public bool IsDisposed { get; private set; }

    public object? Read()
    {
        if (_building) throw new InvalidOperationException("Circular provider dependency.");
        if (!_dirty) return Value;

        var previous = _reference;
        var previousSubscription = _unsubscribe;
        var reference = new Ref(this);
        _building = true;
        try
        {
            var next = replacement is null ? Provider.Create(reference) : replacement.Create(reference);
            ObjectDisposedException.ThrowIf(IsDisposed, Container);
            var unsubscribe = Provider.Observe(next, () =>
            {
                if (ReferenceEquals(_reference, reference)) Container.Updates.Publish(this);
            });

            DetachDependencies();
            foreach (var dependency in reference.Dependencies) dependency.Dependents.Add(this);
            _reference = reference;
            _unsubscribe = unsubscribe;
            Value = next;
            _dirty = false;
            reference.FinishBuild();
        }
        catch (Exception error)
        {
            try { reference.Dispose(); }
            catch (Exception cleanupError) { throw new AggregateException(error, cleanupError); }
            throw;
        }
        finally
        {
            _building = false;
        }

        Release(previousSubscription, previous);
        return Value;
    }

    public void MarkDirty() => _dirty = true;

    public void Publish(object? value)
    {
        var changed = !Provider.SameValue(Value, value);
        Value = value;
        if (changed) Container.Updates.Publish(this);
    }

    public ProviderSubscription Listen(Action<object?> listener, HashSet<ProviderSubscription> subscriptions)
    {
        _listeners.Add(listener);
        var subscription = new ProviderSubscription(() => _listeners.Remove(listener), subscriptions);
        subscriptions.Add(subscription);
        return subscription;
    }

    public void Notify(object? value, List<Exception> errors)
    {
        foreach (var listener in _listeners.ToArray())
        {
            if (_listeners.Contains(listener)) ProviderCallbacks.Run(() => listener(value), errors);
        }
    }

    public void Dispose()
    {
        IsDisposed = true;
        _listeners.Clear();
        DetachDependencies();
        var reference = _reference;
        var unsubscribe = _unsubscribe;
        _reference = null;
        _unsubscribe = null;
        Release(unsubscribe, reference);
    }

    private void DetachDependencies()
    {
        if (_reference is null) return;
        foreach (var dependency in _reference.Dependencies) dependency.Dependents.Remove(this);
    }

    private static void Release(Action? unsubscribe, Ref? reference)
    {
        try { unsubscribe?.Invoke(); }
        finally { reference?.Dispose(); }
    }
}

internal sealed class ProviderUpdates
{
    private readonly Dictionary<ProviderEntry, PendingChange> _pending = [];
    private bool _dispatching;

    public void Publish(ProviderEntry source) => Schedule(source, rebuildSource: false);
    public void Invalidate(ProviderEntry source) => Schedule(source, rebuildSource: true);

    private void Schedule(ProviderEntry source, bool rebuildSource)
    {
        // Invalidate the whole dependency graph before rebuilding any subscribed value.
        var visited = new HashSet<ProviderEntry>();
        var queue = new Queue<ProviderEntry>();
        queue.Enqueue(source);
        while (queue.TryDequeue(out var entry))
        {
            if (entry.IsDisposed || !visited.Add(entry)) continue;
            var publish = ReferenceEquals(entry, source) && !rebuildSource;
            if (entry.HasListeners)
            {
                var previous = _pending.TryGetValue(entry, out var pending) ? pending : new PendingChange(entry.Value, false);
                _pending[entry] = previous with { Force = publish || previous.Force };
            }
            if (!publish) entry.MarkDirty();
            foreach (var dependent in entry.Dependents) queue.Enqueue(dependent);
        }

        if (_dispatching) return;
        _dispatching = true;
        var errors = new List<Exception>();
        try
        {
            while (_pending.Count > 0)
            {
                var changes = _pending.ToArray();
                _pending.Clear();
                var ready = new List<(ProviderEntry Entry, object? Value)>();
                foreach (var (entry, change) in changes)
                {
                    if (entry.IsDisposed || !entry.HasListeners) continue;
                    ProviderCallbacks.Run(() =>
                    {
                        var next = entry.Read();
                        if (change.Force || !entry.Provider.SameValue(change.Previous, next)) ready.Add((entry, next));
                    }, errors);
                }
                foreach (var (entry, value) in ready) entry.Notify(value, errors);
            }
        }
        finally
        {
            _dispatching = false;
        }
        ProviderCallbacks.Throw(errors);
    }

    private readonly record struct PendingChange(object? Previous, bool Force);
}

internal sealed class ProviderSubscription(Action unsubscribe, HashSet<ProviderSubscription> owner) : IDisposable
{
    private Action? _unsubscribe = unsubscribe;

    public void Dispose()
    {
        var remove = Interlocked.Exchange(ref _unsubscribe, null);
        if (remove is null) return;
        owner.Remove(this);
        remove();
    }
}

internal static class ProviderCallbacks
{
    public static void Run(Action callback, List<Exception> errors)
    {
        try { callback(); }
        catch (Exception error) { errors.Add(error); }
    }

    public static void Throw(List<Exception> errors)
    {
        if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(errors[0]);
        if (errors.Count > 1) throw new AggregateException(errors);
    }
}
