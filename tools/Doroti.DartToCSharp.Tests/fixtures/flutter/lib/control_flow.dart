// Written for Doroti.DartToCSharp.Tests; not a Flutter source. ControlFlowChecks.cs states the
// answers Dart gives.
import 'dart:ui';

enum Side { left, right }

class Node {
  Node(this.value, [this.next]);
  final int value;
  final Node? next;
  List<int>? items;
  int Function(int)? change;
  int twice() => value * 2;
}

class ControlFlowProbe {
  int reads = 0;
  Node? get counted {
    reads++;
    return Node(reads);
  }

  // A null assertion followed by a member, call, index or another assertion.
  int member(Node? node) => node!.value;
  int call(Node? node) => node!.twice();
  int chain(Node? node) => node!.next!.value;
  int index(Node? node) => node!.items![1];
  int invoke(Node? node) => node!.change!(3);
  double structMember(Offset? offset) => offset!.dx;
  int countedOnce() => counted!.value;
  int cascade(Node? node) => (node!..items = [4, 5]).items!.length;
  String text(Node? node) => 'value ${node!.value}';

  // Nothing matches: the statement after the switch runs.
  String integers(int value) {
    switch (value) {
      case 1:
        return 'one';
      case 2:
      case 3:
        return 'few';
    }
    return 'after';
  }

  String strings(String? value) {
    switch (value) {
      case 'a':
        return 'A';
      case null:
        return 'null';
    }
    return 'after';
  }

  int breaks(int value) {
    var result = 0;
    switch (value) {
      case 1:
        result = 10;
        break;
      case 2:
        result = 20;
        break;
    }
    return result;
  }

  int loop(List<int> values) {
    var sum = 0;
    for (final value in values) {
      switch (value) {
        case 0:
          continue;
        case 9:
          return sum;
      }
      sum += value;
    }
    return sum;
  }

  String types(Object value) {
    switch (value) {
      case int():
        return 'int';
      case String():
        return 'String';
    }
    return 'after';
  }

  // Dart requires these to handle every value, so nothing follows the switch.
  String enums(Side side) {
    switch (side) {
      case Side.left:
        return 'left';
      case Side.right:
        return 'right';
    }
  }

  String nullableEnums(Side? side) {
    switch (side) {
      case Side.left:
        return 'left';
      case Side.right:
        return 'right';
      case null:
        return 'null';
    }
  }

  // A wildcard is a default only without a condition.
  String wildcard(int value) {
    switch (value) {
      case 1:
        return 'one';
      case _:
        return 'other';
    }
  }

  String guardedWildcard(int value, bool guard) {
    switch (value) {
      case 1:
        return 'one';
      case _ when guard:
        return 'guarded';
    }
    return 'after';
  }
}
