// Written for Doroti.DartToCSharp.Tests; not a Flutter source. C# has no enum with type parameters,
// so this one must be reported.

enum Typed<T> {
  number<int>(1),
  text<String>('a');

  const Typed(this.value);
  final T value;
}
