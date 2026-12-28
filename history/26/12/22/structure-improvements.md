# Doroti 구조 개선 요약

원본 `work3.md` · 2026-12-22 KST · 저장소 기준 `c5da82d6` · 보관 2026-12-28 KST

**처음 요청한 세 가지(번역기의 비교, `ToBlend`, `_hasVisualOverflow`)와 그리기 명령을 enum으로 바꾸는 일, 번역기 항목을 끝냈다.** 그 과정에서 제품이 옛 번역기 출력에서 물려받은 결함을 여러 차례에 걸쳐 찾아 고쳤고, 창 없이 앱을 띄워 포인터와 키를 보내는 [Doroti.Interaction.Tests](../../../../Doroti/tests/Doroti.Interaction.Tests/README.md)를 새로 만들어 마지막에는 160개가 Release와 Debug에서 통과했다. CI에서 시험 돌리기와 남은 작은 비용 항목은 하지 않았다.

이 작업은 Flutter와 같은지를 기준으로 삼지 않았다. Flutter와 달라진 곳은 아래에 따로 모았다.

| 요청한 항목 | 결론 |
| --- | --- |
| 번역기의 `IsPrimitiveEqualityType` | 비교 형태를 제품 어셈블리의 실제 형식으로 정한다. 다시 번역해도 enum과 구조체가 박싱되지 않는다. |
| `SkiaSceneRenderer.ToBlend` | 표에서 읽고 할당하지 않는다(75 ns · 24 B → 표 색인). 래스터 할당이 gem-drag에서 프레임당 34,288 → 31,528 B가 됐다. |
| `two_dimensional_viewport`의 `_hasVisualOverflow` | 비교를 바로잡고 배치할 때마다 `false`로 되돌린다. |

## 먼저 고친 결함

1. **GPU 효과와 네이티브 뷰가 같은 장면에 있으면 합성 계획이 `unbalanced scene pop`으로 실패했다.** 이제 렌더러와 합성 계획이 같은 분류를 쓴다. 효과 안의 네이티브 뷰와, 네이티브 뷰가 있는 장면의 backdrop 효과는 이유가 적힌 예외로 거부한다. 계획까지만 시험했고 실제 호스트 화면으로는 보지 않았다.
2. **기록되지만 그리지 못하는 명령 여섯 개.** `skew`와 `drawImageNine`은 구현했다(`DecorationImage.centerSlice`가 그려진다). `drawVertices` · `drawAtlas` · `drawRawAtlas` · `addPerformanceOverlay`는 부른 자리에서 바로 예외를 낸다.
3. **`Path.transform`이 행렬을 무시했다.** 이제 [PathGeometry.cs](../../../../Doroti/src/Doroti.Ui/PathGeometry.cs)를 거쳐 Skia가 계산한다.
4. **`_hasVisualOverflow`는 한 번 켜지면 꺼지지 않았다.** `Offset?`와 `Size?`를 비교해 늘 "다르다"가 됐다.

## 그리기 명령을 enum으로

호환 생성자 없이 바꿨다. 새 형식은 [DrawingCommands.cs](../../../../Doroti/src/Doroti.Ui/DrawingCommands.cs)에 있다.

| 전 | 후 |
| --- | --- |
| `Canvas` 기록: `PathCommand(string, IReadOnlyList<double>)` | `CanvasCommand`, 연산은 `CanvasOp` 30개 |
| `Path.Commands`: 같은 `PathCommand` | `PathCommand(PathVerb, IReadOnlyList<double>)` |
| 장면: `SceneCommand(string, object? Payload)` | `SceneCommand`, 연산은 `SceneOp` 18개. `Payload`는 없앴다 |

- 명령은 `Canvas`와 `SceneBuilder`를 통해서만 만든다(생성자가 internal).
- "범위를 여는가" "그리는가" "네이티브인가"는 `CanvasOps` · `SceneOps`의 표가 답한다. 기본 갈래가 없는 `switch` 식이라 enum에 값을 더하고 분류를 빠뜨리면 컴파일 오류(CS8509)가 난다.
- [DrawingCommandRegression](../../../../Doroti/tests/Doroti.Skia.Rendering.Tests/DrawingCommandRegression.cs)이 모든 값을 기록 · 고정 · 재생 · 합성 계획에 통과시킨다.

| 할당 | 전 | 후 |
| --- | --- | --- |
| `drawRect` 기록 | 272 B | 168 B |
| `save` + `restore` | 96 B | 0 B |
| UI 프레임, testbed-scroll | 39,880 B | 37,208 B (−7%) |
| UI 프레임, gem-drag | 107,792 B | 101,136 B (−6%) |
| UI 프레임, gem-turn | 287,576 B | 272,280 B (−5%) |

Frame.Bench 세 장면의 캡처는 전후가 바이트까지 같다. 테스트 프로젝트, Frame.Bench, Host.Web · Qt · WindowsAppSdk · Maui가 경고 없이 빌드된다. `AppKitPlatformViewHost.cs`에서 바꾼 한 줄은 macos 워크로드가 없어 컴파일해 보지 못했다.

## 번역기

제품 소스를 정기적으로 다시 번역하지는 않는다. 이 수정은 새 위젯을 가져올 때 같은 문제가 돌아오는 것을 막는다.

- **비교 형태.** [FrameworkCSharpLowerer.Equality.cs](../../../../tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Equality.cs)의 `SelectEqualityForm`이 같은 enum · `bool` · `string` · 숫자 · 같은 record struct는 `a == b`, 같은 형식 매개변수 `T`는 `EqualityComparer<T>.Default.Equals`, 그 밖은 `object.Equals`로 낸다. 규칙은 제품 코드 2,290곳에 적용한 것과 같다([frame-allocation.md](frame-allocation.md)). Flutter 기본 라이브러리와 widgets 413개 파일에서 박싱하는 `object.Equals`가 enum 995 → 0, 구조체 188 → 0, 숫자 69 → 2, 같은 `T` 12 → 4가 됐다.
- **형식 목록 제거.** `IsValueType` · `IsEnumType`이 이름 목록 대신 `Doroti.Ui` · `Doroti.Runtime` 어셈블리의 실제 형식을 읽는다.
- **진단.** 서로 무관한 형식의 비교는 `DOTCONV903`, 값 형식에서 실패하는 `T?`의 null 검사는 `DOTCONV904`, 클래스가 된 형식의 `implements`가 빠지는 것은 `DOTCONV905`로 경고한다.
- **제품 쪽 검사.** [Doroti.Analyzers](../../../../tools/Doroti.Analyzers/BoxedEqualityAnalyzer.cs)의 `DORO001`이 값 형식이나 형식 매개변수를 박싱하는 `object.Equals`를 빌드 오류로 막는다. 예외는 하나도 없다.
- **지워졌던 검증 복원.** `virtual-dispatch` · `null-semantics` · `modulo-semantics` · `runtime-dotnet`의 Dart 원본을 `bb637ece` 이전에서 가져와 [Doroti.DartToCSharp.Tests](../../../../tools/Doroti.DartToCSharp.Tests/Program.cs)의 픽스처로 옮겼다. 번역 · 컴파일 · 실행해 답을 비교한다.
- **다른 번역기 결함.** `x!.member`의 문법 오류, 맞는 값이 없는 `switch`에 붙던 `default: throw`, `case _`, `semantics.dart` 거부, 상수가 아닌 기본값이 사라지던 것, 매개변수가 같은 이름의 멤버와 섞이던 것, 정수의 `/`, `sublist` · `getRange` · `removeRange`의 범위, 문자열 안의 이름 바꾸기, 이름 있는 생성자(진짜 C# 생성자로 낸다) 등을 고쳤다. 413개 파일의 문법 오류는 4,334개 → 8개 → 0개가 됐다.
- 679개 파일을 전후 번역기로 비교하면, 제품에서 손으로 고친 자리 가운데 고치기 전 모양이 다시 나오는 곳이 105 → 63곳이다. **남은 63곳은 하나씩 보지 않았으므로 이 파일들을 다시 번역하면 제품과의 차이를 먼저 확인해야 한다.**

## 제품에서 찾아 고친 결함

시험은 결함마다 고치기 전 소스에서 실패하는 것을 확인했다.

| 묶음 | 대표적인 것 | 확인 |
| --- | --- | --- |
| 빠진 기본값 | Dart 원본의 기본값 약 2,200개를 대조해 34개 메서드를 고쳤다. `showDateRangePicker`가 첫 줄에서 예외, `BoxBorder.CreateAll()`이 보이지 않는 테두리, `TabController.animateTo`가 직선 움직임 | [DefaultArgumentRegression](../../../../Doroti/tests/Doroti.Scroll.Tests/DefaultArgumentRegression.cs) |
| 화면 밖 대상으로 스크롤하지 않음 | `Scrollable.ensureVisible`이 아무 일도 하지 않았다(`RenderAbstractViewport`가 추상 클래스라 관계가 빠짐). 렌더 클래스의 생성자가 `children`을 버렸다. 방향키 포커스 이동마다 예외 | [RevealRegression](../../../../Doroti/tests/Doroti.Scroll.Tests/RevealRegression.cs) 아홉 단계 |
| 첫 여섯 항목 | `PopupMenuButton<int>`에서 `initialValue`를 생략하면 0번이 선택된 것으로 처리, `InheritedNotifier`가 처음에 구독하지 않음, 항상 예외로 끝나는 경로, 본문이 빠진 생성자 | Interaction.Tests 49개(전 Release 44개, Debug 46개 실패) |
| 남겨 두었던 여덟 항목 | 리터럴에서 사라진 `...` · `for` · `if`(입력란의 `inputFormatters`, 라디오 상태, `Icon`의 축), 정수 나눗셈(1.8초가 1초로), `WidgetSpan`이 보이지 않음, 포인터 번호([PointerContacts.cs](../../../../Doroti/src/Doroti.Ui/PointerContacts.cs)) | 112개(전 Release 61개, Debug 62개 실패) |
| 그다음에 남은 것 | 경로의 결합 · 변환 · 경계 · 포함 판정을 Skia가 계산, `Color.lerp` 등의 값, `Tween<double>(end: x)`, 목록 범위 네 곳, 이름 있는 생성자 일곱 곳, 값 형식의 `FutureBuilder` · `StreamBuilder`, 문자열까지 바뀐 지역 이름 21곳 | 154개(새 42개 중 전 Release 36개, Debug 39개 실패) |
| 글자 장식 | `TextStyle`의 `decoration` · `shadows` · `background`를 기본 문단과 `DorotiShapedParagraphs` 문단 모두 그린다([SkiaSceneRenderer.TextDecorations.cs](../../../../Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.TextDecorations.cs)) | 픽셀 시험 240 · 244개, 전체 157개 |
| `foreground`와 닫을 때의 오류 | `foreground` 페인트(그라데이션 · 외곽선 · 흐림 · 혼합 모드)를 그대로 쓴다. 화면을 떼는 일 전체가 하나의 이벤트가 되어 microtask가 그 뒤에 돈다 | 픽셀 시험 314 · 320개, 전체 160개. Debug Windows 앱을 포커스가 있는 채로 닫기 5번 중 2번 오류 → 7번 모두 없음 |

마지막 상태에서 Scroll · Skia.Rendering · Localization · Intl · Riverpod 시험도 Release와 Debug에서 통과했다. 프레임당 할당은 testbed-scroll UI 39,752 B · 래스터 9,992 B, gem-drag UI 101,240 B · 래스터 31,000 B다. Testbed의 Windows 앱은 띄워서 보았고, 글자 장식은 Chrome(WebGL)에서도 보았다. Android, Linux(Qt), iOS, macOS에서는 실행하지 않았다.

## 공개 API가 바뀐 곳과 Flutter와 달라진 곳

- `PathCommand` · `SceneCommand`를 호환 생성자 없이 바꿨다.
- `RenderAbstractViewport`가 인터페이스가 됐다. 렌더 객체로 쓰려면 `RenderObject`로 변환한다.
- `PopupMenuButton` 생성자와 `showMenu`를 `initialValue`를 받는 것과 받지 않는 것으로 나눴다. `showMenu<int>`의 반환값으로는 닫힘과 0을 구분할 수 없으므로 `showMenu<int?>`를 쓴다.
- `FutureBuilder` · `StreamBuilder`는 `initialData`를 받는 생성자를 따로 두었다.
- `ThemeData`의 `extensions` · `adaptations`를 위해 제네릭이 아닌 기반 클래스 `ThemeExtension` · `Adaptation`을 더했다. `RendererBinding`에 `addSemanticsEnabledListener`가 생겼다.
- 경로 계산을 Skia가 하므로 호스트나 `SkiaSceneRenderer`를 만들기 전에 부르면 이유가 적힌 예외가 난다.
- **Flutter와 다름:** 2차원 뷰포트는 내용이 다 들어가면 clip 레이어가 없어, 자식이 자기 크기 밖에 그린 그림자가 뷰포트 경계에서 잘리지 않는다.
- **Flutter와 다름:** 밑줄의 자리와 두께는 그 스타일의 글꼴 하나로 정한다. 그림자의 흐림은 화면 배율을 따른다.
- 새로 보이는 것: 조합 중인 글자의 밑줄, 맞춤법 물결선, `Material` 밖 글자의 노란 두 줄.

## 찾았지만 고치지 않은 것

- 값 형식의 "선택 없음"을 표현할 수 없다. `DropdownButton<int>`에서 선택 값을 생략하면 0을 고른 것이 된다. nullable 형식을 쓴다.
- `LogicalKeySet`을 `Shortcuts`에 쓸 수 없다. `SingleActivator`를 쓴다.
- `ChannelBuffers.push`는 리스너가 없으면 오류로 끝난다.
- `Color`는 채널마다 8비트만 담는다. 움직이는 이미지는 첫 프레임에서 멈춰 있다.
- `Path.computeMetrics`, `Path.extendWithPath`, `RRect.lerp` 등 일부 `dart:ui` API가 없다.
- `showPerformanceOverlay`는 쓸 수 없다.

## 남은 순서와 결정

| 순서 | 작업 |
| --- | --- |
| 1 | 여섯 시험 프로젝트를 CI의 독립 job으로 돌린다. Interaction.Tests는 Debug에서도, Frame.Bench는 할당 기준값으로 판정한다. |
| 2 | `DispatcherLocal` · `ViewLocal`의 람다를 필드로(읽을 때마다 64 B), hit-test 항목을 하나만(UI 할당의 약 5%) |
| 3 | 4,320줄인 `GraphicsAndSemanticsContracts.cs`를 나눈다. 동작 변경과 섞지 않는다. |
| 4 | 위의 고치지 않은 결함 |
| 5 | `SKPaint` 재사용, `_tryRebuild`와 `_invokeFrameCallback`의 `catch` 안 람다 |
| 6 | `DartMap` 색인(444개 조회 80 ns, `Dictionary`는 5 ns. 64개를 넘는 맵이 실제로 있는지부터 센다), private 멤버의 `virtual` 7,460개(Rendering 한 프로젝트로 실험) |

- **raw 키보드 API는 남긴다(2026-12-22).** Doroti 호스트는 `KeyData`만 보내므로 `RawKeyboard` 리스너와 `Focus.onKey`는 불리지 않는다. 앱은 `HardwareKeyboard` · `KeyboardListener` · `Focus.onKeyEvent`를 쓴다. 설명은 [raw_keyboard.cs](../../../../Doroti/src/Doroti.Framework.Services/raw_keyboard.cs)의 주석에 있다.
- **하지 않기로 한 것:** `Size` · `Color`를 struct로, `Assert(() => …)` 5,736곳, 호스트 사이의 중복 제거. `return` 뒤의 예외 정리는 여기서는 하지 않기로 했지만 [return 직후의 throw 제거](../28/return-throw-removal.md)에서 따로 했다.
- 확인하지 않은 것: `dynamic`을 실제로 쓰는 85곳의 NativeAOT 비용, `MediaQuery` 조회가 만드는 클로저(gem-turn 할당의 약 5%).

근거 측정, 절마다의 전후 확인 표와 고친 항목 전체가 담긴 원문은 `git show 0d33d3c0:work3.md`로 볼 수 있다.
