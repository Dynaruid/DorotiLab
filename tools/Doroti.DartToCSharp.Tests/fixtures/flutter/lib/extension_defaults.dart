// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Defaults of extension methods that C#
// cannot declare.

const Duration kGap = Duration(seconds: 3);
const String kName = 'n';

class Pt {
  const Pt(this.x);
  final int x;
  static const Pt origin = Pt(40);
}

enum Side {
  left,
  right;

  // The methods of an enum have the same bodies.
  int callbackHidden({Pt p = const Pt(2)}) =>
      [const Pt(7)].map((p) => p.x).toList()[0] + p.x + index;
  int replaced({Pt p = const Pt(2)}) => (p = Pt(p.x + 1)).x;
}

extension IntExt on int {
  int waitBlock({Duration d = const Duration(seconds: 1)}) {
    return this + d.inSeconds;
  }

  int waitArrow({Duration d = const Duration(seconds: 1)}) => this + d.inSeconds;
  int waitTopBlock([Duration d = kGap]) {
    return this + d.inSeconds;
  }

  int waitTopArrow([Duration d = kGap]) => this + d.inSeconds;
  int staticBlock({Pt p = Pt.origin}) {
    return this + p.x;
  }

  int staticArrow({Pt p = Pt.origin}) => this + p.x;
  int createdBlock({Pt p = const Pt(2)}) {
    return this + p.x;
  }

  int createdArrow({Pt p = const Pt(2)}) => this + p.x;
  int listBlock([List<int> xs = const [1, 2]]) {
    return this + xs.length;
  }

  int listArrow([List<int> xs = const [1, 2]]) => this + xs.length;
  int typedListArrow([List<int> xs = const <int>[1, 2, 3]]) => this + xs.length;
  int mapBlock({Map<String, int> m = const <String, int>{}}) {
    return this + m.length;
  }

  int mapArrow({Map<String, int> m = const <String, int>{}}) => this + m.length;
  String nameBlock({String name = kName}) {
    return '$this$name';
  }

  String nameArrow({String name = kName}) => '$this$name';
  int nullableBlock({Pt? p = const Pt(2)}) {
    return p == null ? -1 : p.x;
  }

  int nullableArrow({Pt? p = const Pt(2)}) => p == null ? -1 : p.x;

  // C# can declare these.
  String literal({String name = 'z', int k = 2, double f = 1.5, Side side = Side.right}) =>
      '$this$name$k$f${side.index}';
  int absent({Pt? p}) => p == null ? -1 : p.x;

  // The body assigns the parameter, or reads it in a callback.
  int assigned({Pt p = const Pt(2)}) {
    p = Pt(p.x + 1);
    return p.x;
  }

  int callbackBlock({Pt p = const Pt(2)}) {
    int add(int e) => e + p.x;
    final all = [1, 2].map((e) => add(e) + p.x).toList();
    return all[1] + this;
  }

  int callbackArrow({Pt p = const Pt(2)}) => [1, 2].map((e) => e + p.x).toList()[1] + this;
  int callbackHidden({Pt p = const Pt(2)}) =>
      [const Pt(7)].map((p) => p.x).toList()[0] + p.x + this;

  int replaced({Pt p = const Pt(2)}) => (p = Pt(p.x + 1)).x;

  // The receiver is not called value here.
  int several(int first, {Pt p = Pt.origin, Pt value = const Pt(5), int k = 1}) =>
      this + first + p.x + value.x + k;
}

extension on String {
  int unnamed({Pt p = Pt.origin}) => p.x;
}

int useUnnamed() => 'ab'.unnamed();
