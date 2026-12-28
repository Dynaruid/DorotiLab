// Written for Doroti.DartToCSharp.Tests; not a Flutter source. An extension of another library
// whose static members have the names of those in extension_statics.dart.

extension Feet on int {
  static const int perYard = 3;
  static const String unit = 'ft';
  static int total = 0;

  static int toYards(int feet) => feet ~/ perYard;
  static int get half => total ~/ 2;
  static set half(int value) {
    total = value * 2;
  }

  int yards() => toYards(this) + Feet.perYard;
}
