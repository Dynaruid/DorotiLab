// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Extensions without a name, type
// parameters in extensions, and members of the extended type that are read without `this`.

// Several extensions without a name in one library.
extension on int {
  static int _calls = 0;
  int twice() => this * 2;
  int counted() {
    _calls++;
    return _calls;
  }
}

extension on String {
  int size() => length;
  String get shout => toUpperCase();
  String padded(int width) => padLeft(width, '.');
}

extension on List<int> {
  int total() => fold(0, (a, b) => a + b);
  int get last2 => length < 2 ? 0 : this[length - 2];
}

// The members of the extended type.
class Point {
  Point(this.x, this.y);
  int x;
  int y;
  int sum() => x + y;
  static int origin = 0;
}

class Point3 extends Point {
  Point3(super.x, super.y, this.z);
  int z;
}

extension PointMoves on Point {
  int get both => x + y;
  int scaled(int k) => sum() * k;
  void shift(int d) {
    x += d;
    y = y + d;
  }

  int viaClosure() => [1, 2].map((k) => x * k).reduce((a, b) => a + b);
  int shadowed(int x) => x + y;
  int withStatic() => Point.origin + x;
  Point get self => this;
}

extension on Point3 {
  int get all => x + y + z + sum() + both;
}

// Type parameters of the members.
extension Picks on int {
  T pick<T>(T a, T b) => this > 0 ? a : b;
  List<T> repeat<T extends Object>(T item) => List<T>.filled(this, item);
  static T same<T>(T a) => a;
}

// Type parameters of the extension.
extension Firsts<T> on List<T> {
  T firstOr(T other) => isEmpty ? other : first;
  Map<K, T> keyedBy<K>(K key) => {key: first};
  List<T> get twiceOver => [...this, ...this];
}

extension Pairs<K, V extends Object> on Map<K, V> {
  int countOf(K a, K b) => (containsKey(a) ? 1 : 0) + (containsKey(b) ? 1 : 0);
  V valueOr(K key, V other) => containsKey(key) ? this[key]! : other;
}

enum Level {
  low,
  high;

  T choose<T>(T a, T b) => this == Level.low ? a : b;

  // What an extension gives the enum, without this.
  int marked() => mark<String>('x').length + bonus + plus(1);
}

extension Marks on Level {
  List<R> mark<R>(R value) => <R>[value, value];
  int get bonus => index + 5;
  int plus(int d) => index + d;
}

// Type arguments that a call gives to a member of an extension that has type parameters itself.
extension Casts<T> on List<T> {
  R firstAs<R>(R other) => isEmpty ? other : this[0] as R;
  List<R> allAs<R>() => [for (final item in this) item as R];
  int count<R>() => whereType<R>().length;
  int inside() => count<int>() + allAs<Object>().length;
}

extension KeyCasts<K, V> on Map<K, V> {
  List<R> keysAs<R>() => [for (final key in keys) key as R];
}

class Base<A> {
  Base(this.item);
  final A item;
}

class Bag<E> extends Base<E> {
  Bag(super.item, this.size);
  final int size;

  // What an extension gives the class, without this.
  int ofThis() => kinds<E>() + kinds<String>() + (wide ? 10 : 0) + plain() + other(this);
  int other(Bag<E> bag) => bag.kinds<E>() + (bag.wide ? 1 : 0) + bag.plain() + bag.size;
}

extension Kinds<T> on Base<T> {
  int kinds<R>() => item is R ? 1 : 0;
  bool get wide => item is String;
  int plain() => 3;
}

int unnamed() => 2.twice() + 'ab'.size() + [1, 2, 3].total() + [4, 5, 6].last2;
int unnamedStatic() => 1.counted() + 1.counted();
String unnamedText() => 'ab'.shout + 'c'.padded(3);
int extended() {
  final point = Point(1, 2);
  point.shift(3);
  return point.both + point.scaled(2) + point.self.x + point.viaClosure() + point.shadowed(10);
}

int extendedChild() => Point3(1, 2, 3).all + Point3(1, 2, 3).withStatic();
int memberGenerics() {
  final int inferred = 0.pick(5, 6);
  return 1.pick<int>(3, 4) +
      inferred +
      2.repeat('a').length +
      Picks.same<int>(7) +
      1.pick('x', 'yy').length;
}

int extensionGenerics() =>
    <int>[].firstOr(8) + [9].firstOr(0) + ['a', 'bb'].keyedBy(2)[2]!.length + [1].twiceOver.length;
int pairs() =>
    {'a': 1, 'b': 2}.countOf('a', 'c') + {'a': 1}.valueOr('a', 5) + {'a': 1}.valueOr('b', 5);
int enumGenerics() => Level.low.choose(1, 2) + Level.high.choose<int>(3, 4);
int enumExtension() => Level.high.marked() + Level.low.marked();
String explicitFirst() => '${[1, 2].firstAs<Object>('z')}${<int>[].firstAs<Object>('z')}';
int explicitList() =>
    <Object>[1, 'a', 2].count<int>() +
    <Object>[1, 2].allAs<int>().length +
    <Object>[1, 'a'].inside();
int explicitMap() => {'a': 1}.keysAs<Object>().length;
int explicitNullable(List<Object>? list) => list?.count<String>() ?? -1;
int explicitBound<L extends List<Object>>(L list) => list.count<int>();
int explicitSubtype() =>
    Bag<Object>('a', 1).kinds<String>() + Bag<int>(1, 2).ofThis() + Bag<String>('s', 4).ofThis();
