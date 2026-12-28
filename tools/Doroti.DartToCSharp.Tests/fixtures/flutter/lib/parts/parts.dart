part of '../parts.dart';

// A file with the name of the library file, in a folder of that name. Each has an output of its own.
const int _nestedConst = 40;
int _nestedHelper(int x) => x + 40;
int nestedPublic(int x) => x + _mainHelper(x) + _aConst + _bConst;

// Public functions that name the private types of the other files.
int nestedBoxes({_ABox box = const _ABox(9), _MainBox other = _MainBox.zero}) => box.v + other.v;
_BBox nestedMakes(int v) => _BBox(v);
