// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Public declarations that name
// private types. Dart lets another library call them; C# wants the types to be as visible as the
// declarations. Each private type here is named by one kind of declaration only.

class _FnParam {
  const _FnParam(this.v);
  final int v;
}

class _FnResult {
  const _FnResult(this.v);
  final int v;
}

class _Var {
  const _Var(this.v);
  final int v;
}

class _Listed {
  const _Listed(this.v);
  final int v;
}

class _Getter {
  const _Getter(this.v);
  final int v;
}

class _Setter {
  const _Setter(this.v);
  final int v;
}

class _Callback {
  const _Callback(this.v);
  final int v;
}

class _Aliased {
  const _Aliased(this.v);
  final int v;
}

class _Nullable {
  const _Nullable(this.v);
  final int v;
}

class _Async {
  const _Async(this.v);
  final int v;
}

class _Named {
  const _Named(this.v);
  final int v;
}

enum _Mode { a, b }

class _Bound {
  const _Bound(this.v);
  final int v;
}

class _ClassBound {
  const _ClassBound(this.v);
  final int v;
}

class _MethodBound {
  const _MethodBound(this.v);
  final int v;
}

class _Receiver {
  const _Receiver(this.v);
  final int v;
}

class _Inner {
  const _Inner(this.v);
  final int v;
}

class _Outer {
  const _Outer(this.v);
  final int v;
  _Inner get inner => _Inner(v + 1);
}

class _InRecord {
  const _InRecord(this.v);
  final int v;
}

// Named by members of a public class, by what it extends, and by other declarations with members.
class _Field {
  const _Field(this.v);
  final int v;
}

class _MethodParam {
  const _MethodParam(this.v);
  final int v;
}

abstract class _Super {
  int inherited() => 40;
}

mixin _Mixed {
  int mixed() => 41;
}

class _FromExtension {
  const _FromExtension(this.v);
  final int v;
}

class _InEnum {
  const _InEnum(this.v);
  final int v;
}

// The top level.
int takes(_FnParam p) => p.v;
_FnResult gives(int v) => _FnResult(v);
_Var variable = const _Var(3);
final List<_Listed> listed = [const _Listed(4), const _Listed(5)];
_Getter get getter => const _Getter(6);
int _stored = 0;
set setter(_Setter value) {
  _stored = value.v;
}

int stored() => _stored;

// A setter whose parameter has a name of its own, with and without a getter.
int _renamedStore = 0;
int get renamed => _renamedStore;
set renamed(int amount) {
  _renamedStore = amount + 1;
}

int _onlyStore = 0;
set onlySet(int amount) => _onlyStore = amount * 3;
int renamedSetters() {
  renamed = 4;
  renamed += 2;
  onlySet = 2;
  return renamed + _onlyStore;
}

int calls(int Function(_Callback) f) => f(const _Callback(7));

typedef PublicOp = int Function(_Aliased);
int callsAlias(PublicOp f) => f(const _Aliased(8));
int takesNullable(_Nullable? p) => p?.v ?? 9;
Future<_Async?> later(int v) async => v > 0 ? _Async(v) : null;
int takesNamed({_Named p = const _Named(10), _Mode mode = _Mode.b}) => p.v + mode.index;
T bounded<T extends _Bound>(T value) => value;
_Outer outer(int v) => _Outer(v);
(_InRecord, int) pair(int v) => (_InRecord(v), v + 1);

// A public class.
class PublicBox<T extends _ClassBound> {
  PublicBox(this.value);
  final T value;
}

class Public extends _Super with _Mixed {
  final _Field field = const _Field(20);
  int method(_MethodParam p) => p.v;
  T methodBound<T extends _MethodBound>(T value) => value;
}

extension PublicExtension on int {
  _FromExtension wrapped() => _FromExtension(this);
}

extension OnPrivate on _Receiver {
  int doubled() => v * 2;
}

enum PublicEnum {
  one(_InEnum(30));

  const PublicEnum(this.held);
  final _InEnum held;
}

// What the library itself does with them.
int inside() =>
    takes(const _FnParam(1)) +
    gives(2).v +
    variable.v +
    listed[1].v +
    getter.v +
    calls((p) => p.v) +
    callsAlias((p) => p.v) +
    takesNullable(null) +
    takesNullable(const _Nullable(1)) +
    takesNamed() +
    takesNamed(p: const _Named(1), mode: _Mode.a) +
    bounded(const _Bound(11)).v +
    outer(12).inner.v +
    pair(14).$1.v +
    PublicBox(const _ClassBound(15)).value.v +
    Public().field.v +
    Public().method(const _MethodParam(21)) +
    Public().methodBound(const _MethodBound(22)).v +
    Public().inherited() +
    Public().mixed() +
    23.wrapped().v +
    const _Receiver(24).doubled() +
    PublicEnum.one.held.v;

int sets() {
  setter = const _Setter(25);
  return stored();
}

Future<int> awaits() async => ((await later(26))?.v ?? 0) + ((await later(0))?.v ?? 1);
