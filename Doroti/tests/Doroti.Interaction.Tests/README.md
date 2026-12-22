# Interaction regressions

Run from the repository root:

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests/Doroti.Interaction.Tests.csproj -c Release -m:4 -nr:false
```

Arguments after `--` select the cases whose name contains one of them, and print
the full error of a failure. The groups `popup menu:`, `actions:`, `callbacks:`,
`constructors:`, `widgets:` and `divisions:` do not depend on each other and can
run at the same time from one build. The exit code is 1 when a case fails.

Run both Release and Debug. Debug adds the framework assertions, and the cases
marked "(Debug only)" check nothing in Release.

`App` runs an application in an 800 by 600 view without a window. It uses the
production bootstrap, text layout, frame pipeline and Skia renderer, and sends
pointer and key input through the view. Frames advance a virtual 60 Hz clock,
while timers and futures run in real time. Reach framework state only through
`App.Run` or `App.State`, which enter the scopes of the view.

The cases cover:

- popup menus with and without an initial value, and how a dismissed menu
  differs from the choice of the value 0;
- actions and callbacks that used to end in an exception, such as dismissing a
  drawer and extending a selection with the keyboard;
- constructors whose body was missing, each checked by what it should have set up;
- widgets that need several of these to work together: nested scroll views,
  selection, reordering, draggable sheets, heroes and gesture recognizers;
- durations that an integer division shortened.

A case also fails when the framework reports an error that the case did not
expect, even if every step passed. Errors raised in a later turn of a future
count as well.

This does not establish appearance on a real surface, native menus, or input
latency.
