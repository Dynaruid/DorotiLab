# Doroti 구조 개선

2026-12-22 KST · 저장소 기준 **`c5da82d6`** · [근거](#0-근거) · [1 결함](#1-먼저-고칠-결함) · [2 작은 비용](#2-작은-변경으로-줄이는-비용) · [3 구조](#3-구조) · [하지 않을 것](#하지-않을-것) · [순서](#순서와-완료-기준)

**처음 요청한 세 가지(번역기의 비교, `ToBlend`, `_hasVisualOverflow`)와 그리기 명령을 enum으로 바꾸는 일([3-1](#3-1-그리기-명령을-enum으로--완료))은 끝났다.** 결함 1 · 2도 3-1에서 함께 고쳤다. 번역기 항목([3-2](#3-2-번역기))도 끝났다. 번역기를 고치다 찾은 [제품 결함 두 가지](#화면-밖-대상으로-스크롤하지-않던-것)도 고쳤다. 그 과정에서 찾은 [다른 결함](#찾아서-고친-다른-결함)과, 그때 남겨 둔 [여덟 항목](#남겨-두었던-결함도-고쳤다)도 고쳤다. 결함 3(`Path.transform`)과 [그다음에 남은 결함](#그다음에-남은-결함도-고쳤다)도 고쳤다. 글자의 [밑줄 · 그림자 · 배경색](#글자의-밑줄--그림자--배경색을-그린다)도 이제 그려진다. 아직 고치지 않은 것은 [따로 적었다](#찾았지만-고치지-않은-것). 다음 차례는 CI다. raw 키보드 API는 남기기로 했고, 현재 상황을 코드 주석에 적었다.

이 문서는 Flutter와 같은지를 기준으로 삼지 않는다. Flutter 원본과 달라지는 항목에는 그렇게 적었다.

| 요청한 항목 | 결론 | 위치 |
| --- | --- | --- |
| 번역기의 `IsPrimitiveEqualityType` | **고쳤다.** 비교 형태를 제품 어셈블리의 실제 형식으로 정한다. 다시 번역해도 enum과 구조체가 박싱되지 않는다. | [3-2](#3-2-번역기) |
| `SkiaSceneRenderer.ToBlend` | **고쳤다.** 표에서 읽고 할당하지 않는다. | [2-1](#2-작은-변경으로-줄이는-비용) |
| `two_dimensional_viewport`의 `_hasVisualOverflow` | **고쳤다.** 비교를 바로잡고, 배치할 때마다 값을 `false`로 되돌린다. Flutter와 달라졌다. | [1-4](#1-먼저-고칠-결함) |

## 0. 근거

코드는 `c5da82d6`에서 읽었고, 아래 수치는 모두 변경 전 값이다. 3-1의 전후 비교는 [3-1](#3-1-그리기-명령을-enum으로--완료)에 있다. 시간과 할당은 Frame.Bench의 Release 출력(net10, Windows x64)을 참조하는 임시 프로그램으로 쟀고, 임시 프로그램은 저장소에 남기지 않았다. 시간은 9회 중 최솟값이며 실행마다 흔들리므로 크기만 본다. Web(Mono AOT)과 NativeAOT에서는 재지 않았다.

| 확인한 것 | 결과 |
| --- | --- |
| `ToBlend` 한 번 | 75 ns · 24 B. enum 변환만 하면 1.4 ns · 0 B. `BlendMode`와 `SKBlendMode`는 29개의 순서와 이름이 같다. |
| `XxxBinding.instance` 한 번(`DispatcherLocal.Value`) | 22 ns · 64 B. `AsyncLocal`만 읽으면 7 ns · 0 B |
| 1×1 `drawRect` 재생(CPU 캔버스) | 710 ns · 112 B. `SKPaint` 하나를 다시 쓰면 251 ns · 0 B |
| `Canvas.drawRect` 기록 | 272 B. 이 중 80 B는 렌더러가 읽지 않는 숫자 목록이다. |
| hit-test 항목 하나 | 96 B. 이 중 40 B는 같은 대상을 다시 감싼 두 번째 항목이다. |
| `DartMap` 조회, 항목 444개 / 2,000개 | 80 / 366 ns. `Dictionary`는 5 / 3 ns. 64개 이하에서는 차이가 작다(25 대 15 ns). |
| 키보드 표 정적 생성자 | 표 25개 · 2,969항목, 첫 실행 129 ms · 231 KB. JIT 시간이 들어 있다. |

UI 스레드 할당을 형식별로 표본 조사한 결과다. 벤치 자신이 만든 추적 버퍼는 뺐다.

| | testbed-scroll | gem-drag | gem-turn |
| --- | --- | --- | --- |
| hit test(항목 · 목록 · 변환 · 클로저) | 17% | 24% | 1% 미만 |
| 그리기 명령과 payload | 9% | 8% | 11% |
| 그 밖의 클로저 · 대리자 | 11% | 7% | 17% |
| 범위 진입(`AsyncLocal`, `ExecutionContext`, scope 객체) | 5% | 4% | 4% |
| `DispatcherLocal`의 람다 | 1.5% | 0.1% | 0.4% |

## 1. 먼저 고칠 결함

1. **[고침] GPU 효과와 네이티브 뷰가 같은 장면에 있으면 합성 계획이 실패했다.** 합성 계획의 범위 목록에 `gpuEffect`가 없어서, 효과의 `pop`이 바깥 범위를 꺼내고 `unbalanced scene pop`으로 끝났다. 이제 렌더러와 합성 계획이 같은 분류(3-1)를 쓴다.
   - 효과 **안**의 네이티브 뷰와 입력 차단 영역은 이유가 적힌 예외로 거부한다.
   - 뒤 화면을 읽는 효과(`IsBackdrop`)는 네이티브 뷰가 있는 장면에서 [거부한다](Doroti/src/Doroti.Hosting/PlatformCompositionPlan.cs#L239).
   - 계획까지만 시험했다. 실제 호스트에서 효과와 네이티브 뷰를 함께 그려 보지는 않았다.
2. **[고침] 기록되지만 그리지 못하는 명령이 여섯 개 있었다.** 재생할 때 래스터 단계에서 `NotSupportedException`이 나서, 호출한 위젯을 알 수 없었다.
   - `skew`와 `drawImageNine`은 렌더러에 [구현했다](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs#L2228). `DecorationImage.centerSlice`가 이제 그려진다. 중심이 이미지 밖이면 Skia처럼 이미지 전체를 늘린다.
   - `drawVertices` · `drawAtlas` · `drawRawAtlas`와, 작업 중에 찾은 `SceneBuilder.addPerformanceOverlay`는 부른 자리에서 바로 예외를 낸다. 그래서 `showPerformanceOverlay`는 지금도 쓸 수 없다. `Vertices`에는 꼭짓점을 담을 자리도 없다.
3. **[고침] `Path.transform`이 행렬을 무시했다.** 원본을 그대로 복사해서 `StarBorder`가 회전하지 않은 모양으로 그려졌다. 이제 [PathGeometry.cs](Doroti/src/Doroti.Ui/PathGeometry.cs)를 거쳐 Skia가 계산한다. 자세한 내용은 [아래](#그다음에-남은-결함도-고쳤다)에 있다.
4. **[고침] `_hasVisualOverflow`는 한 번 켜지면 꺼지지 않았다.** `layoutOffset`(`Offset?`)과 `_paintExtent`(`Size?`)를 비교해 늘 "다르다"가 됐고, `performLayout`이 값을 `false`로 되돌리지 않았다.
   - 이제 [performLayout](Doroti/src/Doroti.Framework.Widgets/two_dimensional_viewport.cs#L1217)이 시작할 때 `false`로 두고, 보이는 자식의 `_paintExtent`가 `child.size`와 다를 때만 [켠다](Doroti/src/Doroti.Framework.Widgets/two_dimensional_viewport.cs#L1467). 보이지 않는 자식은 그려지지 않으므로 세지 않는다.
   - **Flutter와 달라진 점:** 내용이 뷰포트에 다 들어가면 clip 레이어가 없다. 그래서 자식이 자기 크기 밖에 그린 그림자가 뷰포트 경계에서 더는 잘리지 않는다. `RenderStack`과 같은 규칙이며, 이유를 코드 주석에 적었다.
   - 저장소에는 이 뷰포트를 상속한 위젯이 없어, 시험용 하위 클래스로 확인했다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| **[통과]** 네이티브 뷰의 앞 · 뒤에 효과가 있는 장면은 계획이 만들어지고, 효과 안에 네이티브 뷰가 있는 장면과 backdrop 효과는 이유가 적힌 예외가 난다 | [DrawingCommandRegression](Doroti/tests/Doroti.Skia.Rendering.Tests/DrawingCommandRegression.cs) |
| **[통과]** `Canvas`의 모든 명령이 재생되고, 구현하지 않은 메서드는 부른 자리에서 예외가 난다 | 같은 시험 |
| **[통과]** nine-slice 이미지의 모서리가 늘어나지 않는다 | 같은 시험의 픽셀 비교 |
| **[통과]** 회전한 `StarBorder`의 경계가 회전한다 | [PaintingCases](Doroti/tests/Doroti.Interaction.Tests/PaintingCases.cs) |
| **[통과]** 2차원 뷰포트: 내용이 넘침 → 다 들어감으로 다시 배치하면 clip 레이어가 사라진다 | [TwoDimensionalViewportRegression](Doroti/tests/Doroti.Scroll.Tests/TwoDimensionalViewportRegression.cs) |
| **[통과, 1-3 제외]** Frame.Bench 세 장면의 캡처가 전후 같다 | `--png` |

## 2. 작은 변경으로 줄이는 비용

1. **[고침] `ToBlend`를 표로.** [SkiaSceneRenderer.cs:4192](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs#L4192). 이름 변환을 형식 초기화 때 한 번만 하고, 그릴 때는 표를 색인으로 읽는다. 범위 밖 값은 전처럼 `SrcOver`다. 이름으로 맞춘 표라서 SkiaSharp가 순서를 바꿔도 안전하다. 래스터 할당은 프레임당 testbed-scroll 11,040 → 10,792 B, gem-drag 34,288 → 31,528 B(−8%), gem-turn 50,280 → 49,568 B로 줄었다.
2. **`DispatcherLocal` · `ViewLocal`의 람다를 필드로.** [DispatcherLocal.cs](Doroti/src/Doroti.Ui/DispatcherLocal.cs)의 `_values.GetValue(dispatcher, _ => new(factory()))`는 값이 이미 있어도 읽을 때마다 대리자 64 B를 만든다. 대리자를 `readonly` 필드에 한 번만 만들고 `TryGetValue`를 먼저 부른다. 비중은 최대 1.5%로 작지만 두 파일의 몇 줄로 끝난다.
3. **hit-test 항목을 하나만.** [hit_test.cs:202](Doroti/src/Doroti.Framework.Gestures/hit_test.cs#L202)의 `add<T>`는 `HitTestEntry<RenderBox>`를 `HitTestEntry<HitTestTarget>`으로 쓸 수 없어 항목을 다시 감싼다. C#의 제네릭 클래스가 불변이라 생긴 일이다. 제네릭이 아닌 기반 `HitTestEntry`(대상, 변환)를 두고 목록이 그것을 담게 하면 두 번째 항목(UI 할당의 약 5%)과, 원래 항목을 찾으려고 둔 `identity` 필드가 없어진다. `BoxHitTestEntry.localPosition` 같은 하위 형식의 값도 `handleEvent`까지 전달된다.
   - `HitTestTarget.handleEvent`의 매개변수 형식이 바뀌므로 구현한 곳을 모두 고친다.
4. **`SKPaint` 재사용.** `ToPaint`는 그리기마다 네이티브 객체를 만들고 버린다. 렌더러가 `SKPaint` 하나를 `Reset()`해 쓰게 한다. `SaveLayer`와 그리기 호출은 paint를 복사하므로 호출이 끝나면 다시 쓸 수 있다. `ToPaint`를 겹쳐 부르는 곳과 snapshot 래스터가 다른 스레드에서 도는 경우를 먼저 확인한다. 1×1 사각형은 이 비용이 가장 크게 보이는 조건이므로, 채택은 실제 장면의 래스터 시간으로 정한다.
5. **`catch` 안의 람다 두 곳.** `catch` 블록이 람다를 만드는 30곳 중 13곳은 `Assert` 안이라 Release에서 사라진다. 남는 17곳 가운데 자주 도는 두 곳이 매개변수를 잡아, 오류가 없어도 호출마다 클로저를 만든다: 요소를 다시 빌드할 때마다 도는 [framework.cs](Doroti/src/Doroti.Framework.Widgets/framework.cs#L924)의 `_tryRebuild`(`element`)와 [Scheduler의 binding.cs](Doroti/src/Doroti.Framework.Scheduler/binding.cs#L1131)의 `_invokeFrameCallback`(`callbackStack`). 이 두 곳만 `dispatchEvent`처럼 오류 보고를 별도 메서드로 옮긴다. `this`만 잡는 곳은 오류가 났을 때만 만들어지므로 둔다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| **[통과]** 29개 `BlendMode`가 이름이 같은 `SKBlendMode`가 되고, `ToBlend`가 할당하지 않는다 | [Doroti.Skia.Rendering.Tests](Doroti/tests/Doroti.Skia.Rendering.Tests/Program.cs) |
| `instance`가 할당하지 않는다 | 단위 시험, `GC.GetAllocatedBytesForCurrentThread` |
| 세 장면의 캡처가 같고, 프레임당 UI · 래스터 할당이 줄어든 양을 기록 | Frame.Bench |
| 포인터 · 탭 영역 · 제스처 동작이 같다 | Doroti.Scroll.Tests, Testbed 수동 확인 |

## 3. 구조

### 3-1. 그리기 명령을 enum으로 · 완료

호환 생성자 없이 바꿨다. 새 형식은 [DrawingCommands.cs](Doroti/src/Doroti.Ui/DrawingCommands.cs) 한 파일에 있다.

| 전 | 후 |
| --- | --- |
| `Canvas` 기록: `PathCommand(string, IReadOnlyList<double>)` | `CanvasCommand`, 연산은 `CanvasOp` 30개 |
| `Path.Commands`: 같은 `PathCommand` | `PathCommand(PathVerb, IReadOnlyList<double>)`. 경로 조각에만 쓴다 |
| 장면: `SceneCommand(string, object? Payload)` | `SceneCommand`, 연산은 `SceneOp` 18개. `Payload`는 없앴다 |

- **명령은 `Canvas`와 `SceneBuilder`를 통해서만 만든다.** 생성자가 internal이라, 내용이 빠진 명령을 밖에서 만들 수 없다. 숫자 목록(`Arguments`)과 그 방어 복사도 없어졌고, `translate` · `clipRect` 같은 명령은 형식이 있는 payload를 쓴다.
- **분류는 한 곳에서만 한다.** "범위를 여는가" "그리는가" "네이티브인가"를 `CanvasOps` · `SceneOps`의 표가 답한다. 기본 갈래가 없는 `switch` 식이라, enum에 값을 더하고 분류를 빠뜨리면 컴파일 오류(CS8509)가 난다.
- **재생은 시험이 확인한다.** 렌더러의 `switch` 문은 빠진 값을 알려 주지 않으므로, 모든 값을 기록 · 고정 · 재생 · 합성 계획에 통과시킨다. 렌더러에서 `skew`를 빼거나 `gpuEffect`를 범위에서 빼면 실패하는 것도 확인했다.

| 할당 | 전 | 후 |
| --- | --- | --- |
| `drawRect` 기록 | 272 B | 168 B |
| `translate` / `clipRect` 기록 | 112 / 136 B | 64 / 88 B |
| `save` + `restore` | 96 B | 0 B |
| `transform` 기록 | 224 B | 232 B |
| `addPicture` | 184 B | 128 B |
| UI 프레임, testbed-scroll | 39,880 B | 37,208 B (−7%) |
| UI 프레임, gem-drag | 107,792 B | 101,136 B (−6%) |
| UI 프레임, gem-turn | 287,576 B | 272,280 B (−5%) |

프레임 값은 Frame.Bench 900프레임의 세 번째 반복이다. 세 장면의 캡처는 전후가 바이트까지 같다. 시간은 비교하지 않았다.

- **확인한 빌드:** 테스트 프로젝트들, Frame.Bench, Host.Web, Host.Qt, Host.WindowsAppSdk, Host.Maui(windows, android, ios, maccatalyst)가 경고 없이 빌드된다. `AppKitPlatformViewHost.cs`는 `MACOS`에서만 컴파일되는데 이 컴퓨터에 macos 워크로드가 없어, 그 파일에서 바꾼 한 줄은 컴파일해 보지 못했다.
- **확인한 화면:** Windows에서 Gem 앱의 첫 화면과 Controls 화면은 이전 빌드와 픽셀까지 같다(GPU 효과 포함). Testbed 앱의 네이티브 버튼 · 편집기, WebView 위 배경 흐림, 텍스처 화면은 변경 뒤의 모습만 눈으로 확인했다. Web은 빌드만 하고 실행하지 않았고, NativeAOT는 만들어 보지 않았다. GPU 효과와 네이티브 뷰가 함께 있는 장면은 합성 계획까지만 시험했고 화면으로는 보지 않았다. 배경을 읽는 GPU 효과는 네이티브 뷰가 있으면 이유를 적은 예외로 거부한다.
- **남은 일:** 4,320줄인 `GraphicsAndSemanticsContracts.cs`를 path, canvas · picture, scene, paragraph, semantics 파일로 나눈다. 동작 변경과 섞지 않도록 별도 커밋으로 한다.

### 3-2. 번역기

제품 소스를 정기적으로 다시 번역하지는 않는다. README도 번역기를 선택적인 가져오기 도구로 적고 있고, 기준 checkout인 `reference/flutter-master`도 저장소에 없다. 그래서 이 수정은 지금의 앱을 빠르게 하지 않는다. 새 위젯을 가져올 때 같은 문제가 돌아오는 것을 막는다.

1. **[고침] 비교 형태를 C# 형식으로 정한다.** [FrameworkCSharpLowerer.Equality.cs](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Equality.cs#L33)의 `SelectEqualityForm`이 `==`, `!=`, `switch` 상수의 형태를 고른다. enum인지, `==`가 있는 구조체인지는 이름 목록이 아니라 `Doroti.Ui` · `Doroti.Runtime` 어셈블리에서 읽는다. 규칙은 제품 코드 2,290곳에 이미 적용한 것과 같다([frame-allocation.md](history/26/12/22/frame-allocation.md)).

   | 두 피연산자(nullable 표시를 뺀 형식) | 내보내는 꼴 |
   | --- | --- |
   | 같은 enum · `bool` · `string`, 숫자끼리, 같은 record struct, `DateTime` | `a == b` |
   | 같은 형식 매개변수 `T`(둘 다 nullable이 아닐 때) | `EqualityComparer<T>.Default.Equals(a, b)` |
   | 그 밖(참조형, 서로 다른 형식, 형식을 모름) | 전처럼 `object.Equals(a, b)` |

   Flutter의 기본 라이브러리와 widgets(413개 파일)를 고치기 전후의 번역기로 번역해 비교했다.

   | 박싱하는 `object.Equals` | 전 | 후 |
   | --- | --- | --- |
   | 같은 enum | 995 | 0 |
   | 같은 구조체 | 188 | 0 |
   | 숫자 | 69 | 2 |
   | 같은 `T` | 12 | 4 |

   이 출력만 따로 컴파일하면 손으로 쓴 부분이 없어 오류가 많이 난다. 그 수가 4,560 → 4,559로 늘지 않은 것만 확인했다. Material과 Cupertino는 번역해 보지 않았다.
2. **[고침] 서로 무관한 형식의 비교는 경고한다.** `Offset?`와 `Size?`처럼 둘 다 null일 때만 같은 비교에 `DOTCONV903`을 낸다. 위 413개 파일에서 정확히 한 곳, `_hasVisualOverflow`의 비교에서 났다.
3. **[고침] 남은 형식 목록도 없앴다.** `IsValueType` · `IsEnumType`이 이름 목록 대신 `Doroti.Ui` · `Doroti.Runtime` 어셈블리의 실제 형식을 읽는다. 선택하지 않은 라이브러리의 enum은 Dart 분석기가 이름을 넘겨준다. `Size`는 class로, `FontWeight`는 `index`가 있는 구조체로 다룬다. 구조체를 `object`로 바꿨다 되돌리는 불필요한 변환 약 400곳이 출력에서 사라졌고, `RenderCustomPaint`의 기본 크기 `Size.zero`처럼 빠져 있던 기본값이 돌아왔다.
4. **[고침] 지워진 검증을 되살렸다.** `virtual-dispatch` · `null-semantics` · `modulo-semantics` · `runtime-dotnet`의 Dart 원본을 `bb637ece` 이전에서 가져와 [Doroti.DartToCSharp.Tests](tools/Doroti.DartToCSharp.Tests/Program.cs)의 픽스처로 옮겼다. 번역하고, 컴파일하고, 실행해 답을 비교한다. 병렬과 직렬 번역의 출력이 같은지도 본다. 전체가 약 10초(분석 캐시가 없으면 약 35초) 걸린다. 지운 이유는 커밋에 적혀 있지 않았다.
   - 되살리지 않은 것: PowerShell 실행 스크립트, 프로젝트 그래프만 보던 `tolerance.dart`, Flutter checkout이 필요한 `--upstream` 부분. 나머지 연산의 기대값은 매번 Dart를 실행하는 대신, 실제 Dart SDK가 낸 값을 적어 두었다.
5. **[고침] 제품 코드에도 검사를 뒀다.** [Doroti.Analyzers](tools/Doroti.Analyzers/BoxedEqualityAnalyzer.cs)의 `DORO001`이 값 형식이나 형식 매개변수를 박싱하는 `object.Equals`를 찾는다. `Doroti.Framework.*`, `Doroti.Material`, `Doroti.Cupertino`를 빌드할 때 돌고 위반은 빌드 오류다. 예외로 남기려던 11곳도 같은 답을 내는 박싱 없는 꼴로 바꿔, **예외가 하나도 없다**. NuGet 패키지에는 분석기가 들어가지 않는다.

**[고침] 작업 중에 찾은 번역기의 다른 결함.** 모두 전부터 있던 것이다. 새 픽스처는 고치기 전 번역기로 실패하고, 기대값은 같은 Dart 코드를 실제로 실행해 확인했다.

- **`x!.member`가 C# 문법 오류가 됐다.** [CSharpNullAssertionLowering.cs:50](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/CSharpNullAssertionLowering.cs#L50)가 `(x) switch { … }`를 괄호로 감싸지 않아서였다. 이제 감싼다. 위 1번의 수치는 전후 모두 괄호를 임시로 더한 번역기로 쟀다.
- **맞는 값이 없는 `switch` 문이 예외를 던졌다.** `default`가 없고 모든 case가 `return`이나 `break`로 끝나면 `default: throw`를 붙였다. 이제 Dart가 모든 값을 다루도록 강제하는 형식(enum, sealed, `bool`)에만 [붙인다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L1949). 형식은 Dart 분석기가 판단한다.
- **`switch` 문의 `case _`도 틀렸다**(이번에 찾음). `case _:`는 `default:`를 두 번 내서 컴파일되지 않았고, `case _ when 조건:`은 조건이 사라졌다.
- **`semantics/semantics.dart`의 번역을 거부했다.** 출력은 맞았고 검사가 틀렸다. `foundation`을 함께 번역하면 mixin 이름에 네임스페이스가 붙는데, 검사는 짧은 이름만 [찾았다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.cs#L297).

같은 파일(`semantics.dart` 제외 412개)을 고치기 전후의 번역기로 번역해 비교했다. `semantics.dart`를 더한 413개도 번역된다.

| | 전 | 후 |
| --- | --- | --- |
| 문법 오류 | 4,334개(200개 파일) | 8개(6개 파일) |
| 이 출력만 컴파일한 오류 | 10,655 | 3,675 |
| 잘못 붙은 `default: throw` | 5곳 | 0 |

- 괄호를 빼고 보면 달라진 곳은 100곳이다. 5곳은 위의 `default`이고, 95곳은 문법이 깨져 건너뛰던 지역 이름 정리가 제대로 된 것이다.
- **[고침] 남아 있던 문법 오류 8개.** `setRange`, `?.then(…)`, 결과를 버리는 식, `localizations.dart`와 `routes.dart`의 텍스트 치환이 원인이었다.
- **[고침] [`setSelection`](Doroti/src/Doroti.Framework.Widgets/widget_inspector.cs#L1556).** 이미 선택된 대상이나 `null`을 받으면 예외를 던지지 않고 `false`를 돌려준다.

**[고침] 위 항목을 고치다 더 찾은 번역기 결함.**

- **상수가 아닌 기본값이 사라졌다.** C#의 기본값은 상수여야 해서 `null`로 내고 본문에서 되돌려야 하는데, 생성자와 일부 함수에서만 되돌렸다. 이제 모든 메서드에서 되돌린다.
- **매개변수가 같은 이름의 멤버와 섞였다.** `String cap()`이 있는 클래스에서 `StrokeCap cap` 매개변수의 형식을 `String`으로 보았다.
- 그 밖: `File.path`가 절대 경로로 바뀌던 것, 형식을 적지 않은 패턴 변수가 `object`가 되던 것, 같은 목록 안에서 겹치는 `setRange`, `Set.removeAll`의 인자 형식.

413개 파일을 같은 방법으로 번역해 비교했다. 위 표와는 오류를 세는 방법이 다르다.

| | 이번 작업 전 | 후 |
| --- | --- | --- |
| 문법 오류 | 8 | 0 |
| 이 출력만 컴파일한 오류 | 3,301 | 2,966 |

텍스트 치환은 출력이 바뀌면 조용히 빗나갈 수 있어, 전후 번역기에서 어느 치환이 적용되는지도 세었다. 의도하지 않게 빗나간 것은 없다.

**[고침] 제품에도 기본값이 빠져 있었다.** 제품은 옛 번역기의 출력에서 출발했기 때문이다. Dart 원본의 기본값 약 2,200개를 제품과 대조해, 결과가 달라질 수 있는 34개 메서드를 고쳤다. [DefaultArgumentRegression](Doroti/tests/Doroti.Scroll.Tests/DefaultArgumentRegression.cs)이 대표적인 경우를 확인하며, 고치기 전 제품에서는 실패한다.

| 인자를 생략하면 | 고치기 전 |
| --- | --- |
| `showDateRangePicker` | 첫 줄에서 예외 |
| `Wrap`의 dry layout, `paintBorder`, `paintNonUniformBorder` | 예외 |
| `BoxBorder.CreateAll()` | 두께 0, 스타일 `none`이라 보이지 않는 테두리 |
| `TextInputConfiguration()`, `EventChannel(name)` | 형식이나 codec이 `null` |
| `TabController.animateTo`, `CarouselController.animateToItem` | `ease`가 아닌 직선 움직임 |
| `hideCurrentMaterialBanner`, `removeCurrentMaterialBanner` | 이유가 `dismiss`로 보고됨 |
| `showCupertinoModalPopup` | 다크 모드에서도 라이트 모드의 배경색 |
| `CupertinoThumbPainter.CreateSwitchThumb` | 스위치가 아니라 슬라이더용 그림자 |

#### 화면 밖 대상으로 스크롤하지 않던 것

- **[고침] `Scrollable.ensureVisible`이 아무 일도 하지 않았다.** Dart의 뷰포트 네 가지는 `RenderAbstractViewport`를 `implements`하는데, C#에서는 이것이 추상 클래스라 관계가 빠졌고 `maybeOf`가 늘 `null`이었다. 이제 [인터페이스](Doroti/src/Doroti.Framework.Rendering/viewport.cs#L113)이고 뷰포트가 모두 구현한다. 렌더 객체로 쓰려면 `RenderObject`로 변환해야 한다(공개 형식 변경).
- **[고침] 렌더 클래스의 생성자가 `children`을 버렸다.** `RenderFlex`, `RenderStack`, `RenderWrap`, `RenderViewport` 등 12개 파일이다. `child` 하나를 받는 `RenderShiftedBox`, `RenderProxySliver`, `RenderView` 등도 같은 결함이 있어 함께 고쳤다.
- **[고침] 자동 스크롤을 막던 다른 결함 두 가지.** 방향키로 포커스를 옮길 때마다 [`DirectionalFocusAction`](Doroti/src/Doroti.Framework.Widgets/focus_traversal.cs#L3880)이 예외를 냈다. 기간 선택기의 달력은 [`GetRange`](packages/Doroti.Material/src/date_picker.cs#L3879)에 길이 대신 끝 위치를 넘겨 둘째 주부터 예외가 났다.

| 확인 | 고치기 전 | 후 |
| --- | --- | --- |
| [RevealRegression](Doroti/tests/Doroti.Scroll.Tests/RevealRegression.cs): 생성자, 뷰포트 종류별 `ensureVisible`, `showOnScreen`, 포커스 이동 | 아홉 단계 모두 실패 | 통과 |
| Testbed 앱(Windows), 방향키로 연 메뉴의 아래쪽 항목으로 이동 | 메뉴가 그대로라 선택 항목이 안 보임 | 따라서 스크롤됨 |
| 같은 조작 전체에서 나온 방향키 예외 | 20 | 0 |
| `DropdownMenu`의 40개 항목 중 30번을 선택한 채로 열기 | 스크롤 0 | 1,440 |
| 기간 선택기 열기와 방향키 이동 | 예외 24, 스크롤 0 | 예외 0, 포커스를 따라 스크롤 |

마지막 두 줄은 화면 없는 호스트에서 `MaterialApp`을 띄워 쟀다. 번역기는 아직 이런 `implements` 관계를 버릴 때 진단을 내지 않는다.

#### 찾아서 고친 다른 결함

위 작업을 하다 찾은 여섯 항목을 모두 고쳤다. Dart 원본과 대조해 같은 종류의 결함도 더 찾아 함께 고쳤다. 확인에는 창 없이 앱을 띄우고 포인터와 키를 보내는 [Doroti.Interaction.Tests](Doroti/tests/Doroti.Interaction.Tests/README.md)를 새로 만들었다.

| 확인 | 고치기 전 | 후 |
| --- | --- | --- |
| Interaction.Tests 49개, Release | 44개 실패 | 모두 통과 |
| 같은 시험, Debug | 46개 실패 | 모두 통과 |
| `Doroti.Scroll.Tests`, Debug | `TwoDimensionalViewportRegression`에서 중단 | 통과 |
| Testbed 앱(Windows): 색 메뉴에서 Teal을 고르고, 메뉴를 다시 열어 Esc로 닫기 | 테마가 기본색으로 돌아감 | Teal 유지 |
| 같은 메뉴를 처음 열기 | 고르지 않은 0번 항목이 강조됨 | 강조 없음 |

고치기 전에도 두 구성에서 통과하는 시험이 세 개 있다. 둘은 원래 맞던 동작을 지키는 시험이다. 나머지 하나는 라우터 시험인데, 그 예외는 아무도 기다리지 않는 future 안에서 나서 증상이 없었다. Release에서는 Debug 전용 시험 두 개도 통과한다.

- **[고침] `PopupMenuButton<int>`에서 `initialValue`를 생략하면 값이 0인 항목이 선택된 것으로 처리됐다.** 닫기만 해도 `onSelected(0)`이 불렸고, 긴 메뉴는 8px 내려간 채 열렸다. C#의 `T?`는 `T`가 `int`나 enum이면 `null`이 될 수 없기 때문이다.
  - **공개 API가 바뀌었다.** `PopupMenuButton` 생성자와 `showMenu`를 `initialValue`를 받는 것과 받지 않는 것으로 나눴다. 인자 이름을 적은 호출은 그대로 컴파일된다. 메뉴 라우트의 결과 형식은 `object`가 됐다.
  - `showMenu<int>`의 반환값으로는 지금도 닫힘과 0을 구분할 수 없다. 구분하려면 `showMenu<int?>`를 쓴다. 이유를 코드 주석에 적었다.
- **[고침] `InheritedNotifier`가 처음 만들어질 때 알림을 구독하지 않았다.**
- **[고침] 항상 예외로 끝나는 경로.** `DoNothingAction`, 서랍을 닫는 `DismissIntent`, `selectable_region.cs`의 다섯 곳(앞서 세 곳으로 잘못 적었다). 같은 종류로 `ScrollAction`, Cupertino 메뉴의 포커스 이동, 닫힌 `ExpansionTile` · 스낵바 · 배너, 당겨서 새로 고침, 디버그 서비스 확장 등도 고쳤다.
- **[고침] 본문이 빠진 생성자.** 적어 둔 것은 모두 고쳤다. 더 찾은 것은 `CurvedAnimation`, `TrainHoppingAnimation`, 감속이 일정한 `FrictionSimulation`, 지연 드래그와 여러 번 탭 인식기, `AppLifecycleListener`, `RenderSemanticsAnnotations`의 sliver 판, 시맨틱스 핸들, hero 비행, 이미지 캐시의 live image, 서비스 채널 세 개 등이다. 시맨틱스를 나중에 켜도 전달되도록 공개 인터페이스 `RendererBinding`에 `addSemanticsEnabledListener`가 생겼다.
- **[고침] `table.cs`의 `GetRange`가 길이를 하나 크게 넘겼다.**
- **[고침] `TwoDimensionalViewportRegression`이 Debug에서 실패했다.** 제품이 아니라 시험의 잘못이었다. 루트에 레이어를 붙이고 실제 파이프라인으로 그리게 했다. 그 뒤에서 처음 실행된 `WidgetInspectorSelectionRegression`의 정리 순서도 바로잡았다.

위 항목이 실제로 동작하려면 다른 종류의 결함도 고쳐야 했다. 처음에는 그 자리만 고쳤고, 같은 종류로 남은 것은 [다음 절](#남겨-두었던-결함도-고쳤다)에서 고쳤다.

- 목록 리터럴의 `...`와 `for`가 사라진 곳: `NestedScrollView`의 머리 부분이 통째로 빠졌고, `SelectionArea`에서 복사하면 늘 비어 있었고, `DraggableScrollableSheet`의 `snapSizes`가 무시됐다.
- `AnimatedList.insertItem` 등이 늘 예외를 냈다. 생략한 `duration`은 이제 300 ms다. `SliverSemantics`와 `LongPressDraggable`도 선택 인자를 생략하면 예외가 났다.
- 정수 나눗셈: `SpringDescription.duration`과 `AnimationController.repeat`의 주기가 초 단위로 잘렸다. 1.8초는 1초로 돌았다.

붙여넣기 버튼(`editable_text.cs`), 폼 오류 알림(`form.cs`), 인스펙터의 다시 그리기 추적(`widget_inspector.cs`)은 고치기만 했고 시험으로 확인하지 않았다. Web과 Android에서도 실행해 보지 않았다.

#### 남겨 두었던 결함도 고쳤다

앞 작업에서 적어만 둔 여덟 항목을 모두 고쳤다. 후보는 스캔으로 다시 찾아 하나씩 Dart 원본과 대조했다. 시험은 고치기 전 소스(`8fd4ace8`)에서도 돌려, 결함마다 실패하는 것을 확인했다.

| 확인 | 고치기 전 | 후 |
| --- | --- | --- |
| Interaction.Tests, Release | 110개 중 61개 실패 | 112개 모두 통과 |
| 같은 시험, Debug | 109개 중 62개 실패 | 112개 모두 통과 |
| Scroll · Skia.Rendering · Localization · Intl · Riverpod, Release와 Debug | | 통과 |
| Frame.Bench `testbed-scroll`의 할당, 프레임당 | UI 약 38.6 KB · 래스터 10.6 KB | 같음 |

테마 시험 두 개는 새 API를 써서 고치기 전 소스에서는 컴파일되지 않는다. 값 비교 시험 하나는 고치기 전 Release에서만 돌렸다. 그래서 전후의 개수가 다르다.

- **[고침] `MaterialPageRoute`로 화면을 넘길 때 나던 예외.** `LerpTweenValue`가 `double?`를 계산한다.
- **[고침] 목록 · 집합 · 맵 리터럴에서 사라진 `...`, `for`, `?x`, `if`.** 적어 둔 곳과 스캔에서 더 나온 곳을 모두 고쳤다. 더 찾은 것 가운데 앱에서 보이는 것은 다음과 같다.
  - 한 줄 입력란이 앱이 준 `inputFormatters`를 버렸다.
  - 반복되는 휠(`ListWheelChildLoopingListDelegate`)이 첫 항목 앞으로 돌지 않았다.
  - 라디오 버튼이 비활성 · 포커스 · 호버 상태를 몰랐다.
  - 기간 선택기에서 마지막 주가 한 주를 다 채우지 못하는 달은 그 주가 보이지 않았다.
  - `Icon`의 `fill` · `weight` · `grade` · `opticalSize`가 글꼴에 전달되지 않았다.
  - `ThemeData`의 `extensions`와 `adaptations`를 쓸 수 없었다. 제네릭이 아닌 기반 클래스 `ThemeExtension` · `Adaptation`을 더했다.
- **[고침] 정수끼리 나눈 상수.** 스캔에 남은 나눗셈은 모두 Dart의 `~/`나 `.floor()`와 같다.
- **[고침] 선택 인자를 생략하면 나던 예외.** 같은 종류로 `Directionality` 밖의 `Center`, `showAboutDialog`도 고쳤다. `null`이 C# 값 형식의 기본값으로 바뀌던 곳(카드 · 대화 상자 테마의 `clipBehavior` 등)도 고쳤다.
- **[고침] 글 속의 위젯(`WidgetSpan`)이 보이지 않았다.** `baseline`의 예외를 고치고 보니 문단 레이아웃에 자리 표시자가 아예 없었다. 기본 레이아웃과 `DorotiShapedParagraphs` 레이아웃에 모두 만들었다. 여섯 가지 정렬, 줄바꿈, 줄 수 제한을 시험한다.
- **[고침] `CupertinoMenuItem`의 글자.**
- **[고침] `PageStorageKey<T>`.** 형식 인자와 관계없이 저장된다.
- **[고침] 포인터 번호.** 호스트마다 고치지 않고 [`PointerContacts.cs`](Doroti/src/Doroti.Ui/PointerContacts.cs)가 view마다 매긴다. 누를 때마다 새 번호이고, 모든 호스트에 똑같이 적용된다.
- **[고침] `_network_image_web.cs`의 빠진 생성자 본문.** 파일은 여전히 컴파일하지 않는다. DOM 바인딩이 없기 때문이며, 브라우저에서는 `_network_image_io.cs`가 `HttpClient`로 이미지를 받는다. 이유를 프로젝트 파일에 적었다. 고친 클래스는 임시 프로젝트로 떼어 네 가지 경우를 돌려 보았다.

시험을 만들다가 다른 결함도 찾아 고쳤다.

- 포커스 노드를 자식째 다른 scope로 옮기면 예외가 났다.
- Debug 빌드에서 하위 메뉴를 열 수 없었다. `Widget`과 `Element`의 `toStringDeep` 등이 부르기만 하면 예외를 내는 껍데기였다. `debugDumpApp`도 같은 이유로 실패했다.
- `TextInputClient.*`와 시스템 채널의 메시지는 처리된 뒤에 늘 오류로 끝났다.
- Android 플랫폼 뷰를 만들 때 정하지 않은 값까지 보냈고 `hybrid`는 보내지 않았다.
- 여러 부분으로 만든 `FlutterError`의 `Message`가 비어 있었다.
- `TextRange`와 `Shadow`에 값 비교가 없었다. 조합 중인 글자와 그림자가 있는 글자 스타일이 매번 바뀐 것으로 보였다.

`Icon`이 축을 넘기게 되자 그릴 때마다 캐시 키를 새로 만들어 래스터 할당이 프레임당 5 KB 늘었다. 키를 목록마다 한 번만 만들게 해서 되돌렸다.

Testbed의 Windows 앱은 띄워서 화면을 보았다. Web과 Android는 빌드만 했다. 포인터 번호는 같은 번호를 되풀이해 보내는 시험용 호스트로 확인했고, 브라우저와 기기에서는 눌러 보지 않았다.

#### 그다음에 남은 결함도 고쳤다

앞에서 적어만 둔 세 항목(`Doroti.Ui`의 근사값, `TweenAnimationBuilder`, 번역기 확인)을 모두 고쳤다. 번역기를 확인하다가 제품에서 같은 종류의 결함을 더 찾아 함께 고쳤다.

| 확인 | 고치기 전(`2673e53b`) | 후 |
| --- | --- | --- |
| Interaction.Tests의 새 사례 42개, Debug | 39개 실패 | 모두 통과 |
| 같은 사례, Release | 36개 실패 | 모두 통과 |
| Interaction.Tests 전체, Release와 Debug | | 154개 모두 통과 |
| Scroll · Skia.Rendering · Localization · Intl · Riverpod, Release와 Debug | | 통과 |
| 번역기 시험의 새 픽스처 | 컴파일 실패. 그 부분을 빼면 검사 13개가 틀리고 4개 묶음이 예외로 끝남 | 통과 |

전에도 통과한 세 사례는 이미 맞던 동작이 바뀌지 않는지 보는 것이다(0에서 시작하는 tween 등).

**제품**

- **[고침] `Doroti.Ui`의 경로와 보간.** 경로의 결합 · 변환 · 경계 · 포함 판정은 이제 Flutter처럼 Skia가 계산한다. 그래서 호스트나 `SkiaSceneRenderer`를 만들기 전에 부르면 이유가 적힌 예외가 난다. `Color.lerp`, `Shadow.lerpList`, `FontWeight.lerp`, `Shadow.blurSigma`도 `dart:ui`와 같은 값을 낸다. 파일을 `dart:ui`와 대조하면서 `Color.withOpacity`의 반올림, 너무 큰 모서리 반지름, 곡선으로 자른 영역의 탭 판정도 고쳤다.
- **[고침] `Tween<double>(end: x)`는 `x`에서 시작한다.** `Tween`이 어느 끝을 받았는지 기억한다.
- **[고침] 목록의 범위.** Dart의 둘째 인자는 끝이고 .NET은 길이인데 네 곳이 그대로 넘겼다. 탭 수를 줄이거나, 실행을 취소한 뒤 새로 입력하면 예외가 났다.
- **[고침] 이름 있는 생성자.** 빈 값으로 이름 없는 생성자를 먼저 돌려서, 그쪽의 단언과 본문이 잘못 실행됐다. 일곱 곳이다. `WidgetsApp.router`, `StarBorder.polygon`, `DrivenScrollActivity.simulation`, `TabController`의 복사 등이 해당한다.
- **[고침] 넘겨주는 factory가 기본값을 잃었다.** `NetworkImage`의 `scale`이 1이 아니라 0이었고, `FocusScope.withExternalFocusNode`가 시맨틱스를 껐고, `AlertDialog.adaptive`는 키보드가 올라올 때 움직임 없이 바뀌었다.
- **[고침] 값 형식의 `FutureBuilder`와 `StreamBuilder`.** `FutureBuilder<int>`은 값이 오기 전에도 `hasData`가 참이고 0을 보여 줬다. Debug에서는 오류가 오면 단언에 걸렸다. `initialData`를 받는 생성자는 따로 두었다. 이름을 붙인 인자로 부르던 코드는 그대로 컴파일된다.
- **[고침] 지역 이름 바꾸기가 문자열까지 바꿨다.** 21곳이다. 대부분 오류 메시지지만 [raw_keyboard.cs](Doroti/src/Doroti.Framework.Services/raw_keyboard.cs#L106)에서는 맵 키가 `"keymap__15529"`여서 `RawKeyEvent.fromMessage`가 어떤 키도 읽지 못했다. 이 메시지를 보내는 호스트가 없어 앱의 입력에는 영향이 없었다.

**번역기.** 짐작대로 같은 결함을 다시 만들고 있었다. 원인을 고치고 [픽스처](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/lost_values.dart)를 더했다. 기대값은 같은 Dart 코드를 실제로 실행해 얻었다.

- 정수의 `/`, `null`을 돌려주는 함수의 끝, 값 형식의 `null`, `sublist` · `getRange` · `removeRange`, 넘겨주는 factory의 기본값, 인터페이스로 바뀐 상위 클래스의 본문, 문자열 안의 이름, 값이 `null`인 맵 항목의 검사를 고쳤다.
- 이름 있는 생성자는 진짜 C# 생성자로 낸다.
- `theme_data.dart`와 `page_storage.dart`는 제품과 같은 모양(`ThemeExtension` · `Adaptation` 기반 클래스, `IPageStorageKey`)으로 나온다.
- C#으로 옮길 수 없는 두 가지는 경고한다. 값 형식에서 실패하는 `T?`의 null 검사는 `DOTCONV904`, 클래스가 된 형식의 `implements`가 빠지는 것은 `DOTCONV905`다.

기본 라이브러리 · widgets · Material · Cupertino의 679개 파일을 전후 번역기로 번역해 비교했다. 지난번까지 제품에서 손으로 고친 자리 가운데 고치기 전 모양이 그대로 다시 나오는 곳은 105 → 63곳으로 줄었다. **남은 63곳은 하나씩 보지 않았으므로**, 이 파일들을 다시 번역하면 제품과의 차이를 먼저 확인해야 한다. 늘어난 진단은 위 경고 두 가지뿐이다(`DOTCONV904` 46건, `DOTCONV905` 24건). 텍스트 치환 445개 중 적용되는 것은 227개이고, 원인이 없어진 8개는 지웠다. 213개는 전에도 지금도 적용되지 않는다.

확인하지 않은 것: Web과 Android에서는 실행해 보지 않았다.

#### 글자의 밑줄 · 그림자 · 배경색을 그린다

`TextStyle`의 `decoration` · `shadows` · `background`가 렌더러까지 전달되고도 그려지지 않았다. 이제 기본 문단과 `DorotiShapedParagraphs` 문단 모두 그린다. 그리는 코드는 [SkiaSceneRenderer.TextDecorations.cs](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.TextDecorations.cs)에 있다.

| 확인 | 고치기 전 | 후 |
| --- | --- | --- |
| [글자 장식의 픽셀 시험](Doroti/tests/Doroti.Skia.Rendering.Tests/ParagraphDecorationRegression.cs), Release와 Debug | 131개 중 102개 실패 | 기본 문단 240개, `DorotiShapedParagraphs` 244개 모두 통과 |
| Interaction.Tests의 새 사례 3개, Release와 Debug | 모두 실패 | 모두 통과 (전체 157개 통과) |
| Scroll · Skia.Rendering · Localization · Intl, Release와 Debug | | 통과 |
| 장식이 없는 화면(Testbed · Gem의 CPU 그림) | | 전과 픽셀까지 같다 |
| 프레임당 할당, testbed-scroll의 UI / 래스터 | 41,632 / 10,952 B | 41,536 / 10,392 B |
| 프레임당 할당, gem-drag의 UI / 래스터 | 101,000 / 31,528 B | 101,024 / 31,096 B |

픽셀 시험의 전체 수가 다른 것은 선이 없으면 뒤따르는 검사를 할 수 없기 때문이다. 할당의 "고치기 전"은 이 작업 바로 앞의 상태다.

- **그리는 것.** 밑줄 · 윗줄 · 취소선, 다섯 가지 선 모양, 색과 두께, 흐림이 있는 여러 겹의 그림자, 단색 · 그라데이션 · 이미지 배경. 순서와 자리는 Flutter의 SkParagraph를 따른다. 한 줄에서 배경 → 그림자 → 글자 → 선 순서로 그리고, 줄 끝에 걸린 공백에는 그리지 않는다.
- **Flutter와 달라진 점.** 선의 자리와 두께는 그 스타일의 글꼴 하나로 정한다. Flutter는 글리프마다 실제로 쓴 글꼴을 보기 때문에 한글과 라틴 글자가 섞이면 선이 어긋날 수 있다. 그림자의 흐림은 화면 배율을 함께 따르므로 어느 배율에서나 같아 보인다.
- **이미지 배경.** 기록한 프레임이 이미지를 붙들고 있게 했다. 그러지 않으면 이미지를 먼저 버렸을 때 프로세스가 접근 위반으로 끝난다.
- **그림 캐시.** 그림자나 두 줄처럼 글자 상자 밖으로 나갈 수 있는 것이 있으면 그 그림은 캐시하지 않고 매번 그린다. 캐시하면 상자 밖이 잘린다. 보통 두께의 밑줄 · 취소선 하나와 배경은 전처럼 캐시한다.
- **새로 보이는 것.** 입력기로 조합 중인 글자의 밑줄, 맞춤법 표시의 물결선, 메뉴 단축 글자의 밑줄이 보인다. `Material` 밖에 둔 글자에는 노란 두 줄이 생긴다. Flutter가 `Material`이 빠졌음을 알리는 표시다. 네 샘플의 첫 화면에는 나타나지 않는다.

시험 시트를 Testbed에 잠시 넣어 Windows 앱(GPU, 200% 배율)과 Chrome(WebGL)에서도 눈으로 보았고, 샘플 파일은 되돌렸다. Android와 Desktop은 빌드만 했다. Linux(Qt), iOS, macOS는 빌드하지 않았다. `Doroti.Riverpod.Tests`도 빌드만 했다.

#### `foreground` 페인트와, 포커스가 있는 채로 닫을 때의 오류

| 확인 | 고치기 전 | 후 |
| --- | --- | --- |
| [글자의 픽셀 시험](Doroti/tests/Doroti.Skia.Rendering.Tests/ParagraphDecorationRegression.cs), Release와 Debug | 312개 중 32개 실패(기본 문단, Debug) | 기본 문단 314개, `DorotiShapedParagraphs` 320개 모두 통과 |
| Interaction.Tests의 새 사례 3개 | Debug는 모두 실패, Release는 2개 실패 | Release와 Debug 모두 통과 (전체 160개 통과) |
| Scroll · Skia.Rendering · Localization · Intl · Riverpod, Release와 Debug | | 통과 |
| Debug Windows 앱을 입력란에 포커스가 있는 채로 닫기 | 5번 중 2번 오류 | 7번 모두 오류 없음 |
| 프레임당 할당, testbed-scroll의 UI / 래스터 | 40,096 / 10,152 B | 39,752 / 9,992 B |
| 프레임당 할당, gem-drag의 UI / 래스터 | 101,088 / 31,096 B | 101,240 / 31,000 B |

- **`foreground`를 페인트 그대로 쓴다.** 그라데이션 · 이미지 셰이더 · 외곽선 · 흐림 · 색 필터 · 혼합 모드가 글자에 적용된다. 기본 문단과 `DorotiShapedParagraphs` 문단 모두 그렇다. 글자의 자리와 크기는 페인트와 무관하다. 색만 있는 페인트는 전과 같은 길로 그린다.
- **Flutter와 같은 점.** 그라데이션의 좌표는 글자가 아니라 캔버스 기준이다. 그림자는 외곽선 글자에서도 채워서 그리고, 밑줄은 페인트의 색으로 긋는다.
- **그림 캐시.** 외곽선과 흐림은 글자 상자 밖으로 나갈 수 있어 그 그림은 캐시하지 않는다. 그라데이션은 전처럼 캐시한다.
- **새로 보이는 것.** `Icon.blendMode`와 Cupertino 메뉴의 부제목(`plus` · `hardLight`)은 혼합 모드를 `foreground`로 넘기므로 이제 배경과 섞인다.
- **닫을 때의 오류.** 화면을 떼는 일은 호스트의 이벤트 밖에서 일어나서, 그동안 예약한 microtask가 기다리지 않고 바로 실행됐다. 그래서 포커스 변경이 위젯을 치우는 도중에 처리됐다. 이제 [치우는 일 전체가 하나의 이벤트](Doroti/src/Doroti.Ui/PlatformDispatcher.cs)이고, microtask는 Dart처럼 그 뒤에 돈다. 오류는 커서가 보이는 순간에 닫을 때만 났다. 순서 자체는 Release에서도 틀렸다.

시험 시트를 넣은 복사본으로 Windows 앱(GPU, 200% 배율)과 Chrome(WebGL)에서도 눈으로 보았다. Android, Linux(Qt), iOS, macOS에서는 빌드하지도 실행하지도 않았다. 창이 여러 개일 때 하나만 닫는 경우는 시험하지 않았다.

#### 찾았지만 고치지 않은 것

- **값 형식의 "선택 없음"을 표현할 수 없다.** `DropdownButton<int>`나 `CupertinoSegmentedControl<int>`에서 선택 값을 생략하면 0을 고른 것이 된다. `DropdownButton<int?>`처럼 nullable 형식을 쓰면 된다. 해당하는 곳은 `DOTCONV904`가 가리킨다.
- **`LogicalKeySet`을 `Shortcuts`에 쓸 수 없다.** `ShortcutActivator`가 클래스라서 빠졌고, 쓰면 컴파일 오류가 난다. `SingleActivator`를 쓴다.
- `ChannelBuffers.push`는 리스너가 없으면 오류로 끝난다. Dart는 메시지 하나를 보관했다가 전한다.
- `Color`는 채널마다 8비트만 담는다. 이미지 디코더는 첫 프레임만 내므로 움직이는 이미지가 멈춰 있다.
- `Path.computeMetrics`, `Path.extendWithPath`, `RRect.lerp` 등 일부 `dart:ui` API가 없다.

### 3-3. 시험을 CI에서 돌린다

워크플로는 [web-execution.yml](.github/workflows/web-execution.yml) 하나다. `Doroti/src/**`가 바뀌면 실행되지만 Web 계약과 Windows 소비 앱 게시만 확인한다. `Doroti.Scroll.Tests` · `Doroti.Interaction.Tests` · `Doroti.Skia.Rendering.Tests` · `Doroti.Riverpod.Tests` · `Doroti.Intl.Tests` · `Doroti.Localization.Tests`는 사람이 돌릴 때만 돈다. `Doroti/tests`의 시험 폴더 일곱 개(`Doroti.Tests`, `Doroti.Plugin.Tests` 등)에는 추적되는 파일이 없다.

- 여섯 프로젝트를 서로 독립된 job으로 만들어 동시에 돌린다. 저장소 규칙대로 20분 제한을 둔다. `Doroti.Interaction.Tests`는 Debug에서도 돌린다. 단언에 걸리는 결함은 Release에서 보이지 않는다.
- Frame.Bench의 할당 검사를 더한다. 할당 바이트는 실행마다 거의 같으므로 기준값과의 차이(예: 5%)로 판정할 수 있다. 시간은 판정에 쓰지 않는다.
- 추적 파일이 없는 폴더는 로컬 `bin` · `obj` 잔재로 보인다. 내용을 확인한 뒤 정리한다.

### 3-4. `DartMap`에 색인을 둔다

[DartMap](Doroti/src/Doroti.Runtime/DartCollectionsAndConvert.cs#L82)은 목록을 처음부터 훑는다. 대부분의 맵은 작아서 문제가 없다. 내용에 따라 커지는 것은 `SemanticsOwner._nodes`, `ImageCache`, `RestorationBucket` 등이다.

- 먼저 Testbed와 Gem에서 맵 크기의 최댓값을 센다. 64를 넘는 맵이 실제로 없으면 이 항목은 닫는다.
- 있으면 항목이 32개를 넘을 때만 `Dictionary<TKey, int>` 색인을 만든다. 순서와 null 키는 지금 구조를 유지한다. 중간 삭제는 뒤 색인을 밀어내므로 삭제가 잦은 맵으로도 잰다.
- 색인은 `GetHashCode`를 쓴다. 키가 맵 안에 있는 동안 해시가 바뀌는 형식이 없는지 확인한다.

### 3-5. raw 키보드 API는 남긴다

지우지 않고, 현재 상황을 코드 주석에 적었다. 가져온 코드가 컴파일되도록 두는 것이며 동작은 바꾸지 않았다.

- **이벤트가 오지 않는다.** Doroti 호스트는 `KeyData`만 보내고, `flutter/keyevent`를 보내는 호스트는 없다. `RawKeyboard`의 리스너, `RawKeyboardListener.onKey`, `Focus.onKey`, `FocusNode.onKey`는 불리지 않는다. 앱은 `HardwareKeyboard`, `KeyboardListener`, `Focus.onKeyEvent`를 써야 한다.
- **채널 등록은 남아 있다.** [binding.cs:75](Doroti/src/Doroti.Framework.Services/binding.cs#L75)의 등록 때문에 `raw_keyboard*.cs`와 `keyboard_maps.cs`(합쳐 6,000줄 남짓, 모든 OS의 표 25개)가 trimming에서도 남을 수 있다. 게시 크기에 주는 영향은 재지 않았다.
- 전체 설명은 [raw_keyboard.cs:336](Doroti/src/Doroti.Framework.Services/raw_keyboard.cs#L336)에 있고, 등록 · 표 · 공개 API에는 그곳을 가리키는 짧은 주석을 달았다. 나중에 지우기로 하면 채널 등록부터 뺀다.

### 3-6. private 멤버의 `virtual`은 실험으로 정한다

번역기는 Dart의 private 필드까지 `internal virtual` 속성으로 낸다. 프레임워크 · Material · Cupertino에 7,460개가 있고, 같은 이름이 어디서든 재정의되는 것은 101개뿐이다(이름으로만 센 값이라 실제는 더 적을 수 있다). 읽을 때마다 가상 호출이 될 수 있고, 특히 Mono AOT에서 비용이 남을 수 있다.

- 재정의되지 않는 멤버에서 `virtual`을 빼는 변환을 Rendering 한 프로젝트에만 적용한다. Web AOT의 `dotnet.native.wasm` 크기와 Testbed 스크롤의 프레임 p95를 비교한다.
- 의미 있는 차이가 있을 때만 전체에 적용하고 번역기 규칙도 바꾼다. 없으면 닫는다.

## 하지 않을 것

| 후보 | 이유 |
| --- | --- |
| `Size`를 struct로 | UI 할당의 0.2–0.3%다. 상속(`_DebugSize__box`)과 null 처리를 모두 바꿀 값이 없다. |
| `Color`를 struct로 | gem 장면에서 1.5% 안팎이지만 `MaterialColor` · `CupertinoDynamicColor` · `WidgetStateColor`가 상속한다. |
| `return` 뒤의 `Control flow completed…` 예외 5,941곳 정리 | 대부분 도달할 수 없는 코드라 IL에 남지 않는다. 파일을 고칠 때 함께 지우면 된다. |
| `DartRuntimePrimitives.Assert(() => …)` 5,736곳 | `[Conditional("DEBUG")]`라서 Release에서는 람다까지 사라진다. |
| 호스트 사이의 중복 제거 | 크게 겹치는 것은 AppKit과 UIKit의 `PlatformViewHost` 한 쌍이다. 두 플랫폼을 함께 시험할 수 있을 때 따로 한다. |

**확인하지 않은 것.** `dynamic`을 실제로 쓰는 곳이 85곳 있고 `navigator.cs`에 30곳이 모여 있다. NativeAOT에서의 비용과 동작은 보지 않았다. gem-turn 할당의 약 5%는 `MediaQuery` 조회가 만드는 클로저와 집합인데, 줄일 방법은 찾아보지 않았다.

## 순서와 완료 기준

| 순서 | 작업 | 끝났다고 보는 조건 |
| --- | --- | --- |
| 1 | 3-3의 CI job | 여섯 시험 프로젝트가 PR에서 돈다 |
| 2 | 2-2 · 2-3 | 2절 표. 전후 할당을 이 문서에 기록 |
| 완료 | 1-1 · 1-2 · 1-4, 2-1, 3-1, 3-2, 3-2에서 찾은 [제품 결함 두 가지](#화면-밖-대상으로-스크롤하지-않던-것)와 [다른 결함](#찾아서-고친-다른-결함), [남겨 두었던 결함](#남겨-두었던-결함도-고쳤다), 1-3과 [그다음에 남은 결함](#그다음에-남은-결함도-고쳤다), 글자의 [밑줄 · 그림자 · 배경색](#글자의-밑줄--그림자--배경색을-그린다), [`foreground`와 닫을 때의 오류](#foreground-페인트와-포커스가-있는-채로-닫을-때의-오류) | 각 절의 **[통과]** 항목과 확인 표 |
| 3 | 3-1에서 남은 파일 나누기 | 동작 변경 없음, 여섯 시험 통과 |
| 4 | 그 뒤에 찾은 [결함](#찾았지만-고치지-않은-것) | 각 결함을 재현하는 시험이 고치기 전에 실패하고 후에 통과 |
| 5 | 2-4 · 2-5 | 실제 장면의 래스터 시간과 할당으로 채택 여부 결정 |
| 6 | 3-4 · 3-6 | 각 항목의 첫 측정 뒤 채택 · 기각과 수치를 기록 |

**정한 것(2026-12-22)**

- 3-1: 공개 `PathCommand` · `SceneCommand`는 호환 생성자 없이 바꾼다.
- 3-5: raw 키보드 API는 일단 두고, 현재 상황을 주석으로 남긴다.
