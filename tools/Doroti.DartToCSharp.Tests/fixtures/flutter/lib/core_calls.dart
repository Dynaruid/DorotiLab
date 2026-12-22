// Written for Doroti.DartToCSharp.Tests; not a Flutter source. CoreCallsChecks.cs states the
// answers Dart gives.
import 'dart:typed_data';

class Owner {
  final Set<Object> items = <Object>{};
}

class Render {
  Owner? owner;
}

class CoreCallsProbe {
  List<int> replace(List<int> target, int start, int end, List<int> source) {
    target.setRange(start, end, source);
    return target;
  }

  List<int> skip(List<int> target, int start, int end, List<int> source, int count) {
    target.setRange(start, end, source, count);
    return target;
  }

  // The source is the list itself and the ranges overlap.
  List<int> shiftRight(List<int> list) {
    list.setRange(1, list.length, list);
    return list;
  }

  List<int> shiftLeft(List<int> list) {
    list.setRange(0, list.length - 1, list, 1);
    return list;
  }

  int bytes(List<int> source) {
    final Uint8List target = Uint8List(4);
    target.setRange(1, 3, source);
    target.setRange(2, 4, target, 1);
    return target[0] * 1000 + target[1] * 100 + target[2] * 10 + target[3];
  }

  List<int>? nullAwareRange(List<int>? target, List<int> source) {
    target?.setRange(0, 1, source);
    return target;
  }

  // A null-aware call on a future that is not there does nothing.
  final List<String> log = <String>[];
  void listen(Future<int>? future) {
    future?.then((int value) {
      log.add('value $value');
    });
  }

  Future<int>? mapped(Future<int>? future) {
    return future?.then((int value) => value + 1);
  }

  void start(Future<void> Function()? callback) {
    callback?.call();
  }

  // The invocation is dispatched dynamically. Its result is used once and discarded once.
  bool removes(Render renderObject) {
    return renderObject.owner!.items.remove(renderObject);
  }

  void discards(Render renderObject) {
    renderObject.owner!.items.remove(renderObject);
  }
}
