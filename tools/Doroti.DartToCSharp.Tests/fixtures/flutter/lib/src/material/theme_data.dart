// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The two generic classes have the
// names and members that the translator treats specially in this library.
class Adaptation<T> {
  const Adaptation();
  Type get type => T;
  T adapt(T defaultValue) => defaultValue;
}

abstract class ThemeExtension<T extends ThemeExtension<T>> {
  const ThemeExtension();
  Object get type => T;
  ThemeExtension<T> copyWith();
  ThemeExtension<T> lerp(covariant ThemeExtension<T>? other, double t);
}

class ThemeData {
  ThemeData({
    Iterable<Adaptation<Object>>? adaptations,
    Iterable<ThemeExtension<dynamic>>? extensions,
  })  : extensions = <Object, ThemeExtension<dynamic>>{
          for (final ThemeExtension<dynamic> extension in extensions ?? <ThemeExtension<dynamic>>[])
            extension.type: extension as ThemeExtension<ThemeExtension<dynamic>>,
        },
        adaptationMap = <Type, Adaptation<Object>>{
          for (final Adaptation<Object> adaptation in adaptations ?? <Adaptation<Object>>[])
            adaptation.type: adaptation,
        };

  final Map<Object, ThemeExtension<dynamic>> extensions;
  final Map<Type, Adaptation<Object>> adaptationMap;

  Adaptation<T>? getAdaptation<T>() => adaptationMap[T] as Adaptation<T>?;
  T? extension<T>() => extensions[T] as T?;

  static ThemeExtension<dynamic> lerp(
    ThemeExtension<dynamic> extensionA,
    ThemeExtension<dynamic>? extensionB,
    double t,
  ) =>
      extensionA.lerp(extensionB, t);
}
