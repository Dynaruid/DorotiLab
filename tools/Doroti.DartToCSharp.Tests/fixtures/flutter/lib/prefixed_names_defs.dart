// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The names that prefixed_names.dart
// reads through an import prefix.

import 'prefixed_names_defs.dart' as self;

int topCount = 1;
const Duration kDelay = Duration(seconds: 2);
int topAdd(int a) => a + 1;
int topMore(int a, {int by = 1}) => a * by;
int add(int a) => a + 20;
T topSame<T>(T value) => value;
typedef Counter = int Function(int);

enum Plainest { small, big }

enum Rich {
  one(1),
  two(2);

  const Rich(this.weight);
  final int weight;
  static const Rich normal = two;
}

class Foo {
  const Foo([this.n = 7]);
  const Foo.named(this.n);
  factory Foo.made(int n) => Foo(n * 10);
  final int n;
  static const Foo bar = Foo(3);
  static int counter = 0;
  static int twice(int x) => x * 2;
  static int get level => 5;
}

class Box<T> {
  Box(this.value);
  Box.pair(this.value);
  final T value;
  static int made = 9;
  static int find(int x) => x + made;
}

mixin Mixed {
  static int mixedStatic = 4;
}

abstract class Shape {
  static const int sides = 6;
}

// The defaults here use a prefix that prefixed_names.dart does not have.
class Holder {
  const Holder({this.foo = const self.Foo(5), this.delay = self.kDelay});
  final Foo foo;
  final Duration delay;
  int get sum => foo.n + delay.inSeconds;
}
