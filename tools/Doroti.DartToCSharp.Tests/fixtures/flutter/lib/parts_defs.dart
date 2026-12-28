// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Another library that has private
// names of the library in parts.dart.

const int _aConst = 1;
int _shared = 70;
int _aHelper(int x) => x + _aConst;

class _ABox {
  const _ABox(this.v);
  final int v;
}

const int outsideConst = 60;
int outsideValue = 80;
int outsideAdd(int x) => _aHelper(x) + const _ABox(1).v;
int readShared() => _shared;

class Outside {
  const Outside(this.v);
  final int v;
  static int count = 90;
}
