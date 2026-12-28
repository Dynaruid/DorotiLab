// Written for Doroti.DartToCSharp.Tests; not a Flutter source. A C# enum has no fields and no
// static members, so both live in classes next to it. EnumFieldsChecks.cs states the answers Dart
// gives.

class Style {
  const Style(this.size, {this.bold = false});
  final int size;
  final bool bold;
}

enum Size {
  small(1),
  large(2, extra: 5),
  huge.named(3, 'h');

  const Size(this.factor, {this.extra = limit}) : label = null, twice = factor * 2;
  const Size.named(this.factor, this.label) : extra = 0, twice = 7;

  final int factor;
  final int extra;
  final String? label;
  final int twice;
  final int fixed = 9;

  static const int limit = 4;
  static const Size normal = small;
  static const Style style = Style(3, bold: true);
  static final Map<int, Size> byFactor = <int, Size>{small.factor: small, large.factor: large};
  static int counter = 0;

  static Size? find(int factor) => byFactor[factor];
  static int next() {
    counter++;
    return counter;
  }

  static int sum(Size a, Size b) => a.factor + b.factor;
  static Size get biggest => huge;
  static int get count {
    return values.length;
  }

  factory Size.of(int x) {
    return x > limit ? huge : small;
  }

  int scaled(int x) => x * factor + limit;
  int thisFactor() => this.factor + Size.limit;
  int other(Size size) => size.factor + factor;
  int get total => factor + extra;
  int useStatics() => sum(this, normal) + count;
  String text() => '${label ?? 'none'} $factor';
}

mixin Named {
  String get tag;
}

enum Mode with Named {
  on._('1', <int>[1, 2]),
  off._('0', <int>[]),
  auto.from(on);

  const Mode._(this.tag, this.steps) : value = 1;
  const Mode.from(Mode other, {this.value = big})
    : assert(value > 0),
      tag = other == on ? 'auto' : 'none',
      steps = const <int>[7];

  @override
  final String tag;
  final List<int> steps;

  // The C# method for `this` calls its parameter `value`.
  final int value;

  // Each of these names one that stands after it.
  static const List<Mode> all = <Mode>[first, off];
  static const Mode first = alias;
  static const Mode alias = on;
  static final int sum = stepCount + big;
  static final int stepCount = on.steps.length;

  static const int big = 40;
  static const int minus = -1;
  static const double ratio = 0.5;
  static const Mode? none = null;
  static Mode current = Mode.off;
  static int _hits = 0;

  static int get hits => _hits;
  static set hits(int value) {
    _hits = value;
  }

  // A local variable with the name of a static field.
  static int reset() {
    int big = 3;
    big = 4;
    _hits = big;
    current = off;
    return big;
  }

  static List<Mode> pick(bool Function(Mode) test) => values.where(test).toList();

  int stepsPlus(int value) => steps.length + value + this.value;
  int arrowDefaults({int by = big, int back = minus, Mode to = first}) => by + back + to.value;
  int blockDefaults({int back = Mode.minus, List<int> more = const <int>[5]}) {
    final int sum = back + more.length;
    return sum + value;
  }

  String describe() => switch (this) {
    first => 'first $tag',
    Mode.off => 'off ${steps.length}',
    auto => 'auto $value',
  };
}

// The field is read first through a value, and creating the value needs a constant.
enum Themed {
  plain(base),
  strong(Style(8, bold: true));

  const Themed(this.style);
  final Style style;
  static final int sizes = plain.style.size + strong.style.size;
  static const Style base = Style(3);
}

abstract class Weighted<T> {
  T get weight;
  T plus(T other);
}

enum Level implements Weighted<int> {
  low(1),
  high(3);

  const Level(this.weight);

  @override
  final int weight;

  @override
  int plus(int other) => weight + other;

  static Level max(Level a, Level b) => a.weight >= b.weight ? a : b;
}

// Only static members.
enum Plain {
  a,
  b;

  static const Plain main = b;
  static int calls = 0;
  static Plain flip(Plain value) {
    calls += 1;
    Plain.calls++;
    return value == a ? b : a;
  }
}

enum Op {
  add(_add),
  sub(_sub);

  const Op(this.run);
  final int Function(int, int) run;
  static int _add(int a, int b) => a + b;
  static int _sub(int a, int b) => a - b;
}

enum Redirect {
  x(2),
  y.twice(3);

  const Redirect(this.n);
  const Redirect.twice(int n) : this(n * 2);
  factory Redirect.first() => x;
  factory Redirect.byN(int n) => values.firstWhere((Redirect r) => r.n == n, orElse: () => x);
  final int n;
}

enum _Hidden {
  one(points: 1.5),
  two(points: _top);

  const _Hidden({required this.points});
  factory _Hidden.above(double limit) => limit > one.points ? two : one;
  final double points;
  static const double _top = 2.5;
}

double hiddenAbove(double limit) => _Hidden.above(limit).points;

int read(Size size) => size.factor + Size.limit;
int? readNull(Size? size) => size?.factor;
int readPromoted(Size? size) {
  if (size != null) {
    return size.factor;
  }
  return -1;
}

int assigned() {
  Size.counter = 5;
  Size.counter += 2;
  Size.counter++;
  return Size.next();
}

List<int> factors() => Size.values.map((Size s) => s.factor).toList();
int withDefaults({int x = Size.limit, Size s = Size.normal}) => x + s.factor;
int withMinus({int x = Mode.minus}) => x;
String named(Size s) {
  switch (s) {
    case Size.normal:
      return 'normal';
    case Size.large:
    case Size.huge:
      return 'big';
  }
}

String numbered(int x) => switch (x) {
  Mode.big => 'big',
  Mode.minus => 'minus',
  _ => 'other',
};

int Function(Size, Size) staticTearOff() => Size.sum;
Redirect Function(int) factoryTearOff() => Redirect.byN;
int run(Op op) => op.run(5, 3);
int runLater(Op op) {
  final int Function(int, int) f = op.run;
  return f(6, 2);
}

Mode change(Mode? next) {
  Mode.hits = 3;
  Mode.current = next ?? Mode.first;
  return Mode.current;
}

const Mode top = Mode.alias;
Map<Mode, int> asKeys() => <Mode, int>{Mode.first: 1, Mode.off: Mode.big};
bool sameStyle() => identical(Themed.plain.style, Themed.base);
