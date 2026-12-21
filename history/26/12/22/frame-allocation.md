# 프레임 할당 줄이기 — 렌더링 · 트리 갱신

2026-12-22 KST · 저장소 기준 **`222f7802`**(커밋하지 않은 변경) · Windows x64 Release, CPU 래스터

**UI 스레드가 한 프레임에 할당하는 양이 34–47% 줄었고, 같은 시간 동안 gen0 GC는 40–45% 줄었다.** 화면은 바뀌지 않았다(아래 세 장면의 픽셀이 같다). 대부분은 번역 과정에서 생긴 복사와 박싱이었다. 그리는 데 이미 닫힌 데이터를 매 프레임 다시 복사하고, `Path`의 명령마다 객체 세 개를 만들고, 이벤트를 넘길 때마다 오류 보고용 클로저를 만들었다. 래스터 시간은 그대로다.

## 측정

[Doroti.Frame.Bench](../../../../Doroti/tests/Doroti.Frame.Bench/Program.cs)는 앱의 실제 위젯 트리를 실제 `SkiaSceneRenderer`와 CPU 표면으로, 가상 60 Hz 시계에 맞춰 돌린다. 입력을 넣고, 프레임마다 단계별 시간(frame trace)과 이 스레드의 관리 할당 바이트를 잰다.

```
dotnet build Doroti/tests/Doroti.Frame.Bench -c Release
Doroti.Frame.Bench.exe <gem-drag|gem-turn|testbed-scroll> [--frames N] [--repeat N] [--json 경로] [--no-raster] [--png 경로]
```

- 장면: `gem-drag`는 보석을 곡선으로 끈다(Gem의 대체 그리기 `GemOutline` 경로). `gem-turn`은 PageDown/PageUp으로 책장을 넘긴다. `testbed-scroll`은 Testbed 가운데에서 휠을 ±30씩 굴린다.
- 같은 빌드도 실행마다 시간이 두 값 중 하나로 갈렸다(UI · 래스터 모두 약 2.6배). Windows가 백그라운드 프로세스의 클록을 낮추는(EcoQoS) 탓으로 보여, 벤치는 시작할 때 전원 제한을 끄고 우선순위를 High로 둔다. 그래도 빠른 상태와 느린 상태가 바뀌므로, 비교는 빌드별 출력 폴더를 따로 두고 번갈아 실행한 결과로 했다. **할당 바이트는 실행마다 같으므로 판정은 할당으로 하고 시간은 참고로만 본다.**
- 아래 값은 번갈아 세 번 돌린 결과의 중앙값이다(세 번 모두 빠른 상태). 각 실행의 세 번째 반복(데운 상태)을 쓴다.

| | 변경 전 | 변경 후 |
| --- | --- | --- |
| testbed-scroll 프레임당 UI 할당 | 81.6 KB | 45.3 KB (−44%) |
| testbed-scroll UI 시간 중앙값 | 0.097 ms | 0.072 ms |
| testbed-scroll gen0 (613프레임) | 15 | 9 |
| gem-drag 프레임당 UI 할당 | 210.6 KB | 112.0 KB (−47%) |
| gem-drag UI 시간 중앙값 | 0.155 ms | 0.128 ms |
| gem-drag gen0 (620프레임) | 27 | 15 |
| gem-turn 프레임당 UI 할당 | 472.8 KB | 313.0 KB (−34%) |
| gem-turn UI 시간 중앙값 | 0.310 ms | 0.258 ms |
| gem-turn gen0 (262프레임) | 13 | 7 |
| testbed-scroll 래스터 중앙값 | 2.82 ms | 2.80 ms |

gem-turn에 남은 할당의 대부분은 앱이 매 프레임 그리는 코드(`Book.Paper`, `Illustration.Ink`, `Type.Face`)다.

## 바꾼 것

**장면 고정(frozen scene).** [DorotiFrozenScene.cs](../../../../Doroti/src/Doroti.Ui/DorotiFrozenScene.cs)

- 재사용되는 retained 레이어의 고정 사본을 레이어 명령 목록이 살아 있는 동안 둔다(`ConditionalWeakTable`). 이미지 lease를 잡은 사본은 두지 않는다.
- 바뀐 것이 없는 picture payload는 새로 만들지 않는다. 그래서 picture 명령 목록의 정체성이 프레임 사이에 유지되고, 그것을 키로 쓰는 렌더러 캐시(`HasBlurredPaint`, `PictureCanCompositeOverBackground`)가 맞는다.
- gradient shader 스냅샷을 닫힌 것으로 인정한다(`GradientShaderSnapshot.HasClosedLists`, `PathCommand.ClosedArgumentStorage`처럼 목록의 참조에 묶는다). 전에는 gradient가 하나만 있어도 그 picture 전체를 프레임마다 다시 복사했다.

**`Path`.** [GraphicsAndSemanticsContracts.cs](../../../../Doroti/src/Doroti.Ui/GraphicsAndSemanticsContracts.cs)

- 명령마다 레코드 · 래퍼 · 배열을 만들던 저장을 verb 바이트 배열과 double 배열로 바꿨다. 공개 `Commands`는 읽을 때 만들어 둔다.
- 그리기 스냅샷은 배열을 공유한다. 스냅샷은 자기 길이까지만 읽고 원본은 그 뒤에만 쓰며, 공유 중 `reset`하면 원본이 새 배열을 쓴다. 바뀌지 않은 path를 다시 그리면 같은 스냅샷을 준다.
- `SkiaSceneRenderer.ToPath`는 문자열 대신 verb를 읽는다.

**캔버스 기록.** `Canvas`가 처음부터 닫힌 인자 저장으로 명령을 만들고(`Record`), `Picture.FromOwnedCommands`는 밖에서 넣은 명령만 복사한다.

**문단.** `Paragraph.SnapshotForPainting`은 layout · host layout · dispose 전까지 마지막 스냅샷을 준다.

**포인터.**

- [binding.cs](../../../../Doroti/src/Doroti.Framework.Gestures/binding.cs): `dispatchEvent`는 같은 `Matrix4`를 가진 연속 hit-test 항목에 변환한 이벤트 하나를 쓴다. 사이에 transform을 push하지 않고 더한 항목들은 같은 행렬을 공유하며, proxy box는 모두 그렇다.
- 오류 보고를 별도 메서드로 옮겼다. `catch` 안의 람다가 루프 변수를 잡아, 오류가 없어도 항목마다 클로저를 할당했다.
- [pointer_router.cs](../../../../Doroti/src/Doroti.Framework.Gestures/pointer_router.cs): route 사본을 `DartMap` 대신 배열로 만들고, 같은 클로저 문제를 고쳤다.
- [hit_test.cs](../../../../Doroti/src/Doroti.Framework.Gestures/hit_test.cs) · [DorotiUiValues.cs](../../../../Doroti/src/Doroti.Ui/DorotiUiValues.cs): `Matrix4`는 생성 · `clone`에서 배열을 한 번만 만들고, `leftTranslateByDouble`은 제자리에서 계산한다. 합의 순서는 전과 같아 결과 비트도 같다.

**런타임 · 디스패처.**

- `ConvertValue<T>(T) where T : struct` 오버로드를 추가했다. 이미 그 형식인 값 형식은 박싱하지 않는다. 참조 형식은 nullable 경고 때문에 기존 오버로드를 쓴다.
- `DartMap.Find`의 람다를 없앴고, `DartMap`에서 `DartMap`을 복사할 때 키마다 찾지 않는다.
- `PlatformDispatcher`는 등록된 view 배열과 정렬된 `views`를 등록이 바뀔 때까지 둔다.
- `ViewInvocationScope.Dispose`는 할당하지 않는 `DorotiCleanup.Dispose(a, b)`를 쓴다.

**박싱.** 프로파일에 나온 곳만 `Equals(enum, enum)`을 `==`로 바꿨다: `AnimationStatus.isDismissed/isCompleted`, `PaintingContext`의 `Clip.none` 확인, `ensureVisualUpdate`, `ScrollbarPainter`.

**글꼴.** `SkiaFallbackFontCollection.Covers/Descriptor/Variations`의 `FirstOrDefault` 람다를 루프로 바꿨다. 텍스트 측정이 run마다 부른다.

## 동작이 바뀐 것

- `ToPath`가 `relativeMoveTo` · `relativeLineTo` · `conicTo` · `arcToPoint`를 그린다. 전에는 조용히 버렸다. `CircularNotchedRectangle`(FAB 홈)의 원호, `StarBorder`, Cupertino 툴바 버튼의 모양이 Flutter와 같아진다. `arcToPoint`의 회전은 Flutter 엔진처럼 도(degree) 단위로 그대로 넘긴다.
- `Path.shift`가 `addArc`의 사각형과 `arcToPoint`의 끝점도 옮긴다. `addPath`는 `offset`을 적용한다(지금 호출하는 곳은 모두 `Offset.zero`라 결과가 같다). `transform`은 전처럼 행렬을 무시한다.

## 검증

- 세 장면의 화면 캡처(gem-drag 40프레임, gem-turn 60프레임, testbed-scroll 150프레임)는 변경 전과 픽셀까지 같다.
- 통과: Doroti.Scroll.Tests(Release, Debug `--cached-sections`), Doroti.Skia.Rendering.Tests, Doroti.Riverpod.Tests, Doroti.Intl.Tests, Doroti.Localization.Tests.
- 새로 그리는 verb와 `shift`, 스냅샷 격리는 같은 명령으로 만든 SkiaSharp 경로와 점 단위로 비교했다.

## 후속: `SceneBuilder.pop`의 구간 복사, 박싱 비교 (같은 날)

아래 "하지 않은 것"에 남겼던 두 가지다. 기준은 위의 "변경 후"이고, 화면은 바뀌지 않았다(세 장면 픽셀 동일).

세 빌드(위의 "변경 후", 박싱 비교만, 둘 다)를 번갈아 세 번 돌린 중앙값이고, 각 실행의 세 번째 반복을 쓴다.

| | 위의 "변경 후" | 박싱 비교만 | 둘 다 |
| --- | --- | --- | --- |
| testbed-scroll 프레임당 UI 할당 | 45.3 KB | 43.7 KB | 39.1 KB (−14%) |
| gem-drag 프레임당 UI 할당 | 112.0 KB | 106.4 KB | 105.3 KB (−6%) |
| gem-turn 프레임당 UI 할당 | 313.1 KB | 281.9 KB | 280.8 KB (−10%) |
| gen0 (testbed-scroll / gem-drag / gem-turn) | 9 / 15 / 7 | 9 / 15 / 7 | 9 / 15 / 6 |

UI 시간과 래스터 시간의 차이는 실행 사이의 흔들림 안이었다. trace에서 `SceneBuilder.pop` · `build`의 할당은 0이 되었다.

**`SceneBuilder.pop`.** [GraphicsAndSemanticsContracts.cs](../../../../Doroti/src/Doroti.Ui/GraphicsAndSemanticsContracts.cs)

- 빌더의 명령은 `SceneCommandStore` 하나에 쌓인다. pop한 레이어는 그 안의 자기 구간(시작 · 길이)만 기억하고 복사하지 않는다. 빌드한 `Scene`도 이 저장소를 그대로 쓴다(`ToArray` 없음). 저장소는 같은 스레드에서 마지막으로 빌드한 크기로 잡아 커지는 일이 거의 없다.
- 구간은 저장소 전체, 곧 그 프레임의 picture 전부(나중에 교체된 것 포함)를 붙잡는다. 그래서 프레임보다 오래 사는 레이어는 다음 프레임이 그 프레임을 가리키기 전에 자기 배열로 한 번 복사한다.
  - 재사용될 때(`addRetained`): 다음 프레임의 retained 노드는 복사한 배열을 가리킨다.
  - 다시 만들지도 재사용하지도 않은 레이어(offstage 서브트리, 재사용된 레이어의 자식): 그 저장소의 다른 레이어를 다시 만들거나 재사용한 빌더가 `build`할 때(`Release`). 루트는 매 프레임 다시 만들므로 보통 바로 다음 프레임이다.
- 저장소마다 아직 구간을 가진 레이어를 `EngineLayer`의 필드로 이은 이중 연결 목록으로 둔다(할당 없음). 다시 pop하거나 복사하면 목록에서 빠지고, dispose된 레이어는 복사하지 않고 뺀다.
- 결과: pop은 할당하지 않는다. 매 프레임 다시 만드는 레이어는 복사가 없고, 남는 레이어는 처음 한 번만 복사한다. 전에는 pop마다 구간을 복사해, 명령 하나가 감싸는 레이어 깊이만큼 복사되었다.
- 모든 pop은 공유 `SceneCommand("pop")` 하나를 쓰고, 장면 고정([DorotiFrozenScene.cs](../../../../Doroti/src/Doroti.Ui/DorotiFrozenScene.cs))은 진단 payload가 없고 host payload가 그대로인 명령을 새로 만들지 않는다. `Scene`은 owner를 찾을 때 람다를 쓰지 않는다.
- [RetainedLayerStoreRegression.cs](../../../../Doroti/tests/Doroti.Scroll.Tests/RetainedLayerStoreRegression.cs): 재사용 · offstage · dispose된 레이어, 이전 프레임 저장소가 GC되는지, pop이 할당하지 않는지, `build` 뒤에 쓴 명령이 이미 만든 `Scene`을 바꾸지 않는지 본다. `build`의 `Release`를 빼면 실패하는 것을 확인했다.

**박싱 비교.** Roslyn 의미 모델로 `object.Equals(a, b)` 중 값 형식을 박싱하는 2,290곳을 바꿨다(프레임워크 169파일, Material 107, Cupertino 27). 같은 결과가 보장되는 꼴만 썼다.

| 두 피연산자의 형식 | 바꾼 꼴 | 곳 |
| --- | --- | --- |
| 같은 enum (nullable 포함) | `a == b` | 1,897 |
| `long` (nullable 포함) | `a == b` | 107 |
| 같은 record struct (`Offset` · `Rect` · `Radius` · `Duration` · `Locale` · `FontWeight`, nullable 포함), `DateTime` | `a == b` | 271 |
| 같은 형식 매개변수 `T` | `EqualityComparer<T>.Default.Equals(a, b)` | 15 |

- enum과 정수의 `==`는 값 비교다. record struct의 `==`는 컴파일러가 만든 `Equals(T)`이고 record는 직접 선언할 수 없다. nullable은 lifted 연산자라 null끼리는 같고 한쪽만 null이면 다르다(`object.Equals`와 같다). 형식이 서로 다른 곳(`long`과 `int` 등)과 한쪽이 참조형인 곳은 두었다.
- 양쪽 다 참조형인 3,353곳은 박싱이 없어 그대로다. 박싱이 남은 곳은 nullable `double` 2곳, `(Color, Color)?` 1곳, `object`와 값을 비교하는 8곳으로 모두 드문 경로다.
- 바꾼 문장만 csharpier 1.4.0으로 다시 줄을 맞췄다. 원래 문장이 이미 csharpier 결과와 달랐던 27곳은 줄을 그대로 두었다.
- 프로파일에 남아 있던 `RenderPhysicalShape` · `RenderClipRect` · `RenderStack` · `RenderDecoratedBox`의 paint, `RenderView._updateSystemChrome`, `SystemUiOverlayStyle.Equals`, `RenderFlex.textDirection`의 박싱이 없어졌다.
- 번역기는 고치지 않았다. Dart enum은 C# enum으로 내보내지만 `==`는 bool · int · double · num · String일 때만 연산자로 쓰고 나머지는 `object.Equals`로 낸다([FrameworkCSharpLowerer.Expressions.cs](../../../../tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Expressions.cs)의 `IsPrimitiveEqualityType`). 다시 번역하면 같은 박싱이 생긴다.

**작업 중 발견한 것.**

- `two_dimensional_viewport.cs`의 `_hasVisualOverflow`는 `layoutOffset`(`Offset?`)과 `_paintExtent`(`Size?`)를 비교한다. 형식이 달라 늘 "다르다"가 되므로, 자식을 하나라도 배치하면 overflow로 본다. Flutter 원본(`two_dimensional_viewport.dart`)도 같아 번역은 원본대로다.
- `SkiaSceneRenderer.ToBlend`는 그릴 때마다 `BlendMode`를 `ToString()`해 `Enum.TryParse`로 찾는다. 변경 전 trace의 래스터 쪽에 여기서 만든 `BlendMode` 박스가 잡혔다. 표 하나로 바꿀 수 있다.

## 하지 않은 것 · 다음 후보

- 같은 `catch` 람다 패턴이 생성 코드 곳곳에 있다(매개변수를 잡으면 메서드에 들어올 때마다 클로저를 만든다). 이번에는 포인터 경로만 고쳤다.
- hit test의 항목 · 목록 할당(testbed-scroll의 약 15%): 이벤트마다 새 `HitTestResult`를 만드는 것은 Flutter와 같다. 목록 크기를 미리 잡는 정도가 남았다.
- `PointerEvent`의 필드 약 27개, AsyncLocal 범위 진입, SkiaSharp가 `SKObject`마다 만드는 소유 사전, 큰 `DartMap`의 선형 탐색.
