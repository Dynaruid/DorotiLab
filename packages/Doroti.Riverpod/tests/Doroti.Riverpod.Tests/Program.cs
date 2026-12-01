using System.ComponentModel;
using Doroti.Riverpod;

CacheAndScopes();
NotifierUpdates();
ChangingDependencies();
ObservableLifetime();
RecoverFromFactoryFailure();
Console.WriteLine("PASS: provider cache, scoped overrides, notifier identity, dependency updates, subscription disposal, and factory recovery");

static void CacheAndScopes()
{
    var creations = 0;
    var shared = new Provider<object>(_ => { creations++; return new object(); });
    var number = new Provider<int>(_ => 3);
    var doubled = new Provider<int>(reference => reference.Watch(number) * 2, [number]);
    var total = new Provider<int>(reference => reference.Watch(doubled) + 1, [doubled]);

    using var root = new ProviderContainer();
    using var child = new ProviderContainer(root, [number.OverrideWithValue(10)]);
    using var sibling = new ProviderContainer(root);

    Equal(0, creations);
    Equal(true, ReferenceEquals(root.Read(shared), child.Read(shared)));
    Equal(1, creations);
    Equal(7, root.Read(total));
    Equal(21, child.Read(total));
    Equal(7, sibling.Read(total));
}

static void NotifierUpdates()
{
    var start = 2;
    var seed = new Provider<int>(_ => start);
    var counter = new NotifierProvider<Counter, int>(() => new Counter(seed), [seed]);
    var left = new Provider<int>(reference => reference.Watch(counter) * 2);
    var right = new Provider<int>(reference => reference.Watch(counter) * 3);
    var sum = new Provider<int>(reference => reference.Watch(left) + reference.Watch(right));
    var untracked = new Provider<int>(reference => reference.Read(counter));

    using var container = new ProviderContainer();
    var notifier = container.Read(counter.Notifier);
    Equal(2, container.Read(untracked));
    var values = new List<int>();
    using var subscription = container.Listen(sum, values.Add, fireImmediately: true);
    notifier.Increment();
    Equal(3, container.Read(counter));
    Equal(2, container.Read(untracked));
    start = 7;
    container.Invalidate(seed);
    Equal(true, ReferenceEquals(notifier, container.Read(counter.Notifier)));
    Equal(7, container.Read(counter));
    Equal(true, values.SequenceEqual([10, 15, 35]));
}

static void ChangingDependencies()
{
    var flag = true;
    var chooseFirst = new Provider<bool>(_ => flag);
    var first = new NotifierProvider<Counter, int>(() => new Counter(new Provider<int>(_ => 1)));
    var second = new NotifierProvider<Counter, int>(() => new Counter(new Provider<int>(_ => 10)));
    var current = new Provider<int>(reference => reference.Watch(chooseFirst) ? reference.Watch(first) : reference.Watch(second));

    using var container = new ProviderContainer();
    var changes = new List<int>();
    using var subscription = container.Listen(current, changes.Add);
    flag = false;
    container.Invalidate(chooseFirst);
    container.Read(first.Notifier).Increment();
    container.Read(second.Notifier).Increment();
    Equal(true, changes.SequenceEqual([10, 11]));
}

static void ObservableLifetime()
{
    var source = new ChangeNotifierProvider<ObservableCounter>(_ => new ObservableCounter());
    var label = new Provider<string>(reference => $"{reference.Watch(source).Value}", [source]);
    using var root = new ProviderContainer();
    var inherited = new ProviderContainer(root);
    var updates = 0;
    _ = inherited.Listen(source, _ => updates++);

    using var external = new ObservableCounter();
    var child = new ProviderContainer(root, [source.OverrideWithValue(external)]);
    var labels = new List<string>();
    _ = child.Listen(label, labels.Add);
    var owned = root.Read(source);
    owned.Increment();
    external.Increment();
    inherited.Dispose();
    child.Dispose();
    owned.Increment();
    external.Increment();

    Equal(1, updates);
    Equal(true, labels.SequenceEqual(["1"]));
    Equal(0, external.Disposals);
    root.Dispose();
    Equal(1, owned.Disposals);
}

static void RecoverFromFactoryFailure()
{
    var fail = true;
    var disposals = 0;
    var value = new Provider<int>(reference =>
    {
        reference.OnDispose(() => disposals++);
        if (fail) throw new FormatException("Invalid provider input.");
        return 10;
    });

    using var container = new ProviderContainer();
    Throws<FormatException>(() => container.Read(value));
    Equal(1, disposals);
    fail = false;
    Equal(10, container.Read(value));
    Equal(10, container.Refresh(value));
    Equal(2, disposals);

    Provider<int> circular = null!;
    circular = new Provider<int>(reference => reference.Watch(circular));
    Throws<InvalidOperationException>(() => container.Read(circular));
    container.Dispose();
    Equal(3, disposals);
    Throws<ObjectDisposedException>(() => container.Read(value));
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void Throws<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return; }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

sealed class Counter(Provider<int> seed) : Notifier<int>
{
    public override int Build() => Ref.Watch(seed);
    public void Increment() => State++;
}

sealed class ObservableCounter : INotifyPropertyChanged, IDisposable
{
    public int Value { get; private set; }
    public int Disposals { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Increment()
    {
        Value++;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
    }

    public void Dispose() => Disposals++;
}
