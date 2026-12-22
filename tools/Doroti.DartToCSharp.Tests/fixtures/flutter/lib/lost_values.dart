// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Each class holds code whose
// translation once lost a value. LostValuesChecks.cs states the answers Dart gives.
// ignore_for_file: body_might_complete_normally_nullable

enum Side { left, right, up }

class Division {
  static const double half = 1 / 2;
  static const int parts = 3;
  static const double third = 1 / parts;
  static double slope = -311 / 1000;

  double divide(int a, int b) => a / b;
  double middle(int a, int b) {
    final double half = (a + b) / 2;
    return half;
  }

  double divideNum(num a, num b) => a / b;
  double divideDouble(double a, int b) => a / b;
  double chained(int a) => 1333 / 2 / a;
  double nested(int a) => 10 * (a / 4);
  double share(List<int> weights) => weights.first / weights.length;
  int weeks(int days) => (days / 7).ceil();
  int whole(int a, int b) => a ~/ b;
  double shrink(double value, int by) {
    value /= by;
    return value;
  }

  double seconds(Duration duration) => duration.inMilliseconds / Duration.millisecondsPerSecond;
}

class FallThrough {
  String? text(int value) {
    if (value > 0) {
      return 'positive';
    }
  }

  int? number(int value) {
    if (value > 0) {
      return value;
    }
  }

  dynamic anything(int value) {
    if (value > 0) {
      return value;
    }
  }

  Future<int?> later(int value) async {
    if (value > 0) {
      return value;
    }
  }

  int? Function(int) closure() => (int value) {
        if (value > 0) {
          return value;
        }
      };

  int? local(int value) {
    int? inner(int value) {
      if (value > 0) {
        return value;
      }
    }

    return inner(value);
  }

  Future<void> chain(Future<int> source, List<int> log) => source.then((int value) {
        if (value == 0) {
          return;
        }
        log.add(value);
      });

  Future<void> typedChain(Future<int> source, List<int> log) => source.then<void>((int value) {
        log.add(value);
      });

  int required(Side side) {
    switch (side) {
      case Side.left:
        return 1;
      case Side.right:
        return 2;
      case Side.up:
        return 3;
    }
  }
}

class Nothing {
  bool? decide(Side side) => switch (side) {
        Side.left => null,
        Side.right => false,
        Side.up => true,
      };
  double? get offset => null;
  int? count() => null;
  int? choose(bool empty, int value) => empty ? null : value;
  double? widen(int? value) {
    final double? wide = value?.toDouble();
    return wide;
  }

  Side? pick(Map<String, Side> sides, String name) => sides[name];
  List<bool> absent(String key, Map<String, dynamic> json, Map<String, int?> counts, Map<String, int> sizes) => <bool>[
        json[key] == null,
        counts[key] == null,
        sizes[key] == null,
        json[key] != null && counts[key] != null && sizes[key] != null,
      ];
  double? size(double? value, double last) => switch (value) {
        final double size when size != last => size,
        _ => null,
      };
  String describe(double? value) => value == null ? 'nothing' : 'something';
  int? firstOf(List<int> values) => values.firstOrNull;
  int? lastOf(List<int> values) => values.lastOrNull;
  int length(List<int> values, {int start = 0, int? end}) {
    end ??= values.length;
    return end - start;
  }
}

class Ranges {
  List<int> range(List<int> values, int start, int end) => values.getRange(start, end).toList();
  List<int> part(List<int> values, int start, int end) => values.sublist(start, end);
  List<int> tail(List<int> values, int start) => values.sublist(start);
  int total(List<int> values, int start, int end) {
    int sum = 0;
    for (final int value in values.getRange(start, end)) {
      sum += value;
    }
    return sum;
  }

  List<int> without(List<int> values, int start, int end) {
    final List<int> result = values.toList();
    result.removeRange(start, end);
    return result;
  }
}

class Item {
  Item(this.name);
  final String name;
}

class Texts {
  List<String> names(Object? first, Item item) {
    final List<String> result = <String>[];
    if (first is Item) {
      Item child = first;
      int count = 1;
      while (count <= 2) {
        result.add('child $count ${child.name}');
        count += 1;
      }
    }
    Item child = item;
    result.add('child ${child.name}, child');
    return result;
  }
}

class Codec {
  const Codec([this.name = 'standard']);
  final String name;
}

class Channel {
  const Channel(this.name, [this.codec = const Codec(), this.extra]);
  const Channel.named(this.name, {this.codec = const Codec('named'), this.extra});
  final String name;
  final Codec codec;
  final String? extra;
}

class EventSource {
  EventSource(this.name, [this.codec = const Codec('event')]) : created = 1;
  final String name;
  final Codec codec;
  final int created;
}

abstract class Frame {
  const Frame();
  factory Frame.all({double width, Side side, Codec codec}) = Border.all;
  double get total;
}

class Border extends Frame {
  const Border(this.width, this.side, this.codec);
  factory Border.all({
    double width = 1.5,
    Side side = Side.up,
    Codec codec = const Codec('border'),
  }) =>
      Border(width, side, codec);
  final double width;
  final Side side;
  final Codec codec;
  @override
  double get total => width * 2;
}

/// What C# cannot express: `T?` of a value type. The translator warns at each test for null.
class Held<T> {
  Held(this.value);
  T? value;
  bool get isEmpty => value == null;
  T or(T other) => value ?? other;
  static T first<T>(T? value, T other) => value != null ? value : other;
}

class HeldItem<T extends Item> {
  HeldItem(this.value);
  final T? value;
  bool get isEmpty => value == null;
}

/// What C# cannot express either: a second base class. The translator warns.
class Label {
  String get text => 'label';
}

class LabelledItem extends Item implements Label {
  LabelledItem(super.name);
  String get text => name;
}

class ChildHost {
  ChildHost({this.child, List<int>? values}) {
    if (values != null) {
      total = values.length;
    }
  }
  final String? child;
  int total = 0;
}

/// A named constructor runs on its own, not after the unnamed one.
class Step {
  Step(this.name, {this.tags = const <String>['plain']}) : assert(name != '') {
    built.add('step $name');
  }

  Step.marked(this.name, {List<String> tags = const <String>['marked', 'first']})
      : tags = tags.reversed.toList() {
    built.add('marked $name');
  }

  static final List<String> built = <String>[];
  final String name;
  final List<String> tags;
}

class BigStep extends Step {
  BigStep(super.name);
  BigStep.marked(super.name) : super.marked();
  BigStep.sized(int size) : super.marked('size $size', tags: <String>['a', 'b']);
}

/// The translator makes an interface of a class with this name; its body must reach the subclass.
abstract class UndoManagerClient {
  String get label;
  String describe(String verb) => '$verb $label';
}

abstract class Client extends UndoManagerClient {
  String twice() => describe('again');
}

class NamedClient extends Client {
  @override
  String get label => 'client';
}

/// A contract that the superclass already fulfils must not be stubbed over.
abstract interface class Checkable {
  bool get isCurrent;
}

class Entry {
  bool get isCurrent => true;
}

abstract class CheckableEntry extends Entry implements Checkable {}

class PlainEntry extends CheckableEntry {}

class Loops {
  List<String> numbered(List<String> items) => <String>[
        for (final (int index, String item) in items.indexed) '$index $item',
      ];
}

class Choice {
  String pick(Object? value, bool first) {
    String text = 'outer';
    if (value is String) {
      String text = value;
      return first ? text : '$text, text';
    }
    return text;
  }
}
