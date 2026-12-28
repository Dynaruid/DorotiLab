// Written for Doroti.DartToCSharp.Tests; not a Flutter source. C# needs a statement after a body
// whose end it cannot prove to be out of reach, such as after an `if` whose branches both return.
// After a `return` that ends the body itself that statement would be dead code. The members named
// ...Branches need it, the others do not. EndOfBodyChecks.cs states the answers Dart gives.
// ignore_for_file: body_might_complete_normally_nullable

enum Side { left, right }

int topLevelReturn(int value) {
  return value + 1;
}

int topLevelBranches(int value) {
  if (value > 0) {
    return 1;
  } else {
    return 2;
  }
}

extension Ends on int {
  int extensionReturn(int other) {
    return this + other;
  }

  int extensionBranches() {
    if (this > 0) {
      return 1;
    } else {
      return 2;
    }
  }
}

enum Level {
  low,
  high;

  int enumReturn(int other) {
    return this == Level.high ? other : 0;
  }

  int enumBranches(int other) {
    if (this == Level.high) {
      return other;
    } else {
      return -1;
    }
  }
}

class Bodies {
  int methodReturn(int value) {
    final int next = value + 1;
    return next;
  }

  int methodBranches(int value) {
    if (value > 0) {
      return 1;
    } else {
      return 2;
    }
  }

  int switchBranches(Side side) {
    switch (side) {
      case Side.left:
        return 1;
      case Side.right:
        return 2;
    }
  }

  int tryBranches(List<int> values) {
    try {
      return values.first;
    } on StateError {
      return -1;
    }
  }

  // The translation of a nested block has no braces, so this return ends the body too.
  int blockReturn(int value) {
    {
      return value;
    }
  }

  Future<int> asyncReturn(int value) async {
    return value;
  }

  Future<int> asyncBranches(int value) async {
    if (value > 0) {
      return 1;
    } else {
      return 2;
    }
  }

  int localFunctions(int value) {
    int localReturn(int value) {
      return value + 1;
    }

    int localArrow(int value) => value + 2;

    int localBranches(int value) {
      if (value > 0) {
        return 1;
      } else {
        return 2;
      }
    }

    return localReturn(value) * 100 + localArrow(value) * 10 + localBranches(value);
  }

  Future<int> asyncLocalFunctions(int value) {
    Future<int> asyncLocalReturn(int value) async {
      return value + 1;
    }

    return asyncLocalReturn(value);
  }

  int Function(int) lambdaReturn() => (int value) {
        return value * 2;
      };

  int Function(int) lambdaBranches() => (int value) {
        if (value > 0) {
          return 1;
        } else {
          return 2;
        }
      };

  Future<int> Function(int) asyncLambdaReturn() => (int value) async {
        return value * 2;
      };

  int Function(int) Function(int) nestedLambdaReturn() => (int left) {
        return (int right) {
          return left * right;
        };
      };

  // A callback returns directly, the body around it does not.
  int callbackBranches(int value) {
    if (value > 0) {
      return value;
    } else {
      return <int>[value].map((int item) {
        return -item;
      }).first;
    }
  }

  // Only the callback returns. The method ends without a value.
  int? callbackOnly(List<int> seen, int value) {
    final int Function() read = () {
      return value;
    };
    seen.add(read());
  }

  // Where null may be returned, null is what the end of the body gives.
  int? nullableReturn(int value) {
    return value > 0 ? value : null;
  }

  int? nullableEnd(int value) {
    if (value > 0) {
      return value;
    }
  }

  dynamic dynamicReturn(int value) {
    return value;
  }

  Future<int?> asyncNullableReturn(int value) async {
    return value;
  }

  int? Function(int) nullableLambdaReturn() => (int value) {
        return value > 0 ? value : null;
      };

  int? Function(int) nullableLambdaEnd() => (int value) {
        if (value > 0) {
          return value;
        }
      };
}

class Getters {
  Getters(this.count);
  int count;

  int get getterReturn {
    return count + 1;
  }

  int get getterBranches {
    if (count > 0) {
      return 1;
    } else {
      return 2;
    }
  }

  int? get getterEnd {
    if (count > 0) {
      return count;
    }
  }

  int get withSetter {
    return count;
  }

  set withSetter(int next) {
    count = next;
  }

  int operator [](int offset) {
    return count + offset;
  }

  @override
  int get hashCode {
    return count.hashCode;
  }

  @override
  bool operator ==(Object other) {
    return other is Getters && other.count == count;
  }
}

class Base {
  int stored = 1;
  int get level {
    return stored;
  }
}

/// Adds a setter to a getter of the base class.
class Derived extends Base {
  @override
  int get level {
    return stored * 2;
  }

  set level(int next) {
    stored = next;
  }
}
