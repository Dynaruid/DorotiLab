// Written for Doroti.DartToCSharp.Tests; not a Flutter source. A library in four files. What one
// file declares, the others use.

import 'parts_defs.dart' as d;

part 'parts_a.dart';
part 'parts_b.dart';
part 'parts/parts.dart';

const int _mainConst = 10;
int _mainCount = 0;
int _shared = 7;
int _mainHelper(int x) => x + 1;

// One half of an accessor; the other half is in a part.
int _splitStore = 1;
set _split(int value) {
  _splitStore = value * 2;
}

int mainPublic(int x) => x * 2;

class _MainBox {
  const _MainBox(this.v);
  final int v;
  static const _MainBox zero = _MainBox(0);
  int _secret() => v + 100;
}

enum _MainMode { a, b }

extension _MainExt on int {
  int tripled() => this * 3;
}

class _MainChild extends _ABase with _AMixin {
  _MainChild(super.v);
  int total() => v + _baseSecret();
}

// Functions and variables of the parts.
int callsA() => aPublic(1) + _aHelper(2);
int readsA() => _aConst + aConst + _aCount;
int writesA() {
  _aCount = 4;
  _aCount += 2;
  _aCount++;
  final seen = _aCount;
  _aCount = 0;
  return seen;
}

int accessorsA() {
  _aScale = 5;
  _aScale += 2;
  final seen = _aScale;
  _aScale = 1;
  return seen;
}

int tearOffA() => [1, 2].map(_aHelper).toList()[1] + [1].map(aPublic).first;
int _defaultsA({int pad = _aConst, _ABox box = const _ABox(9)}) => pad + box.v;
int defaultsA() => _defaultsA() + _defaultsA(pad: 1, box: const _ABox(2));
int genericA() => _aSame<int>(3) + _aSame('ab').length;
int inClosureA() => [1, 2].map((item) => item + _aConst + _aHelper(item)).toList()[1];
String inTextA() => '$_aConst ${_aHelper(1)}';

// Types of the parts.
int typesA() {
  final _ABox box = _ABox(3);
  final List<_ABox> boxes = <_ABox>[box, const _ABox(4)];
  return box.v + boxes.length + _ABox.kept + box._hidden();
}

int enumsA() => _AMode.values.length + _AMode.second.index;
int aliasesA() {
  final _AOp op = _aHelper;
  return op(1);
}

int extensionsA() => 4.aDoubled();
int inheritsA() => _MainChild(2).total() + _MainChild(2).mixedA();
bool isA(Object value) => value is _ABox;
int castA(Object value) => (value as _ABox).v;
Object makeA() => const _ABox(11);
int privateMemberA() => AShape(4)._corners + AShape(4)._twice();

int splitAccessor() {
  _split = 4;
  _split += 1;
  return _split;
}

// The part that has the name of this file.
int usesNested() =>
    nestedPublic(1) +
    _nestedHelper(2) +
    _nestedConst +
    nestedBoxes() +
    nestedBoxes(box: const _ABox(1), other: const _MainBox(2)) +
    nestedMakes(5).v;

// One part through another.
int chained() => bUsesA() + aUsesB();
int prefixedInPart() => bPrefixed() + bPrefixedDefault();
int sameNameInPart() => bSameName() + d.readShared();
