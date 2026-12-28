part of 'parts.dart';

const int _bConst = 30;
int _bHelper(int x) => x + 30;

int get _split => _splitStore + 1;

class _BBox {
  _BBox(this.v);
  int v;
}

class _BUser {
  int run() {
    _aScale = 3;
    _split = 1;
    final _AOp op = _aHelper;
    final seen = op(_aScale) + _split;
    _aScale = 1;
    return seen;
  }
}

int bUser() => _BUser().run();

int bUsesA() => _aHelper(1) + _aConst + const _ABox(5).v + aPublic(0);
int bWritesA() {
  _aCount = 8;
  final seen = _aCount + _BBox(_aCount).v;
  _aCount = 0;
  return seen;
}

// The prefix that the library file imports.
int bPrefixed() => d.outsideValue + d.Outside.count + d.outsideAdd(1);
int bPrefixedDefault({int value = d.outsideConst, d.Outside outside = const d.Outside(5)}) =>
    value + outside.v;

// A name that the imported library has too.
int bSameName() => _shared + _aHelper(0);
