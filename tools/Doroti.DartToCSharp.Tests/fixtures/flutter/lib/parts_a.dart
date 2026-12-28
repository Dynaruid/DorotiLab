part of 'parts.dart';

const int _aConst = 20;
const int aConst = 21;
int _aCount = 0;
int _aHidden = 1;
int get _aScale => _aHidden;
set _aScale(int value) {
  _aHidden = value;
}

int _aHelper(int x) => x + 20;
int aPublic(int x) => x + 200;
T _aSame<T>(T value) => value;

class _ABox {
  const _ABox(this.v);
  final int v;
  static const int kept = 7;
  int _hidden() => v + 1;
}

class AShape {
  AShape(this.sides);
  final int sides;
  final int _corners = 4;
  int _twice() => sides * 2;
}

enum _AMode { first, second }

typedef _AOp = int Function(int);

extension AExt on int {
  int aDoubled() => this * 2;
}

abstract class _ABase {
  _ABase(this.v);
  final int v;
  int _baseSecret() => v * 10;
}

mixin _AMixin {
  int mixedA() => 6;
}

class _AChild extends _MainBox {
  const _AChild(super.v);
  int both() => v + _secret() + _bConst;

  // A class reaches the top level of the other files too.
  int outer() => _bHelper(v) + mainPublic(v) + _mainCount + [v].map(_mainHelper).first;
  static const int fixed = _bConst + _mainConst;
  static int counted() {
    _mainCount++;
    final seen = _mainCount + _aCount;
    _mainCount = 0;
    return seen;
  }
}

// The library file.
int aUsesMain() => mainPublic(1) + _mainHelper(2) + _mainConst + _mainCount;
int aWritesMain() {
  _mainCount = 3;
  _mainCount += 2;
  final seen = _mainCount;
  _mainCount = 0;
  return seen;
}

int aTypesMain() {
  const _MainBox box = _MainBox(3);
  return box.v +
      _MainBox.zero.v +
      box._secret() +
      _MainMode.a.index +
      _MainMode.b.index +
      2.tripled();
}

int _aDefault({int pad = _mainConst, int other = _bConst, _MainBox box = _MainBox.zero}) =>
    pad + other + box.v;
int aDefault() => _aDefault() + _aDefault(pad: 1, other: 2, box: const _MainBox(3));
int aChild() => const _AChild(1).both();
int aChildOuter() => const _AChild(2).outer() + _AChild.fixed + _AChild.counted();

// The other part.
int aUsesB() => _bHelper(1) + _bConst + _BBox(2).v;
