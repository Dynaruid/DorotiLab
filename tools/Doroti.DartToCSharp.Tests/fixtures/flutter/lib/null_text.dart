// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Dart writes null as the text `null`,
// C# as an empty text. Methods whose name starts with `plain` hold no value that can be null.

import 'dart:async';

enum Level { low, high }

typedef Maybe = String?;

String? topLabel;

class Named {
  Named(this.label, [this.next]);
  final String? label;
  final Named? next;
  static int? limit;

  String? get upper => label?.toUpperCase();
  String own() => '$label ${this.label} $upper $limit';

  @override
  String toString() => 'Named($label)';
}

class Holder<T> {
  Holder(this.value);
  final T value;
  T? other;

  String text() => 'a$value $other!';
  String called() => value.toString();
  String calledOther() => other.toString();
}

class Kept<T extends Object, N extends Object?> {
  Kept(this.value, this.number);
  final T value;
  final N number;

  String plainText() => 'a$value!';
  String plainCalled() => value.toString();
  String numberText() => 'a$number!${number.toString()}';
}

// Texts with a value in them.
String ofString(String? v) => 'a$v!';
String ofInt(int? v) => 'a$v!';
String ofDouble(double? v) => 'a$v!';
String ofBool(bool? v) => 'a$v!';
String ofEnum(Level? v) => 'a$v!';
String ofObject(Object? v) => 'a$v!';
String ofDynamic(dynamic v) => 'a$v!';
String ofGeneric<T>(T v) => 'a$v!';
String ofNullableGeneric<T extends Object>(T? v) => 'a$v!';
String ofList(List<int>? v) => 'a$v!';
String ofDuration(Duration? v) => 'a$v!';
String ofAlias(Maybe v) => 'a$v!';
String ofFutureOr(FutureOr<String?> v) => 'a$v!';
String ofMember(Named v) => 'a${v.label}!';
String ofChain(Named? v) => 'a${v?.next?.label}!';
String ofLookup(Map<String, int> m, String k) => 'a${m[k]}!';
String ofCall(String? Function() f) => 'a${f()}!';
String ofLiteral() => 'a${null}!';
String ofConditional(String? v, bool c) => 'a${c ? v : null}!';
String ofCast(Object? v) => 'a${v as String?}!';
String ofBoth(String? v, String? w) => 'a${v ?? w}!';
String ofNested(String? v) => 'a${'b$v'}!';
String ofSwitch(int v) => 'a${switch (v) { 1 => 'one', _ => null }}!';
String ofTop() => 'a$topLabel!';
String ofAdjacent(String? v) => 'a$v' 'b$v';
String ofBraces(String? v) => '{$v}';
String ofLines(String? v, int? w) => '''
$v:
"$w"''';
String ofAssignment(String? v) {
  String? kept;
  final text = 'a${kept = v}!';
  return '$text$kept';
}

Future<String> ofAwait(Future<int?> v) async => 'a${await v}!';
String ofClosure(List<String?> v) => v.map((e) => '<$e>').toList()[0];

// toString().
String calledObject(Object? v) => v.toString();
String calledInt(int? v) => v.toString();
String calledString(String? v) => v.toString();
String calledDynamic(dynamic v) => v.toString();
String calledGeneric<T>(T v) => v.toString();
String calledMember(Named v) => v.next.toString();
int calledLength(int? v) => v.toString().length;
String? calledAware(int? v) => v?.toString();
String calledAwareText(int? v) => 'a${v?.toString()}!';

// StringBuffer.
String buffered(Object? v) {
  final b = StringBuffer('<');
  b.write(v);
  b.write('-');
  b.writeln(v);
  b.writeln();
  b.write(1);
  b.writeln('x');
  return b.toString();
}

// join.
String joinedStrings(List<String?> v) => v.join(',');
String joinedInts(Iterable<int?> v) => v.join(', ');
String joinedDynamic(List<dynamic> v) => v.join('-');
String joinedGeneric<T>(List<T> v) => v.join('-');
String joinedMapped(List<Named> v) => v.map((e) => e.label).join('|');

// Values that cannot be null are written as they are.
String plainString(String v) => 'a$v!';
String plainInt(int v) => 'a$v!';
String plainPromoted(String? v) => v == null ? 'none' : 'a$v!';
String plainPromotedGeneric<T>(T v) => v == null ? 'none' : 'a$v!';
String plainCoalesced(String? v) => 'a${v ?? 'x'}!';
String plainAsserted(String? v) => 'a${v!}!';
String plainCalled(Object v) => v.toString();
bool plainFunction(FutureOr<int?> Function() v) => v.toString().isEmpty;
String plainCalledPromoted(int? v) => v == null ? 'none' : v.toString();
String plainJoined(List<String> v) => v.join(',');
String plainJoinedInts(List<int> v) => v.join(',');
