// Written for Doroti.DartToCSharp.Tests; not a Flutter source. A Dart hash code is a 64-bit int and
// that of C# has 32 bits. HashCodesChecks.cs states what each class must give.

class Arrow {
  Arrow(this.count);
  final int count;

  @override
  int get hashCode => count;

  @override
  bool operator ==(Object other) => other is Arrow && other.count == count;
}

class Block {
  Block(this.count);
  final int count;

  @override
  int get hashCode {
    return count;
  }

  @override
  bool operator ==(Object other) => other is Block && other.count == count;
}

class Arithmetic {
  Arithmetic(this.a, this.b);
  final int a;
  final int b;

  @override
  int get hashCode {
    return a * 31 + b;
  }

  @override
  bool operator ==(Object other) => other is Arithmetic && other.a == a && other.b == b;
}

class Inherited extends Block {
  Inherited(super.count);

  @override
  int get hashCode {
    return super.hashCode;
  }

  @override
  bool operator ==(Object other) => other is Inherited && super == other;
}

// Every other form of the returned value.
class Forms {
  Forms(this.form, this.count, this.maybe, this.untyped);
  final int form;
  final int count;
  final int? maybe;
  final dynamic untyped;

  @override
  int get hashCode {
    if (form == 0) {
      return 7;
    }
    if (form == 1) {
      final int local = count + 1;
      return local;
    }
    if (form == 2) {
      return maybe ?? count;
    }
    if (form == 3) {
      return maybe!;
    }
    if (form == 4) {
      final int? local = maybe;
      if (local != null) {
        return local;
      }
    }
    if (form == 5) {
      return count > 0 ? count : -count;
    }
    if (form == 6) {
      return switch (count) {
        1 => 2,
        _ => count,
      };
    }
    // What a function inside returns stays an int of Dart.
    if (form == 7) {
      int inner() {
        return count;
      }

      return inner() ~/ 1000;
    }
    if (form == 8) {
      final List<int> items = <int>[1].map((int item) {
        return item + count;
      }).toList();
      return items.first ~/ 1000;
    }
    if (form == 9) {
      return untyped;
    }
    if (form == 10) {
      return count.hashCode;
    }
    if (form == 11) {
      return count.hashCode ^ form.hashCode;
    }
    if (form == 12) {
      return Object.hash(form, count);
    }
    if (form == 13) {
      return Object.hashAll(<int>[form, count]);
    }
    if (form == 14) {
      return identityHashCode(this);
    }
    throw StateError('form');
  }

  @override
  bool operator ==(Object other) => identical(this, other);
}
