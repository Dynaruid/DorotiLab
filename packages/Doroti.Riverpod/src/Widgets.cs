using Doroti.Framework.Foundation;
using Doroti.Framework.Widgets;

namespace Doroti.Riverpod;

public sealed class ProviderScope(Widget child, IEnumerable<ProviderOverride>? overrides = null, Key? key = null)
    : StatefulWidget(key: key)
{
    private Widget Child { get; } = child;
    private IReadOnlyList<ProviderOverride> Overrides { get; } = overrides?.ToArray() ?? [];

    public static ProviderContainer ContainerOf(BuildContext context, bool listen = true)
    {
        var scope = listen
            ? context.dependOnInheritedWidgetOfExactType<UncontrolledProviderScope>()
            : context.getInheritedWidgetOfExactType<UncontrolledProviderScope>();
        return scope?.Container ?? throw new InvalidOperationException("A Consumer needs a ProviderScope ancestor.");
    }

    public override IState createState() => new ScopeState();

    private sealed class ScopeState : State<ProviderScope>
    {
        private ProviderContainer? _container;

        public override void didChangeDependencies()
        {
            base.didChangeDependencies();
            var parent = context.dependOnInheritedWidgetOfExactType<UncontrolledProviderScope>()?.Container;
            if (_container is null || !ReferenceEquals(parent, _container.Parent)) ReplaceContainer(parent);
        }

        public override void didUpdateWidget(ProviderScope oldWidget)
        {
            base.didUpdateWidget(oldWidget);
            if (!oldWidget.Overrides.SequenceEqual(widget.Overrides)) ReplaceContainer(_container?.Parent);
        }

        public override Widget build(BuildContext context) => new UncontrolledProviderScope(_container!, widget.Child);

        public override void dispose()
        {
            try { _container?.Dispose(); }
            finally { base.dispose(); }
        }

        private void ReplaceContainer(ProviderContainer? parent)
        {
            var previous = _container;
            _container = new ProviderContainer(parent, widget.Overrides);
            previous?.Dispose();
        }
    }
}

/// <summary>Exposes an externally owned container to widgets.</summary>
public sealed class UncontrolledProviderScope(ProviderContainer container, Widget child, Key? key = null)
    : InheritedWidget(key: key, child: child)
{
    public ProviderContainer Container { get; } = container;

    public override bool updateShouldNotify(InheritedWidget oldWidget) =>
        !ReferenceEquals(Container, ((UncontrolledProviderScope)oldWidget).Container);
}

/// <summary>Rebuilds its child when a provider watched by the builder changes.</summary>
public sealed class Consumer(Func<BuildContext, WidgetRef, Widget> builder, Key? key = null) : StatefulWidget(key: key)
{
    private Func<BuildContext, WidgetRef, Widget> Builder { get; } = builder;

    public override IState createState() => new ConsumerState();

    private sealed class ConsumerState : State<Consumer>
    {
        private readonly Dictionary<ProviderBase, IDisposable> _subscriptions = new(ReferenceEqualityComparer.Instance);
        private ProviderContainer _container = null!;

        public override void didChangeDependencies()
        {
            base.didChangeDependencies();
            var container = ProviderScope.ContainerOf(context);
            if (ReferenceEquals(_container, container)) return;

            ClearSubscriptions();
            _container = container;
        }

        public override Widget build(BuildContext context)
        {
            var reference = new WidgetRef(_container, _subscriptions, Rebuild);
            try { return widget.Builder(context, reference); }
            finally { reference.EndBuild(); }
        }

        public override void dispose()
        {
            ClearSubscriptions();
            base.dispose();
        }

        private void Rebuild()
        {
            if (mounted) setState(() => { });
        }

        private void ClearSubscriptions()
        {
            foreach (var subscription in _subscriptions.Values) subscription.Dispose();
            _subscriptions.Clear();
        }
    }
}

public sealed class WidgetRef
{
    private readonly ProviderContainer _container;
    private Dictionary<ProviderBase, IDisposable>? _subscriptions;
    private readonly HashSet<ProviderBase> _watched = new(ReferenceEqualityComparer.Instance);
    private readonly Action _rebuild;

    internal WidgetRef(ProviderContainer container, Dictionary<ProviderBase, IDisposable> subscriptions, Action rebuild)
    {
        _container = container;
        _subscriptions = subscriptions;
        _rebuild = rebuild;
    }

    public T Read<T>(Provider<T> provider) => _container.Read(provider);

    public T Watch<T>(Provider<T> provider)
    {
        var subscriptions = _subscriptions ?? throw new InvalidOperationException("Watch providers inside a Consumer builder.");
        _watched.Add(provider);
        var value = _container.Read(provider);
        if (!subscriptions.ContainsKey(provider)) subscriptions.Add(provider, _container.Listen(provider, _ => _rebuild()));
        return value;
    }

    public void Invalidate(ProviderBase provider) => _container.Invalidate(provider);

    internal void EndBuild()
    {
        var subscriptions = _subscriptions!;
        foreach (var provider in subscriptions.Keys.Where(provider => !_watched.Contains(provider)).ToArray())
        {
            subscriptions[provider].Dispose();
            subscriptions.Remove(provider);
        }
        _subscriptions = null;
    }
}
