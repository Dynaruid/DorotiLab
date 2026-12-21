# Doroti 구조 개선

2026-12-22 KST · 저장소 기준 **`c5da82d6`** · [근거](#0-근거) · [1 결함](#1-먼저-고칠-결함) · [2 작은 비용](#2-작은-변경으로-줄이는-비용) · [3 구조](#3-구조) · [하지 않을 것](#하지-않을-것) · [순서](#순서와-완료-기준)

**처음 요청한 세 가지(번역기의 비교, `ToBlend`, `_hasVisualOverflow`)와 그리기 명령을 enum으로 바꾸는 일([3-1](#3-1-그리기-명령을-enum으로--완료))은 끝났다.** 결함 1 · 2도 3-1에서 함께 고쳤다. 다음 차례는 CI, 결함 3, 그리고 번역기에 남은 항목이다. raw 키보드 API는 남기기로 했고, 현재 상황을 코드 주석에 적었다.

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
   - `skew`와 `drawImageNine`은 렌더러에 [구현했다](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs#L2237). `DecorationImage.centerSlice`가 이제 그려진다. 중심이 이미지 밖이면 Skia처럼 이미지 전체를 늘린다.
   - `drawVertices` · `drawAtlas` · `drawRawAtlas`와, 작업 중에 찾은 `SceneBuilder.addPerformanceOverlay`는 부른 자리에서 바로 예외를 낸다. 그래서 `showPerformanceOverlay`는 지금도 쓸 수 없다. `Vertices`에는 꼭짓점을 담을 자리도 없다.
3. **`Path.transform`이 행렬을 무시한다.** [GraphicsAndSemanticsContracts.cs:491](Doroti/src/Doroti.Ui/GraphicsAndSemanticsContracts.cs#L491)은 원본을 그대로 복사한다. 2배 확대 행렬을 줘도 경계가 그대로였다. [star_border.cs:658](Doroti/src/Doroti.Framework.Painting/star_border.cs#L658)이 이 메서드로 회전과 `squash`를 적용하므로, `StarBorder`는 회전하지 않은 모양으로 그려진다. 점은 행렬로 옮기고, 원호 · 둥근 사각형은 회전이나 기울임이 있으면 곡선으로 바꾼다.
4. **[고침] `_hasVisualOverflow`는 한 번 켜지면 꺼지지 않았다.** `layoutOffset`(`Offset?`)과 `_paintExtent`(`Size?`)를 비교해 늘 "다르다"가 됐고, `performLayout`이 값을 `false`로 되돌리지 않았다.
   - 이제 [performLayout](Doroti/src/Doroti.Framework.Widgets/two_dimensional_viewport.cs#L1217)이 시작할 때 `false`로 두고, 보이는 자식의 `_paintExtent`가 `child.size`와 다를 때만 [켠다](Doroti/src/Doroti.Framework.Widgets/two_dimensional_viewport.cs#L1467). 보이지 않는 자식은 그려지지 않으므로 세지 않는다.
   - **Flutter와 달라진 점:** 내용이 뷰포트에 다 들어가면 clip 레이어가 없다. 그래서 자식이 자기 크기 밖에 그린 그림자가 뷰포트 경계에서 더는 잘리지 않는다. `RenderStack`과 같은 규칙이며, 이유를 코드 주석에 적었다.
   - 저장소에는 이 뷰포트를 상속한 위젯이 없어, 시험용 하위 클래스로 확인했다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| **[통과]** 네이티브 뷰의 앞 · 뒤에 효과가 있는 장면은 계획이 만들어지고, 효과 안에 네이티브 뷰가 있는 장면과 backdrop 효과는 이유가 적힌 예외가 난다 | [DrawingCommandRegression](Doroti/tests/Doroti.Skia.Rendering.Tests/DrawingCommandRegression.cs) |
| **[통과]** `Canvas`의 모든 명령이 재생되고, 구현하지 않은 메서드는 부른 자리에서 예외가 난다 | 같은 시험 |
| **[통과]** nine-slice 이미지의 모서리가 늘어나지 않는다 | 같은 시험의 픽셀 비교 |
| 회전한 `StarBorder`의 경계가 회전한다 | 경계 비교 |
| **[통과]** 2차원 뷰포트: 내용이 넘침 → 다 들어감으로 다시 배치하면 clip 레이어가 사라진다 | [TwoDimensionalViewportRegression](Doroti/tests/Doroti.Scroll.Tests/TwoDimensionalViewportRegression.cs) |
| **[통과, 1-3 제외]** Frame.Bench 세 장면의 캡처가 전후 같다 | `--png` |

## 2. 작은 변경으로 줄이는 비용

1. **[고침] `ToBlend`를 표로.** [SkiaSceneRenderer.cs:4125](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs#L4125). 이름 변환을 형식 초기화 때 한 번만 하고, 그릴 때는 표를 색인으로 읽는다. 범위 밖 값은 전처럼 `SrcOver`다. 이름으로 맞춘 표라서 SkiaSharp가 순서를 바꿔도 안전하다. 래스터 할당은 프레임당 testbed-scroll 11,040 → 10,792 B, gem-drag 34,288 → 31,528 B(−8%), gem-turn 50,280 → 49,568 B로 줄었다.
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
3. **남은 형식 목록도 없앤다.** 비교와 `switch` 상수는 더 쓰지 않지만, [FrameworkCSharpLowerer.Types.cs:550](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Types.cs#L550)의 `IsValueType` · `IsEnumType`은 다른 곳에서 아직 쓰이고 제품과 어긋난다. `FontWeight`는 enum 목록에 있지만 [DorotiUiValues.cs:48](Doroti/src/Doroti.Ui/DorotiUiValues.cs#L48)에서 record struct이고, `Size`는 값 형식 목록에 있지만 [ViewContracts.cs:66](Doroti/src/Doroti.Ui/ViewContracts.cs#L66)에서 class다.
   - `Size`의 분류가 바뀌면 null 처리 출력도 달라질 수 있다. 별도 커밋으로 하고 생성 결과를 비교한다.
4. **검증을 되살린다.** [Doroti.DartToCSharp.Tests](tools/Doroti.DartToCSharp.Tests/Program.cs)를 새로 만들었다. 비교 32가지를 번역해 형태를 확인하고, 컴파일하고 실행해 Dart와 답이 같은지와 할당이 없는지를 본다. 고치기 전 번역기로는 실패한다. `validation/`의 `virtual-dispatch` · `null-semantics` · `modulo-semantics` · `runtime-dotnet`은 2026-10-24 커밋 `bb637ece`에서 지워진 채다. 지운 이유가 있었는지 확인한 뒤 복원한다.
5. **제품 코드에도 검사를 둔다.** 번역기와 별개로, 값 형식이 박싱되는 `object.Equals`를 프레임워크 프로젝트에서 찾는 Roslyn 분석기를 만든다. 지난 작업에서 남긴 11곳만 예외로 둔다. 손으로 고친 코드에도 적용된다.

**작업 중에 찾은 번역기의 다른 결함.** 모두 전부터 있던 것이고 고치지 않았다.

- `x!.member`가 C# 문법 오류가 된다. [CSharpNullAssertionLowering.cs:49](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/CSharpNullAssertionLowering.cs#L49)가 `(x) switch { … }`를 괄호로 감싸지 않아서다. 51개 파일에서 문법 오류 237개가 났다. 위 413개 파일의 수치는 전후 모두 괄호를 임시로 더한 번역기로 쟀다.
- `default`가 없는 정수 · 문자열 `switch` 문에서 모든 case가 `return`으로 끝나면, 맞는 값이 없을 때 다음 문장으로 가지 않고 [예외를 던진다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L1960). 제품에 있는 이 꼴은 대상 이름으로 보아 모두 enum이라 해당하지 않는다.
- `semantics/semantics.dart`는 번역을 거부한다("Generated SemanticsNode must preserve promoted mixins…"). 원인은 보지 않았고, 위 비교에서 이 파일은 뺐다.

### 3-3. 시험을 CI에서 돌린다

워크플로는 [web-execution.yml](.github/workflows/web-execution.yml) 하나다. `Doroti/src/**`가 바뀌면 실행되지만 Web 계약과 Windows 소비 앱 게시만 확인한다. `Doroti.Scroll.Tests` · `Doroti.Skia.Rendering.Tests` · `Doroti.Riverpod.Tests` · `Doroti.Intl.Tests` · `Doroti.Localization.Tests`는 사람이 돌릴 때만 돈다. `Doroti/tests`의 시험 폴더 일곱 개(`Doroti.Tests`, `Doroti.Plugin.Tests` 등)에는 추적되는 파일이 없다.

- 다섯 프로젝트를 서로 독립된 job으로 만들어 동시에 돌린다. 저장소 규칙대로 20분 제한을 둔다.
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
| 1 | 3-3의 CI job | 다섯 시험 프로젝트가 PR에서 돈다 |
| 2 | 1-3 | 1절 표의 남은 항목 |
| 3 | 2-2 · 2-3 | 2절 표. 전후 할당을 이 문서에 기록 |
| 완료 | 1-1 · 1-2 · 1-4, 2-1, 3-1, 3-2의 1 · 2 | 각 절의 **[통과]** 항목 |
| 4 | 3-1에서 남은 파일 나누기 | 동작 변경 없음, 다섯 시험 통과 |
| 5 | 3-2의 3 · 4 · 5와 새로 찾은 결함 | 복원한 검증 통과, 분석기 위반 0(예외 11곳) |
| 6 | 2-4 · 2-5 | 실제 장면의 래스터 시간과 할당으로 채택 여부 결정 |
| 7 | 3-4 · 3-6 | 각 항목의 첫 측정 뒤 채택 · 기각과 수치를 기록 |

**정한 것(2026-12-22)**

- 3-1: 공개 `PathCommand` · `SceneCommand`는 호환 생성자 없이 바꾼다.
- 3-5: raw 키보드 API는 일단 두고, 현재 상황을 주석으로 남긴다.
