// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Another library uses what
// exposed_types.dart gives. It cannot name the private types, but it holds their values.

import 'exposed_types.dart';
import 'exposed_types.dart' as p;

int outside() {
  final result = gives(2);
  final box = variable;
  final first = listed.first;
  final held = getter;
  final (record, next) = pair(14);
  return result.v +
      box.v +
      first.v +
      held.v +
      calls((item) => item.v) +
      callsAlias((item) => item.v) +
      takesNullable(null) +
      takesNamed() +
      outer(12).inner.v +
      record.v +
      next +
      Public().field.v +
      23.wrapped().v +
      PublicEnum.one.held.v;
}

int prefixed() => p.gives(3).v + p.variable.v + p.outer(1).inner.v + p.takesNamed();

int passes() {
  final value = gives(5);
  final List<Object> seen = [value, variable, ...listed];
  return seen.length;
}
