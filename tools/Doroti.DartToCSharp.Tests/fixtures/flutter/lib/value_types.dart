// Written for Doroti.DartToCSharp.Tests; not a Flutter source. ValueTypesChecks.cs states the
// answers Dart gives.
import 'dart:ui';

import 'value_types_external.dart';

class Box {
  Box(this.position, this.label);
  final Offset? position;
  final String? label;
}

class ValueTypesProbe {
  // Size is a class in Doroti.Ui, so its default is restored in the body.
  double area({Size size = const Size(2, 3)}) => size.width * size.height;
  double widthOr(Size? size, double other) => size?.width ?? other;

  // FontWeight is a struct that has an index.
  int weight({FontWeight weight = FontWeight.w500}) => weight.index;
  int? weightOrNull(FontWeight? weight) => weight?.index;

  String cap([StrokeCap cap = StrokeCap.round]) => cap.name;
  int capIndex(StrokeCap cap) => cap.index;

  // The library of this enum is not selected.
  String shade([Shade shade = Shade.dark]) => shade.name;
  int shadeIndex(Shade shade) => shade.index;
  bool sameShade(Shade first, Shade? second) => first == second;

  Offset echo(Offset offset) => _echo(offset);
  Offset _echo(Offset offset) => offset;

  // A pattern without a type takes null; a null check does not.
  double position(Object value) => switch (value) {
    Box(:final position) => position?.dx ?? -1,
    _ => -2,
  };
  double checkedPosition(Object value) => switch (value) {
    Box(:final position?) => position.dx,
    _ => -2,
  };
  String checkedLabel(Box box) {
    if (box.label case final label?) {
      return label;
    }
    return 'none';
  }
}
