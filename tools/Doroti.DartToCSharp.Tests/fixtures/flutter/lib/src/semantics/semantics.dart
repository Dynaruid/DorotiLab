// Written for Doroti.DartToCSharp.Tests; not a Flutter source. The library and class names are
// Flutter's because the translator checks its SemanticsNode output.
import '../foundation/diagnostics.dart';

enum DebugSemanticsDumpOrder { inverseHitTest, traversalOrder }

class SemanticsNode with DiagnosticableTreeMixin {
  SemanticsNode? traversalParent;

  void attach(SemanticsNode parent) {
    traversalParent = parent;
  }

  @override
  List<DiagnosticsNode> debugDescribeChildren({
    DebugSemanticsDumpOrder childOrder = DebugSemanticsDumpOrder.traversalOrder,
  }) => <DiagnosticsNode>[];
}
