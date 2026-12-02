# Doroti.Riverpod

Riverpod의 동기 Provider, Container, Scope와 Consumer를 바탕으로 만든 Doroti용 상태 관리 패키지입니다. `INotifyPropertyChanged` ViewModel은 `ChangeNotifierProvider<T>`로 연결할 수 있습니다. [Riverpod 원본](https://github.com/rrousselGit/riverpod)

## 사용 예시

```csharp
using Doroti.Framework.Widgets;
using Doroti.Riverpod;

var count = new NotifierProvider<Counter, int>(() => new Counter());
var doubled = new Provider<int>(reference => reference.Watch(count) * 2, [count]);

var widget = new ProviderScope(child: new Consumer((_, reference) =>
    new GestureDetector(
        onTap: () => reference.Read(count.Notifier).Increment(),
        child: new Text($"Double: {reference.Watch(doubled)}"))));

sealed class Counter : Notifier<int>
{
    public override int Build() => 0;
    public void Increment() => State++;
}
```

- `Read`는 현재 값을 읽습니다. `Watch`는 Provider 팩토리나 `Consumer` 빌더에서 값을 읽고 변경을 구독합니다.
- `ProviderContainer`는 처음 읽을 때 값을 만들고 캐시합니다. `Listen`은 해제할 수 있는 구독을 반환합니다. `Invalidate`는 값을 다시 계산하도록 표시하고 `Refresh`는 새 값을 바로 읽습니다.
- `ProviderScope`는 컨테이너를 소유합니다. 하위 범위는 상위 값을 공유하며 `OverrideWith` 또는 `OverrideWithValue`로 값을 바꿀 수 있습니다. 오버라이드 영향을 하위 범위에서 받아야 하는 파생 Provider는 생성자에 `dependencies`를 선언합니다.
- `ProviderScope`에 새 오버라이드 목록을 전달하면 해당 범위의 컨테이너를 다시 만듭니다. 외부 컨테이너는 `UncontrolledProviderScope`로 연결합니다.
- `Ref.OnDispose`로 값을 다시 만들거나 컨테이너를 닫을 때 실행할 정리를 등록합니다. `ChangeNotifierProvider`가 만든 `IDisposable` 객체는 범위가 해제할 때 함께 정리됩니다. 값 오버라이드로 전달한 객체는 호출자가 소유합니다.
- Provider 연산과 변경 알림은 같은 실행 컨텍스트에서 호출합니다. Doroti 앱에서는 UI 스레드가 이를 담당합니다.

현재 지원 범위는 동기 `Provider<T>`, `NotifierProvider<TNotifier, T>`, `ChangeNotifierProvider<T>` 및 위젯 바인딩입니다.

## 샘플과 검증

갤러리와 데모 ViewModel을 Provider에 연결한 구현은 DorotiCarouselApp에서 확인할 수 있습니다. [샘플](../../samples/DorotiCarouselApp/README.md)

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project packages/Doroti.Riverpod/tests/Doroti.Riverpod.Tests
```

## 라이선스

Doroti가 작성한 C# 코드에는 BSD 3-Clause 라이선스가 적용됩니다. [패키지 라이선스](LICENSE)

Riverpod에서 가져온 부분에는 원본의 MIT 라이선스가 적용됩니다. 패키지는 배포 시 Riverpod의 저작권 고지와 MIT 원문을 함께 제공합니다. [서드파티 고지](THIRD-PARTY-NOTICES.md)
