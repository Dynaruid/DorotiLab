// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Names that another library of the
// same selection declares at its top level too.

import 'same_names_defs.dart' show Padded, Written;
import 'same_names_external.dart';

part 'same_names_part.dart';

const int _pad = 10;
const List<int> _list = <int>[10, 20, 30];
const int _limit = 700;
int _count = 30;
final int _twice = _pad * 2;
int _own() => 40;

int _hidden = 50;
int get _scale => _hidden;
set _scale(int value) {
  _hidden = value;
}

// This library's own variables.
int ownRead() => _pad;
int ownInOthers() => _twice;
int ownInList() => _list[1] + [_pad, 1][0];
String ownInText() => '$_pad ${_pad + 1}';
int ownInClosure() => [1, 2].map((item) => item * _pad).toList()[1];
int ownDefault({int pad = _pad}) => pad;
int ownFunction() => _own() + [0].map((_) => _own()).first;
int ownAssigned() {
  _count = 31;
  _count += 2;
  _count++;
  final seen = _count;
  _count = 30;
  return seen;
}

int ownAccessors() {
  _scale = 51;
  _scale += 2;
  final seen = _scale;
  _scale = 50;
  return seen;
}

int inPart() => _inPart + _pad;

// A library that is not selected.
int unselected() => shared;

// Members of a class.
class Statics {
  Statics({this.pad = _pad}) : first = _pad + 1;

  static const int _pad = 100;
  static const List<int> _list = <int>[100, 200];
  static int _made = 0;

  final int pad;
  final int first;

  int read() => _pad + _list[1];
  int inClosure() => [1, 2].map((item) => item * _pad).toList()[1];
  int byDefault({int pad = _pad}) => pad;
  static int ofStatic() => _pad;
  static int make() {
    _made = 5;
    _made += 2;
    _made++;
    return _made;
  }
}

int staticRead() => Statics().read();
int staticInitialized() => Statics().pad + Statics().first;
int staticInClosure() => Statics().inClosure();
int staticDefault() => Statics().byDefault();
int staticOfStatic() => Statics.ofStatic();
int staticAssigned() => Statics.make() + Statics.make();

class Base {
  int level = 0;
  int _made = 0;
}

class Fields extends Base {
  int _border = 0;

  int get border => _border;
  set border(int value) {
    if (_border == value) {
      return;
    }
    _border = value;
  }

  int assign() {
    _border += 5;
    _border++;
    level = 200;
    level += 3;
    _made = 1000;
    return _border + level + _made;
  }

  int inClosure() {
    [1, 2].forEach((item) {
      _border = item;
    });
    return _border;
  }
}

int fieldAssigned() => (Fields()..border = 7).border;
int fieldsAssigned() => (Fields()..border = 7).assign();
int fieldInClosure() => Fields().inClosure();

// The body of a mixin uses the names of its own library.
class Mixed with Padded {
  static const int _pad = 1000;
  int get own => _pad;
}

int mixedRead() => Mixed().padded + Mixed().own;
void mixedAssign() => Mixed().raise(20);

int mixedDefault() => Mixed().paddedBy();

// Defaults come from the scope that they are written in.
class Inherits extends Written {
  const Inherits({super.pad, super.list, super.own});
}

class InheritsTwice extends Inherits {
  const InheritsTwice({super.pad, super.list, super.own});
  static const int _pad = 1000;
  static const int _limit = 7000;
  int get hidden => _pad + _limit;
}

class WritesItself extends Written {
  const WritesItself({super.pad = _pad, super.scale = _limit});
  static const int _pad = 1000;
}

class WritesSame extends Written {
  const WritesSame({super.own = _limit});
  static const int _limit = 71;
}

int writtenOverInherited() => const WritesSame().own;
int writtenDefaults() => const WritesItself().pad + const WritesItself().scale;
int inheritedDefaults() => const Inherits().sum;
int inheritedDefaultsTwice() => const InheritsTwice().sum + const InheritsTwice().hidden;

class Factories {
  Factories(this.pad);
  factory Factories.redirected({int pad}) = Redirected;
  factory Factories.made({int pad = _pad}) => Factories(pad);
  static const int _pad = 90;
  final int pad;
}

class Redirected extends Factories {
  Redirected({int pad = _pad}) : super(pad);
  Redirected.next({int pad = _pad}) : this(pad: pad + 1);
  static const int _pad = 91;
}

int factoryDefaults() => Factories.made().pad + Factories.redirected().pad;
int redirectedDefault() => Redirected.next().pad;

enum Side {
  left;

  static const int _pad = 95;
  int padBy({int by = _pad}) => by;
}

extension Sized on String {
  int sized({int by = _pad}) => this.length + by;
}

int enumDefault() => Side.left.padBy();
int extensionDefault() => 'four'.sized();

mixin Local {
  int _made = 0;
  int make() {
    _made = 3;
    _count = 32;
    final seen = _made + _count + _pad;
    _count = 30;
    return seen;
  }
}

class WithLocal with Local {}

int mixedLocal() => WithLocal().make();
