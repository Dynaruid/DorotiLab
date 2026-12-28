# Interaction regressions

Run from the repository root:

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests/Doroti.Interaction.Tests.csproj -c Release -m:4 -nr:false
```

Arguments after `--` select the cases whose name contains one of them, and print
the full error of a failure. The groups `popup menu:`, `actions:`, `callbacks:`,
`constructors:`, `widgets:`, `divisions:`, `elements:`, `arguments:`, `themes:`,
`painting:`, `tweens:` and `ranges:` do not depend on each other and can run at the
same time from one build. The exit code is 1 when a case fails.

Run both Release and Debug. Debug adds the framework assertions, and the cases
marked "(Debug only)" check nothing in Release.

`App` runs an application in an 800 by 600 view without a window. It uses the
production bootstrap, text layout, frame pipeline and Skia renderer, and sends
pointer and key input through the view. Frames advance a virtual 60 Hz clock,
while timers and futures run in real time. Reach framework state only through
`App.Run` or `App.State`, which enter the scopes of the view. `App.Run` works like
an event of the host: microtasks wait until it is over.

The host gives every press the same pointer number, as a browser and Android do
for the mouse and the first finger. `App.Input` is an on-screen keyboard that can
press its action key, `Host.Reply` answers platform messages, and an app can be
given another operating system.

The cases cover:

- popup menus with and without an initial value, and how a dismissed menu
  differs from the choice of the value 0;
- actions and callbacks that used to end in an exception, such as dismissing a
  drawer and extending a selection with the keyboard;
- constructors whose body was missing, each checked by what it should have set up,
  and named constructors and factories that ran another constructor or lost defaults;
- widgets that need several of these to work together: nested scroll views,
  selection, reordering, draggable sheets, heroes and gesture recognizers;
- durations, colors and sizes that an integer division cut off;
- colors, corners, speeds and buttons that came from another file or a base class
  with the same name;
- lists, sets and maps that lost their spread, `for`, `if` and null-aware
  elements;
- arguments that Dart leaves out or sets to null, which must neither throw nor
  become the default of a C# value type;
- theme extensions and adaptations of an application;
- colors, shadows, paths and shapes of `Doroti.Ui`, compared with the values
  `dart:ui` gives and, for paths, with pixels;
- the background, shadow, line and foreground paint of a text in an application, by
  the pixels of `App.Paint`: a change of one of them alone, text being composed, and
  the marks on text without a `Material`;
- closing an application while a text field has the focus: what a disposed state
  schedules runs after the whole tree is unmounted;
- tweens without a begin or with a null end;
- ranges of a list, whose second number is an end in Dart and a length in .NET.

A case also fails when the framework reports an error that the case did not
expect, even if every step passed. Errors raised in a later turn of a future
count as well.

This does not establish appearance on a real surface, native menus, or input
latency.
