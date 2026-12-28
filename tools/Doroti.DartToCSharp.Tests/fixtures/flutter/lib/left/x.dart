class _Entry {
  _Entry(this.value);
  final int value;
}

int _count = 0;
_Entry _next() => _Entry(++_count);
int read() => _next().value;
