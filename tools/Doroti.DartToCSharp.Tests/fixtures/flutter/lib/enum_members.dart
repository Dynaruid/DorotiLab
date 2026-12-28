// Written for Doroti.DartToCSharp.Tests; not a Flutter source. Members of enums and extensions
// become static methods in C#, so `this` is a parameter there. EnumMembersChecks.cs states the
// answers Dart gives.

enum Level {
  low,
  high;

  // Something else in the member is called `value`.
  int parameter(int value) {
    return this == Level.high ? value : 0;
  }

  int arrow(int value) => this == Level.high ? value : 0;
  int named({int value = 3}) => this == Level.high ? value : 0;

  int variable(int other) {
    final int value = other + 1;
    return this == Level.high ? value : 0;
  }

  int closure(List<int> items) => items.map((int value) => this == Level.high ? value : 0).first;

  int loop(List<int> items) {
    int sum = 0;
    for (final int value in items) {
      sum += this == Level.high ? value : 0;
    }
    return sum;
  }

  int pattern(Object? item) {
    if (item case final int value) {
      return this == Level.high ? value : 0;
    }
    return -1;
  }

  int caught(List<int> items) {
    try {
      return items.first;
    } catch (value) {
      return this == Level.high && value is StateError ? 1 : 0;
    }
  }

  int localFunctionParameter(int other) {
    int inner(int value) {
      return this == Level.high ? value : 0;
    }

    return inner(other);
  }

  int localFunction(int other) {
    int value() => other;
    return this == Level.high ? value() : 0;
  }

  int calls(int value) => parameter(value) + arrow(value);

  // `index` and `name` with and without `this`, and other things with these names.
  int get indexGetter => index;
  int get thisIndex => this.index;
  int indexMethod(int other) {
    return index * 10 + other;
  }

  int indexInClosure(List<int> items) => items.map((int value) => value + index).first;
  int indexParameter(int index) => index;
  int indexVariable() {
    final int index = 7;
    return index + this.index;
  }

  String get nameGetter => name;
  String nameParameter(String name) => name;

  // Values of the enum without its name, and other things with the name of a value.
  bool isLow() => this == low;
  Level flipped() {
    switch (this) {
      case low:
        return high;
      case high:
        return low;
    }
  }

  int switched() => switch (this) {
    low => 1,
    high => 2,
  };

  bool matches(Level other) {
    if (other case high) {
      return this == high;
    }
    return false;
  }

  int lowInClosure(List<Level> items) => items.where((Level item) => item == low).length;
  bool valueDefault({Level other = high}) => this == other;
  bool nullableDefault([Level? other = low]) => this == other;
  bool valueParameter(Level low) => this == low;
  bool valueVariable() {
    final Level low = Level.high;
    return this == low;
  }

  int count() => values.length;

  // Getters of the enum without `this`, and other things with the name of a getter.
  bool get isHigh => this == high;
  int get weight {
    return isHigh ? 10 : 1;
  }

  int get value => weight + 1;
  int getterMethod(int other) => isHigh ? weight + other : -weight;
  String getterText() => '$weight ${weight + 1}';
  int getterInClosure(List<int> items) => items.map((int value) => value + weight).first;
  int getterCalledValue(int other) => value + other;
  int getterParameter(int weight) => weight;
  int getterClosureParameter(List<int> items) => items.map((int weight) => weight).first;
  int getterLocalParameter(int other) {
    int inner(int weight) => weight + this.weight;
    return inner(other);
  }

  int getterVariable() {
    final int weight = 3;
    return weight + this.weight;
  }

  bool sameHash() => hashCode == this.hashCode;
}

enum Side {
  left,
  right;

  bool get isRight => this == right;
}

enum _Hidden {
  one,
  two;

  bool get isTwo => this == two;
  bool again({_Hidden other = two}) => this == other && isTwo;
}

bool hiddenAgain(bool second) => (second ? _Hidden.two : _Hidden.one).again();

extension SideMembers on Side {
  int position() => index;
  String label() => name;
  String nameParameter(String name) => name;
  int parameter(int value) => index + value;
  int getter() => isRight ? 1 : 0;
}

extension IntMembers on int {
  int plus(int value) {
    return this + value;
  }

  int closurePlus(List<int> items) => items.map((int value) => value + this).first;
  int plusTwice(int value) => plus(value) + this;
}
