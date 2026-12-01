using System.ComponentModel;

namespace Doroti.Riverpod;

public abstract class ProviderBase
{
    private protected ProviderBase(IEnumerable<ProviderBase>? dependencies)
    {
        ScopedDependencies = dependencies?.SelectMany(dependency => dependency.ScopedDependencies.Prepend(dependency))
            .Distinct<ProviderBase>(ReferenceEqualityComparer.Instance).ToArray() ?? [];
    }

    internal IReadOnlyList<ProviderBase> ScopedDependencies { get; }
    internal abstract object? Create(Ref reference);
    internal abstract bool SameValue(object? previous, object? next);
    internal virtual Action? Observe(object? value, Action changed) => null;
}

/// <summary>A value built on first use and cached in its owning container.</summary>
public class Provider<T>(Func<Ref, T> create, IEnumerable<ProviderBase>? dependencies = null) : ProviderBase(dependencies)
{
    private readonly Func<Ref, T> _create = create ?? throw new ArgumentNullException(nameof(create));

    public virtual ProviderOverride OverrideWith(Func<Ref, T> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        return new ProviderOverride(this, reference => create(reference));
    }

    public ProviderOverride OverrideWithValue(T value) => new(this, _ => value);

    internal override object? Create(Ref reference) => _create(reference);
    internal override bool SameValue(object? previous, object? next) => EqualityComparer<T>.Default.Equals((T)previous!, (T)next!);
}

public sealed class ProviderOverride
{
    internal ProviderOverride(ProviderBase provider, Func<Ref, object?> create)
    {
        Provider = provider;
        Create = create;
    }

    internal ProviderBase Provider { get; }
    internal Func<Ref, object?> Create { get; }
}

/// <summary>Publishes property changes from a .NET ViewModel even when its identity stays the same.</summary>
public sealed class ChangeNotifierProvider<T> : Provider<T> where T : class, INotifyPropertyChanged
{
    public ChangeNotifierProvider(Func<Ref, T> create, IEnumerable<ProviderBase>? dependencies = null)
        : base(OwnNotifier(create), dependencies)
    {
    }

    public override ProviderOverride OverrideWith(Func<Ref, T> create) => base.OverrideWith(OwnNotifier(create));

    private static Func<Ref, T> OwnNotifier(Func<Ref, T> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        return reference =>
        {
            var notifier = create(reference);
            if (notifier is IDisposable disposable) reference.OnDispose(disposable.Dispose);
            return notifier;
        };
    }

    internal override Action Observe(object? value, Action changed)
    {
        var notifier = (T)value!;
        PropertyChangedEventHandler handler = (_, _) => changed();
        notifier.PropertyChanged += handler;
        return () => notifier.PropertyChanged -= handler;
    }
}

public abstract class Notifier<T>
{
    private Ref? _reference;
    private T _state = default!;

    protected Ref Ref => _reference ?? throw new InvalidOperationException("The notifier has not been built.");

    protected T State
    {
        get => _state;
        set
        {
            var reference = Ref;
            reference.EnsureCanPublish();
            _state = value;
            reference.Publish(value);
        }
    }

    public abstract T Build();

    internal T BuildWith(Ref reference)
    {
        _reference = reference;
        _state = Build();
        return _state;
    }
}

/// <summary>Exposes a synchronous notifier state and a separate provider for its commands.</summary>
public sealed class NotifierProvider<TNotifier, T> : Provider<T> where TNotifier : Notifier<T>
{
    public NotifierProvider(Func<TNotifier> create, IEnumerable<ProviderBase>? dependencies = null)
        : this(CreateInstance(create, dependencies))
    {
    }

    private NotifierProvider(Provider<TNotifier> instance)
        : base(reference => reference.Watch(instance).BuildWith(reference), [instance])
    {
        Notifier = new Provider<TNotifier>(reference =>
        {
            _ = reference.Watch(this);
            return reference.Watch(instance);
        }, [this, instance]);
    }

    public Provider<TNotifier> Notifier { get; }

    private static Provider<TNotifier> CreateInstance(Func<TNotifier> create, IEnumerable<ProviderBase>? dependencies)
    {
        ArgumentNullException.ThrowIfNull(create);
        return new Provider<TNotifier>(reference =>
        {
            var notifier = create();
            if (notifier is IDisposable disposable) reference.OnDispose(disposable.Dispose);
            return notifier;
        }, dependencies);
    }
}
