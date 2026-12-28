// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Every way to use a name of another
// library after an import prefix.

import 'dart:async' as async;

import 'prefixed_names_defs.dart' as p;

const int topCount = 100;

// Static members of types.
int staticField() => p.Foo.bar.n;
int staticAssigned() {
  p.Foo.counter = 4;
  p.Foo.counter++;
  p.Foo.counter += 2;
  return p.Foo.counter;
}

int staticCall() => p.Foo.twice(4);
int staticGetter() => p.Foo.level;
int staticOfOthers() => p.Mixed.mixedStatic + p.Shape.sides;
int staticOfGeneric() => p.Box.made + p.Box.find(1);
int staticTearOff() => [1, 2].map(p.Foo.twice).toList()[1];

// Top-level names.
int topVariable() => p.topCount + topCount;
int topAssigned() {
  p.topCount = 5;
  final seen = p.topCount;
  p.topCount = 1;
  return seen;
}

int topCall() => p.topAdd(2);
int topCallNamed() => p.topMore(3, by: 4);
String topCallGeneric() => p.topSame<String>('s') + p.topSame('t');
int topTearOff() {
  final p.Counter counter = p.topAdd;
  return counter(1) + [1, 2].map(p.topAdd).toList()[1];
}

int topConstant() => p.kDelay.inSeconds;
int topRenamed() => p.add(1);

// The members have the names of what they use.
class SameNames {
  int topAdd(int a, [int more = 100]) => p.topAdd(a) + more;
  int topMore() => p.topMore(3, by: 2);
  int get topCount => p.topCount + 1;
  static int twice(int x) => p.Foo.twice(x) + 1;
}

int topSameNames() =>
    SameNames().topAdd(1) + SameNames().topMore() + SameNames().topCount + SameNames.twice(2);

// Enums.
p.Plainest enumValue() => p.Plainest.big;
int enumIndex() => p.Plainest.big.index;
String enumName() => p.Plainest.big.name;
int enumValues() => p.Plainest.values.length;
int enumValuesLast() => p.Plainest.values[1].index;
int enumLoop() {
  var sum = 0;
  for (final v in p.Plainest.values) {
    sum += v.index + 1;
  }
  return sum;
}

int enumCase(p.Plainest v) {
  switch (v) {
    case p.Plainest.small:
      return 1;
    case p.Plainest.big:
      return 2;
  }
}

int enumSwitch(p.Plainest v) => switch (v) { p.Plainest.small => 1, p.Plainest.big => 2 };
bool enumEquals(p.Plainest v) => v == p.Plainest.small;
int enumFields() => p.Rich.one.weight + p.Rich.normal.weight;

// Defaults.
int defaultEnum({p.Plainest v = p.Plainest.big}) => v.index;
int defaultEnumStatic({p.Rich v = p.Rich.normal}) => v.index;
int defaultStatic({p.Foo foo = p.Foo.bar}) => foo.n;
int defaultCreated({p.Foo foo = const p.Foo(12)}) => foo.n;
int defaultCreatedNamed({p.Foo foo = const p.Foo.named(13)}) => foo.n;
int defaultTop({Duration d = p.kDelay}) {
  return d.inSeconds;
}

int defaultList({List<p.Foo> foos = const <p.Foo>[p.Foo.bar, p.Foo(4)]}) => foos[0].n + foos[1].n;
int defaultFunction({p.Counter counter = p.topAdd}) => counter(6);
String defaultText({String text = 'p.kDelay', p.Foo foo = const p.Foo(1)}) => '$text${foo.n}';
int defaultHidden({p.Foo foo = p.Foo.bar}) {
  // The name of the prefix stands for something else here.
  final p = foo.n;
  return p + 1;
}

class Defaults {
  const Defaults({this.foo = const p.Foo(14), this.delay = p.kDelay});
  final p.Foo foo;
  final Duration delay;
  int method({p.Foo other = p.Foo.bar}) => foo.n + delay.inSeconds + other.n;
}

int defaultMembers() => const Defaults().method();

class Held extends p.Holder {
  const Held({super.foo, super.delay});
}

class HeldMore extends Held {
  HeldMore({super.foo});
}

int defaultInherited() => const Held().sum;
int defaultInheritedTwice() => HeldMore().sum;
int defaultGiven() => const Held(foo: p.Foo(1), delay: Duration(seconds: 1)).sum;

// Types as values.
bool typeEquals(Object o) => o.runtimeType == p.Foo;
Type typeValue() => p.Foo;
bool typeOfEnum(Object o) => o.runtimeType == p.Plainest;

// These were right before.
int created() => p.Foo().n + const p.Foo(8).n + p.Foo.named(5).n + const p.Foo.named(5).n;
int createdFactory() => p.Foo.made(5).n;
int createdGeneric() => p.Box<int>(5).value + p.Box<int>.pair(5).value;
int createdTearOff() =>
    [1, 2].map(p.Foo.new).toList()[1].n + [1, 2].map(p.Foo.named).toList()[0].n;
bool typeTest(Object o) => o is p.Foo;
int typeCast(Object o) => (o as p.Foo).n;
List<p.Foo> typeArgument() => <p.Foo>[p.Foo.bar];
int typePattern(Object o) => switch (o) { p.Foo(:final n) => n, _ => 0 };

class Sub extends p.Foo {
  const Sub() : super(21);
}

int inherited() => const Sub().n;
bool sdkPrefix() {
  final timer = async.Timer(Duration.zero, () {});
  timer.cancel();
  return timer.isActive;
}
