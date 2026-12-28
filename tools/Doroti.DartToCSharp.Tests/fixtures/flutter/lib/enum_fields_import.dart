// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The enums of enum_fields.dart, named
// after an import prefix and from another library.

import 'enum_fields.dart' as f;
import 'enum_fields.dart' show Mode, Plain;

enum Pair {
  one(<Mode, int>{Mode.on: 1}, f.Size.normal),
  two(<Mode, int>{Mode.first: Mode.big}, f.Size.normal, more: f.Size.limit);

  const Pair(this.table, this.size, {int more = Mode.minus}) : more = more + 1;
  final Map<Mode, int> table;
  final f.Size size;
  final int more;
  static const Plain plain = Plain.main;

  int lookup(Mode mode) => table[mode] ?? size.factor;
}

int prefixed() => f.Size.limit + f.Size.sum(f.Size.normal, f.Size.biggest);
int prefixedAssigned() {
  f.Size.counter = 4;
  ++f.Size.counter;
  return f.Size.counter;
}

f.Size prefixedFactory(int x) => f.Size.of(x);
int prefixedDefault({f.Size size = f.Size.normal, Mode mode = Mode.alias}) =>
    size.factor + mode.value;
String? tagOf(Mode? mode) => mode?.tag;
int steps(Object? o) => o is Mode ? o.steps.length : -1;
Plain plain({Plain value = Pair.plain}) => Plain.flip(value);
