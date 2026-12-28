// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The names that same_names_use.dart
// has too, with other values. This library comes first in the alphabet.

const int _pad = 1;
const List<int> _list = <int>[1, 2];
int _border = 3;
int level = 4;
int _made = 5;
int _count = 6;
int _scale = 7;
int shared = 8;
int _own() => 9;

int defsSum() => _pad + _list[1] + _border + level + _made + _count + _scale + shared + _own();

mixin Padded {
  int get padded => _pad * 100;
  void raise(int by) {
    _border = _border + by;
  }

  int paddedBy({int by = _pad}) => by;
}

// Defaults that another library inherits.
class Written {
  const Written({this.pad = _pad, this.list = _list, this.own = _limit, this.scale = 2});
  static const int _limit = 70;
  final int pad;
  final List<int> list;
  final int own;
  final int scale;
  int get sum => pad + list.length + own;
}

int defsBorder() => _border;
