// Runs every case, or those whose name contains the argument. Each case is independent, so one
// failure does not hide another.
(string Name, Action Run)[] cases = [.. PopupMenuCases.All, .. ActionCases.All, .. ConstructorCases.All, .. WidgetCases.All,
    .. DivisionCases.All, .. ElementCases.All, .. ArgumentCases.All,
    .. ThemeCases.All, .. PaintingCases.All, .. TweenCases.All, .. RangeCases.All];
var selected = cases.Where(item => args.Length == 0 || args.Any(arg => item.Name.Contains(arg, StringComparison.OrdinalIgnoreCase))).ToArray();
if (selected.Length == 0) throw new ArgumentException("No case has that name.");
var failed = 0;
foreach (var (name, run) in selected)
{
    try
    {
        App.ForgetErrors();
        run();
        App.CheckNoErrors("no step failed, but the framework reported an error");
        Console.WriteLine($"PASS: {name}");
    }
    catch (Exception error)
    {
        failed++;
        Console.WriteLine($"FAIL: {name}: {error.GetType().Name}: {error.Message}");
        if (args.Length != 0) Console.WriteLine(error);
    }
}
Console.WriteLine($"{selected.Length - failed} of {selected.Length} cases passed");
return failed == 0 ? 0 : 1;

internal static class Check
{
    internal static void That(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Equal<T>(T expected, T actual, string message) =>
        That(EqualityComparer<T>.Default.Equals(expected, actual), $"{message}: expected {expected}, got {actual}");

    internal static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string message) =>
        That(expected.SequenceEqual(actual), $"{message}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]");

    internal static void Near(double expected, double actual, string message, double tolerance = 0.5) =>
        That(Math.Abs(expected - actual) <= tolerance, $"{message}: expected {expected}, got {actual}");
}
