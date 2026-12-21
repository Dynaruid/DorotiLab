// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Program.cs states the C# form
// expected for each method of EqualityProbe.
import 'dart:ui';

enum Shade { light, dark }

enum Level {
  low(1),
  high(2);

  const Level(this.weight);
  final int weight;
}

const int kFirst = 1;
const int kSecond = 2;

class Item {
  const Item(this.id);
  final int id;
  @override
  bool operator ==(Object other) => other is Item && other.id == id;
  @override
  int get hashCode => id;
}

class EqualityProbe {
  bool enums(Shade a, Shade b) => a == b;
  bool nullableEnums(Shade? a, Shade? b) => a != b;
  bool enhancedEnums(Level a, Level? b) => a == b;
  bool enumConstant(Shade a) => a == Shade.dark;
  bool uiEnums(Clip a, Clip? b) => a == b;
  bool uiEnumConstant(Clip a) => a != Clip.none;
  bool ints(int a, int? b) => a == b;
  bool doubles(double a, double? b) => a == b;
  bool mixedNumbers(int a, double b) => a == b;
  bool strings(String a, String? b) => a == b;
  bool offsets(Offset a, Offset? b) => a == b;
  bool rects(Rect? a, Rect? b) => a != b;
  bool weights(FontWeight? a, FontWeight? b) => a == b;
  bool durations(Duration a, Duration? b) => a == b;
  bool dates(DateTime a, DateTime? b) => a == b;
  bool cascade(Shade a, Shade b, bool c) => (a == b) == c;

  bool generics<T>(T a, T b) => a == b;
  bool nullableGenerics<T>(T? a, T? b) => a == b;

  bool sizes(Size a, Size? b) => a == b;
  bool colors(Color a, Color? b) => a == b;
  bool items(Item a, Item? b) => a == b;
  bool objects(Object a, Object? b) => a == b;
  bool objectAndEnum(Object? a, Shade b) => a == b;
  bool records((int, int) a, (int, int) b) => a == b;
  bool lists(List<int> a, List<int> b) => a == b;
  bool unrelated(Offset? a, Size? b) => a != b;

  String button(int value) {
    switch (value) {
      case kFirst:
        return 'first';
      case kSecond:
        return 'second';
      default:
        return 'other';
    }
  }

  String eitherButton(int? value) => switch (value) {
        kFirst || kSecond => 'known',
        null => 'null',
        _ => 'other',
      };

  String lifecycle(AppLifecycleState? state) => switch (state) {
        AppLifecycleState.resumed => 'resumed',
        AppLifecycleState.paused || AppLifecycleState.hidden => 'away',
        null => 'null',
        _ => 'other',
      };

  String weightName(FontWeight weight) => switch (weight) {
        FontWeight.w400 => 'normal',
        FontWeight.w700 => 'bold',
        _ => 'other',
      };

  String anyValue(Object? value) => switch (value) {
        kFirst => 'first',
        Shade.dark => 'dark',
        _ => 'other',
      };

  String pair(int a, Object b) => switch ((a, b)) {
        (kFirst, kSecond) => 'both',
        _ => 'other',
      };
}
