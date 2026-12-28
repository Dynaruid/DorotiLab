// Written for Doroti.DartToCSharp.Tests.
import 'left/x.dart' as left;
import 'right/x.dart' as right;

class Box<T> {
  Box(this.items);
  Box.named(this.items);
  final List<T> items;

  Map<K, T> keyed<K>(K Function(T) key) => {key(items.first): items.first};
  R via<R>({required R Function(T) f}) => f(items.first);
  R convert<R>(Object value) => value as R;
  T asItem(Object value) => value as T;
}

extension Keys<T> on List<T> {
  Map<K, T> keyed<K>(K Function(T) key) => {key(first): first};
  R firstAs<R>() => first as R;
  T itemCast(Object value) => value as T;
  List<R> allAs<R>() => [for (final item in this) item as R];
  T get head => first;
  set head(T value) => this[0] = value;
}

String classKey() => Box<String>(['abc']).keyed<int>((s) => s.length)[3]!;
String extensionKey() => ['abcd'].keyed<int>((s) => s.length)[4]!;
String inferredKey() => ['xy'].keyed((s) => s.length)[2]!;
int namedCallback() => Box(['dog']).via<int>(f: (s) => s.length);
int inferredCallback() => Box(['four']).via(f: (s) => s.length);

bool isStringBox(Object box) => box is Box<String>;
bool inferredBox() => isStringBox(Box(['a']));
bool namedBox() => isStringBox(Box.named(['a']));
bool widerBox() => isStringBox(Box<Object>(['a']));

class Cell {
  int stored = 0;
  void setImplicit(int n) {
    amount = n;
  }
}

extension Writes on Cell {
  set amount(int n) {
    stored = n;
  }

  int get amount => stored;
  set only(int value) => stored = value * 2;
  void increment() {
    amount += 1;
  }
}

int calls = 0;
Cell touch(Cell cell) {
  calls++;
  return cell;
}

int writes() {
  final cell = Cell();
  cell.only = 3;
  final assigned = cell.amount = cell.stored + 1;
  touch(cell).amount += 3;
  final before = cell.amount++;
  cell.increment();
  return assigned + before + cell.amount + calls * 100;
}

int implicitWrite() {
  final cell = Cell();
  cell.setImplicit(11);
  return cell.amount;
}

String genericWrite() {
  final items = ['before'];
  items.head = 'after';
  return items.head;
}

int libraries() => left.read() * 10000 + right.read() * 100 + left.read();

num direct(Object value) => value as num;
num? nullable(Object? value) => value as num?;
R convert<R>(Object value) => value as R;
num genericNumber(Object value) => convert<num>(value);
num inferredNumber(Object value) => convert(value);
Result forwarded<Result>(Object value) => convert<Result>(value);
num forwardedNumber(Object value) => forwarded<num>(value);
num? nullableGeneric(Object? value) => acceptNull<num?>(value);
R acceptNull<R>(Object? value) => value as R;
num classNumber(Object value) => Box(['a']).convert<num>(value);
num boxNumber(Object value) => Box<num>([]).asItem(value);
num listNumber(Object value) => <num>[].itemCast(value);
num inferredFirst() => [1].firstAs();
num extensionNumber() => [1].firstAs<num>();
List<num> mixedNumbers() => <Object>[1, 2.5].allAs<num>();
int strictInt(Object value) => convert<int>(value);
double strictDouble(Object value) => convert<double>(value);
double forwardedDouble(Object value) => forwarded<double>(value);
