// Written for Doroti.DartToCSharp.Tests; not a Flutter source.
// ignore_for_file: unused_element
class ValueKey<T> {
  const ValueKey(this.value);
  final T value;
}

class PageStorageKey<T> extends ValueKey<T> {
  const PageStorageKey(super.value);
}

class PageStorageBucket {
  List<PageStorageKey<dynamic>> _allKeys(List<Object> keys) {
    final List<PageStorageKey<dynamic>> result = <PageStorageKey<dynamic>>[];
    for (final Object key in keys) {
      if (key is PageStorageKey) {
        result.add(key);
      }
    }
    return result;
  }
}
