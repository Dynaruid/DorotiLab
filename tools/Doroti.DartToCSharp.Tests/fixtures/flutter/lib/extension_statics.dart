// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The static members of extensions,
// named in every way.

import 'extension_statics_defs.dart';
import 'extension_statics_defs.dart' as p;

class Pt {
  const Pt(this.x);
  final int x;
}

enum Level { low, high }

extension Meters on int {
  static const int perKilo = 1000;
  static const String unit = 'm';
  static const Pt origin = Pt(7);
  static const Level top = Level.high;
  static const int twoKilos = perKilo * 2;
  static int count = 0;
  // Each of these two names one that stands after it.
  static final int sum = perKilo + after;
  static final int after = seen.length + 2;
  static final List<int> seen = <int>[1, 2];
  static int? maybe;
  static int _hidden = 5;

  static int get doubled => count * 2;
  static set doubled(int value) {
    count = value ~/ 2;
  }

  static int get hidden {
    return _hidden;
  }

  static int fromKilo(int kilo) => kilo * perKilo;
  static int next() {
    count++;
    return count;
  }

  static int _secret(int x) => x + _hidden;
  static int open(int x) => _secret(x) + Meters._secret(1);
  static T pick<T>(bool first, T a, T b) => first ? a : b;
  static int withDefault({Pt p = const Pt(2), int k = perKilo}) => p.x + k;
  static int positional([int k = Meters.perKilo]) => k;
  static int ofStatics() => doubled + Meters.doubled + seen.length + Meters.seen[0];

  int toKilo() => this ~/ perKilo;
  int plusNext() => this + next();
  int qualified() => this + Meters.perKilo + Meters.fromKilo(1);
  int stored() {
    count = this;
    Meters.count += 1;
    doubled = doubled + 2;
    return count;
  }

  int instanceDefault({int k = perKilo, Pt p = origin}) => this + k + p.x;
  int inClosure() => [1, 2].map((item) => item * perKilo + fromKilo(this)).toList()[1];
}

extension on String {
  static const int width = 3;
  static int wide(String text) => text.length * width;
  int widened() => wide(this) + width;
}

extension _Private on double {
  static const double half = 0.5;
  static double halve(double x) => x * half;
  double halved() => halve(this);
}

extension LevelStatics on Level {
  static const Level start = Level.low;
  static Level flip(Level level) => level == Level.low ? Level.high : Level.low;
  Level flipped() => flip(this);
  bool isStart() => this == start;
}

// Constants.
int constRead() => Meters.perKilo;
String constText() => '${Meters.unit}${Meters.perKilo}';
int constObject() => Meters.origin.x;
int constEnum() => Meters.top.index;
int constOfConst() => Meters.twoKilos;
int constInList() => const <int>[Meters.perKilo, Meters.twoKilos][1];
int constInDefault({int k = Meters.perKilo, Pt p = Meters.origin}) => k + p.x;
int constInSwitch(int x) {
  switch (x) {
    case Meters.perKilo:
      return 1;
    default:
      return 0;
  }
}

int constInSwitchExpression(int x) => switch (x) {
  Meters.perKilo => 1,
  _ => 0,
};

// Fields.
int fieldAssigned() {
  Meters.count = 4;
  Meters.count++;
  Meters.count += 2;
  final seen = Meters.count;
  Meters.count = 0;
  return seen;
}

int fieldList() {
  Meters.seen.add(3);
  final length = Meters.seen.length;
  Meters.seen.removeLast();
  return length;
}

int fieldOfLaterField() => Meters.sum;
int fieldNullable() {
  final before = Meters.maybe ?? -1;
  Meters.maybe = 6;
  final after = Meters.maybe!;
  Meters.maybe = null;
  return before + after;
}

int fieldPrivate() => Meters.hidden + Meters._hidden;

// Getters and setters.
int getterRead() {
  Meters.count = 3;
  final seen = Meters.doubled;
  Meters.count = 0;
  return seen;
}

int setterWritten() {
  Meters.doubled = 10;
  Meters.doubled += 4;
  final seen = Meters.count;
  Meters.count = 0;
  return seen;
}

// Methods.
int methodCall() => Meters.fromKilo(3);
int methodBlock() {
  Meters.count = 0;
  final seen = Meters.next() + Meters.next();
  Meters.count = 0;
  return seen;
}

int methodPrivate() => Meters.open(2) + Meters._secret(3);
String methodGeneric() => Meters.pick<String>(true, 'a', 'b') + Meters.pick(false, 'c', 'd');
int methodDefaults() =>
    Meters.withDefault() +
    Meters.withDefault(p: const Pt(1), k: 1) +
    Meters.positional() +
    Meters.positional(5);
int methodOfStatics() => Meters.ofStatics();
int methodTearOff() {
  final int Function(int) convert = Meters.fromKilo;
  return convert(2) + [1, 2].map(Meters.fromKilo).toList()[1];
}

// Instance members that name static ones.
int instanceCalls() => 5000.toKilo() + 2.qualified() + 3.instanceDefault() + 1.inClosure();
int instanceNext() {
  Meters.count = 0;
  final seen = 10.plusNext();
  Meters.count = 0;
  return seen;
}

int instanceStored() {
  final seen = 8.stored();
  Meters.count = 0;
  return seen;
}

// Other extensions.
int unnamed() => 'ab'.widened();
double private() => 3.0.halved() + _Private.halve(2) + _Private.half;
int onEnum() =>
    LevelStatics.start.index +
    LevelStatics.flip(Level.low).index +
    Level.high.flipped().index +
    (Level.low.isStart() ? 10 : 0);

// An extension of another library, with and without a prefix.
int imported() => Feet.perYard + Feet.toYards(9) + 6.yards();
String importedSameName() => Feet.unit + Meters.unit + p.Feet.unit;
int importedAssigned() {
  Feet.total = 3;
  Feet.total++;
  Feet.half = 5;
  final seen = Feet.total + Feet.half;
  Feet.total = 0;
  return seen;
}

int prefixed() => p.Feet.perYard + p.Feet.toYards(9);
int prefixedAssigned() {
  p.Feet.total = 6;
  p.Feet.total += 2;
  p.Feet.half = 7;
  final seen = p.Feet.total + p.Feet.half;
  p.Feet.total = 0;
  return seen;
}

int prefixedTearOff() => [3, 6].map(p.Feet.toYards).toList()[1];

// A class that names them.
class Uses {
  Uses({this.k = Meters.perKilo});
  final int k;
  final int field = Meters.twoKilos;
  static const int fixed = Meters.perKilo;
  static final int made = Meters.fromKilo(2);
  int read() => k + field + fixed + made + Meters.unit.length;
}

int inClass() => Uses().read();
