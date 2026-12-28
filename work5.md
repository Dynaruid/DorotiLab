# W5. null 글자, 확장 메서드의 기본값, 가져오기 접두사, 제품 enum의 빠진 멤버

2026-12-28 KST · 기준: 커밋 `ff683270`에 [work4.md의 5번](work4.md#이어서-고친-것)(enum 필드와 정적 멤버, 아직 커밋 전)을 더한 상태 · **완료**([4절](#4-결과), 뒤이어 고친 것은 [5절](#5-뒤이어-고친-것-같은-이름의-변수)). 1절은 수정 전에 확인한 내용이고, 링크는 지금 소스의 위치를 가리킨다

[work4.md에서 찾았지만 고치지 않은 것](work4.md#찾았지만-고치지-않은-것) 중 네 가지를 고친다. 앞의 셋은 Dart-to-C# 번역기의 문제이고 **번역 결과가 모두 진단 없이 `PASS`로 나온다.** 마지막 하나는 제품 소스에 빠진 멤버다.

| 항목 | 수정 전 | 고정 리비전의 Flutter 679개 파일에서 |
| --- | --- | --- |
| [W5.1](#w51-null을-글자로-바꾸기) `'$label'`의 값이 null | 빈 글자가 나온다. Dart는 `null`이다. | 문자열 속 식 2,785곳 중 392곳이 null일 수 있다. |
| [W5.2](#w52-확장-메서드의-기본값) 확장 메서드의 기본값 | 인자를 생략하면 예외가 나거나 null이 쓰인다. | 1곳(`_window_macos.dart`) |
| [W5.3](#w53-가져오기-접두사-뒤의-타입) `p.Foo.bar` | 컴파일되지 않는다. | 4개 파일의 18곳 |
| [W5.4](#w54-제품의-enum에-빠진-멤버) 제품 enum의 멤버 세 개 | 없다. | 제품 파일 2개 |

## 1. 확인한 것

항목마다 작은 Dart 파일을 만들어 지금의 번역기로 옮기고, 컴파일하고, 실행했다. 정답은 같은 파일을 `dart run`으로 실행해 얻었다.

### null 글자

null이 될 수 있는 식 19가지(지역 변수, `v.label`, `v?.next?.label`, `m[k]`, `f()`, `dynamic`, 타입 매개변수, `${null}` 등)가 모두 빈 글자를 냈다. `v ?? 'x'`와 null 검사를 거친 변수는 맞다. 원인은 [EmitStringInterpolation](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Expressions.cs#L2167)이 식을 `$"{…}"`에 그대로 넣는 것이다. C#은 그 자리의 null을 빈 글자로 바꾼다.

null을 글자로 바꾸는 다른 세 곳도 틀린다.

| Dart | Dart의 답 | 번역한 C# |
| --- | --- | --- |
| `v.toString()` (`Object? v`) | `null` | `RuntimeBinderException` |
| `v.toString()` (`int? v`) | `null` | 빈 글자 |
| `StringBuffer.write(null)`, `writeln(null)` | `null` | [빈 글자](Doroti/src/Doroti.Runtime/DartCoreAdapters.cs#L104) |
| `[null, 'a'].join(',')` | `null,a` | `,a` |

### 확장 메서드의 기본값

| 기본값 | 인자를 생략했을 때 |
| --- | --- |
| `const Duration(seconds: 1)`, `kGap`, `Pt.origin`, `const Pt(2)`, `const [1, 2]`, `const <String, int>{}` | `NullReferenceException` |
| `String name = kName` | 빈 글자 |
| `Pt? p = const Pt(2)` | null |
| `'z'`, `2`, `1.5` | 맞다 |

블록 본문과 `=>` 본문이 같다. [EmitExtension](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L7)만 기본값을 되살리지 않는다. 클래스의 메서드, 정적 메서드, 생성자, 최상위 함수, enum의 메서드는 되살린다.

### 가져오기 접두사

`import 'defs.dart' as p;`로 가져온 이름을 쓰는 방식마다 결과가 다르다.

| 쓰는 곳 | 수정 전 출력 | 원인 |
| --- | --- | --- |
| `p.Foo.bar`, `p.Foo.twice(4)`, `p.Size.small`, `case p.Size.small:` | `…Library.Foo.bar` | 가 |
| `p.Size.values` | `…Library.Size.Values` | 가, 마 |
| `p.topCount`, 함수 참조 `p.topAdd` | 가져오는 쪽의 클래스 `W5_prefixLibrary.topCount` | 나 |
| `p.topAdd(2)` | `W5_prefixLibrary.p.topAdd(2L)` | 다 |
| 기본값 `const p.Foo(12)`, `p.kDelay` | `p.CreateFoo(12)`, `p.kDelay` | 라 |
| 값으로 쓴 타입 `x.runtimeType == p.Foo` | `…Library.Foo` | 가, 마 |

- **가.** [접두사 뒤의 이름을 찾는 곳](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Invocations.cs#L365)이 쓰는 [FindDeclaration](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L4659)은 지금 번역하는 파일의 선언만 본다. 다른 파일의 `Foo`를 타입으로 알아보지 못해 최상위 변수처럼 출력한다.
- **나.** `NormalizeElementId`가 `file:`로 시작하는 ID의 라이브러리를 모두 가져오는 쪽으로 바꾼다. `package:`로 풀리는 Flutter 소스에서는 생기지 않고, 시험의 예제처럼 패키지로 풀리지 않는 소스에서 생긴다. 이 경우 '가'만 고쳐서는 `Foo`도 찾지 못한다.
- **다.** [접두사 뒤의 함수 호출](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L1033)은 `dart:` 라이브러리만 처리한다.
- **라.** 기본값은 글자로만 전달되고 [MapNonConstDefaultExpression](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Types.cs#L138)이 `p`를 클래스 이름으로 읽는다.
- **마.** `values`와 `typeof`로 바꾸는 규칙이 접두사가 없는 형태만 본다.

생성자(이름 있는 것, factory, 제네릭 포함), 타입 표기, `is`, `as`, 패턴, 상속, 생성자 참조, 기본값으로 쓴 enum 값과 정적 상수는 지금도 맞다.

**'가'는 고칠 방법까지 확인했다.** 저장소 밖의 사본에서 위 링크의 한 줄을 `_semanticIndex.FindDeclarationByCanonicalId(…)`로 바꾸자, 관련 Flutter 파일 17개 중 `_platform_io.dart` 7곳, `_platform_web.dart` 7곳, `_network_image_web.dart` 3곳이 `TargetPlatform.android`처럼 바르게 나왔고 다른 출력은 같았다. 남는 한 곳은 '다'에 해당하는 `isolates.dart`의 `isolates.compute(…)`다. 679개 전체로는 아직 비교하지 않았다.

### 제품의 enum

Flutter의 [KeyboardLockMode](Doroti/src/Doroti.Framework.Services/hardware_keyboard.cs#L40)에는 `logicalKey`와 `findLockByLogicalKey`가, [SelectionChangedCause](Doroti/src/Doroti.Framework.Services/text_input.cs#L596)에는 `scribble`이 있다. 제품에는 셋 다 없다. 제품은 `findLockByLogicalKey` 대신 [같은 일을 하는 `switch`](Doroti/src/Doroti.Framework.Services/hardware_keyboard.cs#L399)를 쓰고 있어서 지금 동작은 맞다. `scribble`은 Flutter에서도 `stylusHandwriting`의 옛 이름이며 사용 중단으로 표시돼 있다.

## 2. 작업 순서

번역기의 세 항목은 하나씩 고치고, 그때마다 [W5.5](#w55-검증)의 비교를 해서 달라진 줄이 그 항목 때문인지 확인한다. 각 항목은 시험부터 추가해 수정 전 번역기에서 실패하는 것을 먼저 본다.

### W5.1 null을 글자로 바꾸기

1. [DartRuntimePrimitives](Doroti/src/Doroti.Runtime/DartRuntimePrimitives.cs#L342)에 `Text(object? value) => value?.ToString() ?? "null"`을 추가한다.
2. 문자열 속 식의 Dart 타입이 `?`로 끝나거나 `dynamic`, `Null`, 타입 매개변수일 때만 감싼다. `String?`은 `{label ?? "null"}`, 나머지는 `{DartRuntimePrimitives.Text(…)}`로 출력한다. null이 될 수 없는 식은 지금과 글자까지 같게 둔다. null 검사를 거친 변수는 분석기가 이미 `String`으로 알려 주므로 따로 처리하지 않는다.
3. `toString()`도 받는 값의 타입이 위와 같으면 `Text`를 쓴다. `v?.toString()`의 결과는 `String?`이므로 2가 처리한다. Flutter에서 25곳이 해당한다.
4. [StringBuffer](Doroti/src/Doroti.Runtime/DartCoreAdapters.cs#L92)의 `write`와 `writeln`이 null을 `null`로 쓰게 한다. 인자 없는 `writeln()`은 줄바꿈만 써야 하므로 `writeln(null)`과 구분한다. 제품 소스는 이 클래스를 쓰지 않는다.
5. `join(',')`은 원소 타입이 null일 수 있을 때만 원소에 `Text`를 적용한다.

`Text`는 null만 다룬다. enum, bool, double의 글자는 [이번에 하지 않는다](#3-이번에-하지-않는-것).

### W5.2 확장 메서드의 기본값

1. `EmitExtension`에서 enum의 메서드와 같은 처리를 쓴다. 블록 본문은 [WithRestoredDefaults](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L319), `=>` 본문은 [WithParameterDefaults](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L2329)다. 새 규칙은 만들지 않는다.
2. 매개변수에 다시 대입하는 본문(`p = Pt(p.x + 1)`)과 콜백 안에서 매개변수를 읽는 본문을 시험에 넣는다.

### W5.3 가져오기 접두사 뒤의 타입

1. **가.** `EmitPrefixedIdentifier`의 [두](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Invocations.cs#L340) [곳](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Invocations.cs#L365)만 전체 선언에서 찾게 한다. `FindDeclaration` 자체는 다른 곳에서도 쓰므로 바꾸지 않는다. 타입 이름은 `MapStaticOwnerType`으로 출력한다. 그래야 `p.Box.made`처럼 제네릭 클래스의 정적 멤버도 컴파일된다.
2. **나.** `NormalizeElementId`도 `NormalizeGraphElementId`처럼 `file:` 경로를 실제 라이브러리로 바꾼다. 그 뒤에는 같은 문제를 이름으로 피해 가던 `EnumMemberId`의 조회가 필요 없어지므로 지운다.
3. **다.** 받는 쪽이 가져오기 접두사이고 호출 대상이 최상위 함수면 `QualifiedLibraryStaticClassName`과 함수 이름으로 출력한다.
4. **라.** 기본값의 글자에서 그 파일이 가져온 접두사를 먼저 떼고 실제 선언을 찾는다. 접두사 목록은 분석 결과의 `importDetails`에 있다. 지역 이름이나 클래스 이름과 헷갈리지 않도록 목록에 있는 접두사만 뗀다.
5. **마.** `p.Size.values`와 값으로 쓴 `p.Foo`를 접두사가 없을 때와 같은 코드로 보낸다.

### W5.4 제품의 enum에 빠진 멤버

제품의 다른 enum처럼 [`…Members` 클래스](packages/Doroti.Material/src/app.cs#L30)에 넣는다. 번역기도 같은 이름으로 출력하므로 나중에 가져오는 코드와 맞는다.

```csharp
public static class KeyboardLockModeMembers
{
    public static LogicalKeyboardKey logicalKey(this KeyboardLockMode value) => …;
    public static KeyboardLockMode? findLockByLogicalKey(LogicalKeyboardKey logicalKey) => …;
}

public static class SelectionChangedCauseMembers
{
    public const SelectionChangedCause scribble = SelectionChangedCause.stylusHandwriting;
}
```

1. `findLockByLogicalKey`는 Flutter처럼 `keyId`로 비교하고, 잠금 키가 아니면 null을 돌려준다.
2. `hardware_keyboard.cs`의 `switch`를 `KeyboardLockModeMembers.findLockByLogicalKey(…)` 호출로 바꿔 같은 표를 두 번 적지 않는다.
3. [ElementCases.cs](Doroti/tests/Doroti.Interaction.Tests/ElementCases.cs#L221)의 키보드 시험 옆에 추가한다. 세 값의 `logicalKey`와 역방향 조회, 다른 키의 null, Caps Lock을 두 번 눌렀을 때 `lockModesEnabled`가 켜졌다 꺼지는 것, `scribble`의 값을 확인한다.

### W5.5 검증

- **번역기 시험.** `null_text`, `extension_defaults`, `prefixed_names` 예제와 확인 코드를 [기존 예제](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/enum_fields.dart)와 같은 방식으로 추가한다. 1절의 표에 있는 형태를 모두 넣고, 답은 `dart run --enable-asserts`로 얻는다. 지금도 맞는 형태도 넣어 그대로인지 본다.
- **Flutter 679개 파일의 전후 비교.** 달라져야 하는 곳은 정해져 있다. 그 밖의 줄이 달라지면 원인을 찾는다. 진단은 지금과 같은 1,646건과 2,383건이어야 한다.

  | 항목 | 달라질 곳 |
  | --- | ---: |
  | W5.1 | 문자열 속 식 392곳(`?` 368, 타입 매개변수 21, `dynamic` 3), `toString()` 25곳, 원소가 null일 수 있는 `join` |
  | W5.2 | 1곳 |
  | W5.3 | 18곳 |

- **글자를 맞추는 보정 규칙.** [G53Compatibility](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.G53Compatibility.cs)의 규칙은 출력이 바뀌면 아무 말 없이 적용되지 않는다. W5.1이 바꾸는 줄이 가장 많으므로, 적용된 규칙의 목록을 전후로 비교한다.
- **제품.** W5.1의 1과 4는 `Doroti.Runtime`을, W5.4는 `Doroti.Framework.Services`를 바꾸므로 Interaction.Tests를 Release와 Debug로 실행한다.

저장소 루트에서 각 시험을 20분 제한으로 실행한다.

```powershell
git diff --check
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Release
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Debug
```

### 완료 기준

- [x] W5.1: null이 될 수 있는 식, `toString()`, `StringBuffer`, `join`이 Dart와 같은 글자를 낸다. null이 될 수 없는 식의 출력은 그대로다.
- [x] W5.2: 확장 메서드에서 인자를 생략해도 1절의 모든 기본값이 Dart와 같다.
- [x] W5.3: 1절의 표에 있는 모든 형태가 컴파일되고 Dart와 같은 답을 낸다. Flutter의 18곳이 바르게 나온다.
- [x] W5.4: 세 멤버가 있고, 제품이 `findLockByLogicalKey`를 쓰며, 새 시험이 Release와 Debug에서 통과한다.
- [x] 679개 파일의 차이가 위 표로 모두 설명되고, 진단 수와 보정 규칙의 적용 목록에 뜻하지 않은 변화가 없다.
- [x] 이 문서와 work4.md의 "찾았지만 고치지 않은 것"에 결과를 적었다.

## 3. 이번에 하지 않는 것

**제품 소스의 null 글자는 따로 정해야 한다.** 제품은 예전 번역 결과에서 출발했으므로 같은 문제가 있고, 번역기를 고쳐도 제품은 바뀌지 않는다. 프레임워크, Material, Cupertino에서 null이 들어갈 수 있다고 C# 컴파일러가 보는 문자열 속 식은 270곳이다. `toString` 105곳, 디버그 검사 74곳, 예외 문구 30곳, 디버그용 메서드 20곳, 그 밖 41곳이다. 예를 들어 [`_BlendedDecorationImage`의 글자](Doroti/src/Doroti.Framework.Painting/decoration_image.cs#L800)는 첫 값이 null일 때 `(null, …)`이 아니라 `(, …)`가 된다. 대부분 개발자가 읽는 글자여서 급하지 않고, 앞에서 null을 걸러 고칠 필요가 없는 곳도 섞여 있을 수 있다.

나머지는 번역기에서 함께 보였지만 네 항목과 원인이 다르다.

- **enum, bool, double의 글자.** Dart의 `Level.high`, `true`, `1.0`이 C#에서는 `high`, `True`, `1`이 된다.
- **nullable 매개변수에 null을 직접 넘길 때.** `{Pt? p = const Pt(2)}`에 `p: null`을 넘기면 Dart는 null을, C#은 기본값을 쓴다. 클래스의 메서드와 최상위 함수가 지금 그렇고, W5.2 뒤에는 확장 메서드도 같아진다.
- **지역 함수와 콜백의 기본값.** 기본값이 빠져서, 인자를 생략하는 호출이 컴파일되지 않는다.
- **확장의 다른 문제.** getter를 읽는 쪽에 괄호가 없다. 받는 값의 멤버를 이름만으로 쓰거나(`length`) 확장에 타입 매개변수가 있으면(`extension Gen<T> on List<T>`) 컴파일되지 않는다.
- **없는 호출.** `StringBuffer.writeAll(…)`과 인자 없는 `join()`은 컴파일되지 않는다.
- **소스 맵의 행 번호.** [work4.md](work4.md#찾았지만-고치지-않은-것)에 적은 그대로다.

작업하면서 새로 찾은 것이다. 모두 수정 전에도 같았고 첫 항목 말고는 고치지 않았다.

- **같은 이름의 변수.** [뒤이어 고쳤다](#5-뒤이어-고친-것-같은-이름의-변수).
- **`async` 확장 메서드와 enum 메서드.** `async`가 빠져서 `await`가 있는 본문이 컴파일되지 않는다.
- **제네릭 클래스 안의 문자열 `+`.** `a.toString() + b.toString()`이 `dynamic`으로 바뀌어 실행할 때 예외가 난다. Flutter 번역 결과에는 없다.
- **`T extends num?`.** `where T : struct`가 되어 null을 넣을 수 없다.
- **`typedef Maybe = String?`.** 타입의 별칭인데 `delegate`로 나온다.

## 4. 결과

2026-12-28에 네 항목을 모두 마쳤다. 번역기의 세 항목은 새 시험이 수정 전 번역기에서 실패하고 수정 뒤에 통과하는 것을 확인했다.

| 확인한 것 | 결과 |
| --- | --- |
| 번역기 시험 | 전체 통과. 예제 셋의 답은 모두 `dart run --enable-asserts`로 얻었다. |
| Interaction.Tests | Release와 Debug 모두 166개 중 166개 통과. [잠금 키](Doroti/tests/Doroti.Interaction.Tests/ElementCases.cs#L231) 하나와 [5절](#5-뒤이어-고친-것-같은-이름의-변수)의 다섯을 새로 더했다. |
| Flutter 679개 파일의 진단 | 1,646건과 2,383건으로 그대로다. |
| 보정 규칙 | 적용된 규칙과 횟수가 전후로 같다. |

| 항목 | Flutter 번역 결과에서 달라진 곳 |
| --- | --- |
| W5.1 | 111개 파일의 267줄. `Text(…)` 315곳, `?? "null"` 92곳, `join` 1곳이다. |
| W5.2 | `_window_macos.dart`의 1곳 |
| W5.3 | 예상한 18곳. `_window.dart`의 한 줄도 앞에 `global::…`이 붙었지만 가리키는 함수는 같다. |

W5.1의 숫자는 [W5.5](#w55-검증)에서 미리 센 392곳과 25곳에 그대로 맞지 않는다. null이 될 수 없는 상한이 있는 타입 매개변수 7곳은 바꿀 필요가 없었고, 생성자의 일부 assert는 전부터 출력되지 않으며, mixin의 본문은 여러 클래스에 복사되기 때문이다. 달라진 줄은 하나씩 이유를 확인했다.

**계획과 다르게 한 것**

- **W5.2의 `=>` 본문.** `WithParameterDefaults`는 콜백이 같은 이름의 매개변수를 쓰거나 본문이 매개변수에 대입하면 틀린 코드를 만들었다. 그래서 [확장과 enum이 함께 쓰는 코드](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L107)에서 클래스의 메서드처럼 블록 본문으로 바꾼다. enum 메서드의 같은 문제도 함께 없어졌다.
- **W5.3의 라.** 접두사를 떼면서 [이름이 무엇을 가리키는지도 기록한다](tools/Doroti.DartToCSharp/src/Core/Ir/CoreResolvedProgram.cs#L43). 그렇지 않으면 `p.kDelay`가 가져오는 파일의 `kDelay`로 바뀔 수 있다. [5절](#5-뒤이어-고친-것-같은-이름의-변수)에서 접두사가 없는 기본값에도 쓰게 했다.

**함께 고친 것**

- `p.topCount = 5`처럼 [접두사 뒤의 변수에 대입하는 것](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Invocations.cs#L407)도 컴파일된다.
- `StringBuffer.writeln`은 Windows에서도 Dart처럼 `\n`만 쓴다. 전에는 `\r\n`이었다.
- `_window.dart`의 `window_impl`만 따로 처리하던 코드는 '다'가 대신하므로 지웠다.
- W5.5의 명령에서 `-m:4 -nr:false`를 뺐다. `dotnet run`이 이 옵션을 시험 프로그램에 넘겨 "No case has that name."으로 끝난다.

## 5. 뒤이어 고친 것: 같은 이름의 변수

다른 파일이나 클래스에 같은 이름이 있으면 번역기가 엉뚱한 쪽을 가리켰다. 진단은 나오지 않는다. 제품은 전에 번역한 결과에서 시작했으므로 같은 잘못이 남아 있었다.

### 번역기

| 이름을 쓴 곳 | 수정 전 | 지금 |
| --- | --- | --- |
| 식 | 이름이 같은 최상위 변수 중 첫 번째 | [분석기가 준 id의 선언](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Expressions.cs#L1928) |
| 대입의 왼쪽. id가 없다. | 위와 같다. | Dart의 순서: 클래스의 멤버, 자기 라이브러리, 물려받은 멤버 |
| 매개변수의 기본값. 글자만 있다. | 지금 번역하는 파일의 변수, 없으면 하나뿐인 다른 파일의 것 | [기본값을 적은 곳에서 찾은 id](tools/Doroti.DartToCSharp/src/Core/Lowering/Dart/ImportedDefaults.cs#L57)의 선언 |

기본값의 id는 W5.3의 라에서 기록하던 라이브러리 목록을 대신한다. `super.foo`는 [기본값을 적은 부모 생성자](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Types.cs#L381)의 것을 쓴다.

Flutter 679개 파일에서는 31개 파일의 78줄이 달라졌다. 모든 식별자가 자기 id의 선언을 가리키는 것도 따로 기록해서 확인했다. 진단 수와 보정 규칙은 전과 같다. 새 시험(`same_names`)은 수정 전 번역기에서 실패하고 지금은 통과한다. 답은 `dart run --enable-asserts`로 얻었다.

### 제품

값이나 동작이 달랐던 여섯 가지다. 앞의 다섯은 수정 전 제품에서 실패하는 [시험](Doroti/tests/Doroti.Interaction.Tests/WidgetCases.cs#L374)이 있다. 마지막 것은 이 클래스를 상속한 세 인식기가 버튼 조건을 직접 넘기므로 겉으로 드러나지 않는다.

| 고친 곳 | 수정 전 | 지금(Flutter와 같다) |
| --- | --- | --- |
| [Material 드로어를 밀어서 닫는 속도](packages/Doroti.Material/src/drawer.cs#L444) | 700(바텀 시트의 값) | 365 |
| Cupertino 라디오의 테두리: [비활성](packages/Doroti.Cupertino/src/radio.cs#L389), [어두운 모드](packages/Doroti.Cupertino/src/radio.cs#L394) | 불투명도 13/255, 회색 50/255(체크박스의 값) | 불투명도 64/255, 검정 64/255 |
| [슬라이딩 세그먼트의 모서리](packages/Doroti.Cupertino/src/sliding_segmented_control.cs#L1303) | 14(대화 상자의 값) | 9 |
| [열린 컨텍스트 메뉴가 옆으로 끌리는 거리](packages/Doroti.Cupertino/src/context_menu.cs#L1390) | 최대 8(슬라이더의 값) | 최대 20 |
| [두 번 탭으로 인식하는 버튼](Doroti/src/Doroti.Framework.Gestures/multitap.cs#L114) | 모든 버튼(부모 클래스의 조건) | 주 버튼만 |
| [드래그로 인식하는 버튼의 기본값](Doroti/src/Doroti.Framework.Gestures/monodrag.cs#L67) | 모든 버튼(부모 클래스의 조건) | 주 버튼만 |

값이 같아서 동작에는 차이가 없던 6개 파일의 35곳과, 컴파일에서 빠져 있는 `_web_image_web.cs`의 2곳도 자기 것을 쓰게 했다. 제품에 남은 곳은 없다.

### 찾았지만 고치지 않은 것

시험을 만들다가 찾았다. 둘 다 컴파일되지 않으므로 조용히 틀리지는 않는다.

- **확장의 정적 멤버.** 출력되지 않는다.
- **파트 파일.** 따로 번역되어, 다른 파트의 함수와 `_` 이름을 찾지 못하는 경우가 있다.

둘 다 [6절](#6-뒤이어-고친-것-확장의-정적-멤버와-파트-파일)에서 고쳤다.

## 6. 뒤이어 고친 것: 확장의 정적 멤버와 파트 파일

5절에서 남겨 둔 두 가지다. 둘 다 진단 없이, 컴파일되지 않는 C#이 나왔다.

### 확장의 정적 멤버

| Dart | 수정 전 | 지금 |
| --- | --- | --- |
| 정적 필드 | 출력되지 않는다. | [확장의 클래스 `XExtension`의 정적 필드](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L40). `const`는 C#의 `const`가 된다. |
| 정적 메서드, getter, setter | `this` 매개변수가 붙은 확장 메서드 | [정적 멤버](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L50) |
| 정적 멤버를 쓰는 곳 | 없는 클래스 `X`를 가리키거나 이름만 쓴다. | [`XExtension.이름`](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L322). 다른 프로젝트의 확장이면 앞에 `global::…`이 붙는다. |
| 이름 없는 확장의 멤버 id | `라이브러리#멤버`. 최상위 선언의 id와 모양이 같다. | [`라이브러리#<unnamed-extension>.멤버`](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart#L873) |

enum의 정적 멤버(`XMembers`)를 다루던 코드를 확장도 쓴다. 그래서 다른 정적 필드를 가리키는 초기값, 매개변수의 기본값, 인스턴스 메서드 안에서 쓰는 것도 enum과 같은 길로 간다.

### 파트 파일

파트의 선언 id는 manifest에 적은 파트의 이름으로 만들었고, 그 선언을 쓰는 곳의 id는 분석기가 준 라이브러리의 이름으로 되어 있었다. 둘이 달라서 찾지 못했다. 이제 [파트의 선언은 파트가 속한 라이브러리의 것](tools/Doroti.DartToCSharp/src/Application/CompilerPipeline.cs#L689)이다.

| 무엇 | 수정 전 | 지금 |
| --- | --- | --- |
| 선언 id, 비공개 타입의 접미사, 최상위 멤버의 클래스 | 파트마다 자기 이름(`__parts_a`, `Parts_aLibrary`) | 라이브러리의 이름(`__parts`, `PartsLibrary`). 클래스는 `partial`이라 파일마다 나누어 적는다. |
| 같은 라이브러리의 다른 파일에 있는 선언 | 찾지 못한다. | [찾는다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.cs#L18). 클래스 안에서 부르는 함수 앞의 `XLibrary.`, typedef, 부모 클래스가 여기에 걸린다. |
| getter와 setter가 다른 파일에 있을 때 | 파일마다 따로 나온다. | [getter가 있는 파일에 속성 하나](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L3651) |
| 라이브러리 파일의 import와 접두사 | 파트의 매개변수 기본값에서는 접두사 뒤의 이름을 찾지 못한다. | [파트에서도 쓴다](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart#L290). |

파일 하나에 묶인 보정 규칙과 진단의 `library`는 전처럼 [파트 자신의 이름](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.cs#L43)을 본다.

### 검증

| 확인한 것 | 결과 |
| --- | --- |
| 새 시험 `extension_statics`(40개) | 수정 전 번역기에서는 컴파일 오류 131개, 지금은 통과한다. |
| 새 시험 `parts`(40개) | 수정 전 번역기에서는 컴파일 오류 86개, 지금은 통과한다. |
| 번역기 시험 전체 | PASS 26줄 |
| Flutter 679개 파일의 진단 | 1,646건과 2,383건으로 그대로다. 파트에서 나온 5건은 `canonicalElementId`의 라이브러리 이름만 바뀌었다. |
| Flutter 번역 결과 | 5개 파일이 달라졌다. 아래에 적는다. |
| 보정 규칙 | 프레임워크는 전후로 같다. 디자인은 아래에 적는다. |

시험의 답은 `dart run --enable-asserts`로 얻었다. Flutter에서 달라진 줄은 모두 읽었다.

| Flutter 파일 | 달라진 곳 |
| --- | --- |
| `_html_element_view_io.dart`, `_html_element_view_web.dart`, `_window_macos.dart`, `_window_win32.dart` | 확장의 정적 메서드 5개에서 `this` 매개변수가 빠지고, 호출 3곳이 `…Extension.`을 가리킨다. 8줄이고, 메서드 뒤에 빈 줄이 4개 생겼다. 이 줄들은 제품에 없다. `_window_*`는 제품에 파일이 없고 `_html_element_view_*`는 제품이 손으로 쓴 파일이다. |
| `animated_icons/animated_icons.dart`(파트) | 17줄. 필드 앞에 `this.`가 붙은 것뿐이다. 필드의 id가 선언과 맞게 되어 다른 파일과 같아졌다. |

디자인의 보정 규칙은 파트 때문에 셋이 달라졌다. 나온 결과는 위의 `this.`를 빼면 전과 같다.

- `_interpolate` 규칙 5개는 [찾는 글자에 `this.`를 넣었다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.G53Compatibility.cs#L1342).
- 데이터 파트의 클래스 이름과 `…_gLibrary.__`를 `Animated_iconsLibrary`로 바꾸던 규칙 2개는 지웠다. 번역기가 처음부터 그렇게 쓴다.
- `_AnimatedIconData__…`를 제품의 이름으로 바꾸는 규칙은 15개가 아니라 16개 파일에 적용된다. 번역기가 쓰는 접미사가 `__animated_icons`가 되었기 때문이다.

함께 나오는 보고서에서는 파트의 선언 id가 라이브러리의 이름으로 바뀌고 파트의 import 목록이 채워졌다. 프로젝트 나누기와 의존 관계, 선언과 멤버의 수는 그대로다.

### 찾았지만 고치지 않은 것

시험을 만들다가 찾았다. 앞의 셋은 컴파일되지 않으므로 조용히 틀리지는 않는다. 넷 다 7절에서 고쳤다.

- **공개 함수의 비공개 타입.** 최상위 공개 함수의 매개변수나 반환 타입이 `_` 타입이면 C#이 받지 않는다(CS0051).
- **이름 없는 확장이 둘 이상인 라이브러리.** 두 확장의 클래스 이름과 id가 같다(CS0101). Flutter에는 `platform_view.dart`에 하나뿐이다.
- **확장의 제네릭 인스턴스 메서드.** 타입 매개변수가 출력되지 않는다(CS0246). 정적 메서드는 된다.
- **출력 파일 이름이 같은 두 입력.** `material/animated_icons.dart`와 그 파트 `material/animated_icons/animated_icons.dart`는 둘 다 `Material/animated_icons.g.cs`에 쓴다. 앞의 파일에는 선언이 없어서 잃는 것은 없다.

## 7. 뒤이어 고친 것: 6절에서 남긴 네 가지

6절 끝의 네 가지다. 시험을 만들다가 같은 자리에서 더 찾은 것도 함께 고쳤다. 모두 진단 없이, 컴파일되지 않는 C#이 나오던 것이다.

### 공개 선언이 쓰는 비공개 타입

Dart는 공개 선언이 `_` 타입을 받거나 돌려주는 것을 막지 않는다. C#은 막는다. 전에는 공개 클래스, enum, 확장의 멤버나 부모가 쓰는 비공개 타입만 `public`으로 냈다. 이제 [선언 자신의 서명에 나오는 타입](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkSemanticIndex.cs#L351)도 [`public`이 된다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Symbols.cs#L257).

| 비공개 타입을 쓰는 곳 | 수정 전 |
| --- | --- |
| 최상위 공개 함수의 매개변수와 반환 타입 | CS0050, CS0051 |
| 최상위 공개 변수, getter, setter | CS0052, CS0053 |
| 공개 typedef | CS0059 |
| 공개 확장이 붙는 타입(`extension E on _T`) | CS0051 |
| 공개 함수, 클래스, 메서드의 타입 매개변수 한계(`<T extends _T>`) | CS0703 |

`List<_T>`, `_T?`, `Future<_T?>`, 함수 타입, 레코드 안에 있어도 같다. 그렇게 `public`이 된 타입의 멤버가 쓰는 비공개 타입도 따라서 `public`이 된다. 이름은 전처럼 `_T__파일`이다.

최상위 setter에서 둘을 더 고쳤다.

| Dart | 수정 전 | 지금 |
| --- | --- | --- |
| getter 없이 setter만 있는 최상위 선언 | 속성의 타입이 `void`다(CS0547). | [매개변수의 타입](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L3793) |
| 매개변수의 이름이 `value`가 아닌 최상위 setter | 본문이 없는 이름을 읽는다(CS0103). | [본문 앞에 `var 이름 = value;`](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L3533) |

### 확장

| Dart | 수정 전 | 지금 |
| --- | --- | --- |
| 이름 없는 확장이 둘 이상인 라이브러리 | 클래스 이름과 멤버 id가 같다(CS0101). | [둘째부터 `<unnamed-extension-2>`](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart#L956)처럼 번호가 붙는다. 첫째의 이름은 전과 같다. |
| 제네릭 인스턴스 메서드(`T pick<T>(T a, T b)`) | 타입 매개변수가 빠진다(CS0246). | [적는다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L205). `extends`도 `where`로 적는다. enum의 메서드도 같다. |
| 타입 매개변수가 있는 확장(`extension E<T> on List<T>`) | `T`가 빠진다(CS0246). | 확장의 매개변수를 앞에, 메서드의 것을 뒤에 적는다: `m<T, R>(this List<T> value, …)`. |
| 그런 확장의 멤버를 타입 인수와 함께 부를 때(`list.count<int>()`) | — | C#은 전부 적거나 전부 빼야 한다. [받는 쪽의 타입에서 확장의 인수를 읽어](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart#L888) [앞에 적는다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L932): `list.count<object, long>()`. |
| 확장 안에서 `this` 없이 쓰는 대상 타입의 멤버(`x`, `sum()`, `x += d`) | 이름만 쓴다(CS0103). | [`value.x`](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L235). [대입](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L348)은 트리에 id가 없어서 이름으로 찾는다. 매개변수나 지역 변수가 같은 이름이면 그쪽이다. |
| 클래스나 enum 안에서 `this` 없이 쓰는 확장의 멤버 | 메서드는 이름만 쓰고(CS0103), getter는 `dynamic`으로 읽어 실행할 때 찾지 못한다. | `this.m()`, enum에서는 `value.m()` |
| 확장의 인스턴스 getter | 속성처럼 읽는다. C#에서는 메서드라서 컴파일되지 않는다. | [호출이다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L394): `a.g()` |

분석기는 이제 [확장이 붙는 타입과 확장의 타입 매개변수](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart#L827)도 넘긴다.

### 출력 파일 이름

출력 이름은 입력 파일의 이름만으로 정했다. 이제 [같은 이름이 되는 입력끼리는 서로 다른 폴더를 이름 앞에 남긴다](tools/Doroti.DartToCSharp/src/Application/CompilerPipeline.cs#L1443). 겹치지 않는 입력의 이름은 전과 같다.

| 입력 | 수정 전 | 지금 |
| --- | --- | --- |
| `material/animated_icons.dart` | `Material/animated_icons.g.cs` | 같다 |
| `material/animated_icons/animated_icons.dart` | `Material/animated_icons.g.cs` | `Material/animated_icons/animated_icons.g.cs` |

전에는 둘이 같은 파일에 썼고 늦게 쓴 쪽만 남았다. Flutter에서는 파트가, 시험에서는 라이브러리 파일이 남았다. 프로젝트 파일의 [`Compile Remove`](tools/Doroti.DartToCSharp/src/Application/FrameworkProjectGraph.cs#L171)도 폴더를 포함한 경로를 쓴다.

### 검증

| 확인한 것 | 결과 |
| --- | --- |
| 새 시험 `exposed_types`(23개) | 수정 전 번역기에서는 컴파일 오류 25개, 지금은 통과한다. |
| 새 시험 `extension_shapes`(18개) | 수정 전 번역기에서는 컴파일 오류 132개, 지금은 통과한다. |
| 시험 `parts`에 넣은 파트 `parts/parts.dart`(42개) | 수정 전 번역기에서는 출력이 5개뿐이고 컴파일 오류 7개, 지금은 6개이고 통과한다. |
| 번역기 시험 전체 | PASS 29줄 |
| Flutter 679개 파일의 진단 | 1,646건과 2,383건으로 그대로다. |
| Flutter 번역 결과 | 프레임워크 4개 파일의 8줄, 디자인은 파일 하나가 둘로 나뉘었다. 아래에 적는다. |
| 보정 규칙 | 적용된 규칙의 목록이 전후로 같다. |

"수정 전"은 6절까지 고친 번역기다. 시험의 답은 `dart run --enable-asserts`로 얻었다. Flutter에서 달라진 줄은 모두 읽었다.

| Flutter 파일 | 달라진 곳 |
| --- | --- |
| `_html_element_view_web.dart` | 5줄. 확장 안에서 읽는 `viewType`, `hitTestBehavior`, `creationParams`, `onPlatformViewCreated` 앞에 `((HtmlElementView)value).`가 붙었다. |
| `_window_macos.dart`, `_window_win32.dart` | 3줄. `cast<Uint8>()`와 `codeUnits`가 `value.cast<Uint8>()`, `value.codeUnits`가 되었다. |
| `platform_view.dart` | 1줄. 이름 없는 확장 안의 `dispose()`가 `value.dispose()`가 되었다. |
| `animated_icons.dart`와 그 파트 | 파트의 출력이 `Material/animated_icons/`로 갔고 내용은 전의 파일과 같다. 라이브러리 파일은 선언이 없어서 머리말만 있는 16줄이 나온다. |

앞의 네 파일에서 달라진 줄은 제품에 없다. `_window_*`는 제품에 파일이 없고, 나머지 둘은 제품이 손으로 쓴 파일이다(`platform_view.cs`의 `PlatformViewDisposal`). 비공개 타입이 새로 `public`이 된 곳은 Flutter에 없다. 함께 나오는 보고서에서는 위 파일들의 해시와 파트의 출력 경로, 확장 8개의 `type`과 `typeParameters`만 달라졌다.

### 시험 중에 찾아 뒤이어 고친 것

확장에만 있는 문제는 셋째뿐이다. 아래는 수정 전 증상이고, [8절](#8-제네릭-호출과-확장-setter-라이브러리-이름)에서 다섯 가지를 고쳤다.

- **제네릭 메서드에 넘기는 클로저.** 매개변수의 타입에 메서드의 타입 매개변수가 있으면(`Map<K, T> keyed<K>(K Function(T) key)`) 클로저를 `Func<string, K>`로 바꾸어 적는다(CS0246). 클래스의 메서드도 확장의 메서드도 그렇다. 최상위 함수는 된다.
- **`num`으로 바꾸기.** `value as R`에 `R`이 `num`이면 `(double)(object)1L`이 되어 실행할 때 예외가 난다. 컴파일은 된다.
- **확장의 인스턴스 setter.** 메서드로 나오는데 쓰는 곳은 `a.x = v` 그대로다(CS1656).
- **타입 인수를 쓰지 않은 생성자.** `Box(['a'])`가 `new Box<object>(…)`가 된다. 컴파일되고 값도 같지만 `is Box<String>`의 답이 다르다.
- **이름이 같은 두 라이브러리.** 폴더만 다른 두 파일이 서로 다른 라이브러리이면 `XLibrary`와 비공개 타입의 접미사가 같다. 출력 파일은 이제 나뉜다.

## 8. 제네릭 호출과 확장 setter, 라이브러리 이름

| 항목 | 바꾼 곳과 확인한 동작 |
| --- | --- |
| 제네릭 메서드에 넘기는 클로저 | [분석기](tools/Doroti.DartToCSharp/analyzer/lib/src/extractor.dart)가 호출에서 타입 인수를 적용한 뒤의 매개변수 타입을 넘긴다. 클래스와 확장 모두 `keyed<int>((s) => s.length)`의 콜백이 `Func<string, long>`이다. 타입 인수를 생략한 호출과 이름 있는 인자도 확인했다. |
| `as num`과 `as R` | `num`과 `double` 모두 C#에서 `double`이므로 [타입 인수가 캐스트까지 전달되는 경로](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/NumericCastIndex.cs)에만 선택적 `bool` 인자를 추가한다. [DartNumeric.Cast](Doroti/src/Doroti.Runtime/DartNumeric.cs)는 `num`일 때만 정수를 받아들인다. `int as double`, `double as int`, 문자열이나 불리언의 `as num`은 실패한다. |
| 확장의 인스턴스 setter | [C# 14 확장 속성](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs)으로 출력한다. 같은 이름의 getter가 있으면 합친다. 대입식의 값, `+=`, 후위 `++`, 받는 식이 한 번만 실행되는 것을 확인했다. getter만 있으면 이전과 같이 메서드다. |
| 타입 인수를 생략한 생성자 | [생성자 호출](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs)에 분석기가 추론한 타입을 쓴다. `Object`로 받은 뒤 `is Box<String>`을 검사하면 `Box(['a'])`와 `Box.named(['a'])`는 참이고 `Box<Object>(['a'])`는 거짓이다. |
| 같은 이름의 라이브러리 | [같은 출력 네임스페이스 안에서](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkSemanticIndex.cs) 라이브러리 URI 순으로 이름을 정한다. 예제의 두 `x.dart`는 `XLibrary`와 `X__lib2Library`, 비공개 타입은 `_Entry__x`와 `_Entry__x__lib2`가 된다. 파트는 소속 라이브러리 이름을 공유한다. |

새 [Dart 예제](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/resolved_calls.dart)를 `dart run --enable-asserts`로 실행해 얻은 결과와 [생성된 C#의 실행 결과](tools/Doroti.DartToCSharp.Tests/fixtures/ResolvedCallsChecks.cs)를 비교했다. 같은 이름의 두 파일이 각자 비공개 카운터를 따로 유지하는지까지 23건이 통과했다. 번역기 Release 시험 전체도 통과했다(PASS 30줄). 분석기와 새 Dart 파일의 `dart analyze`, `git diff --check`도 통과했다.

Interaction.Tests는 Release와 Debug에서 각각 166건 모두 통과했다. Release 첫 실행에서는 더블 탭 2건이 실패했고, 같은 바이너리를 단독으로 다시 실행했을 때 통과했다. 7절의 Flutter 679개 파일 비교는 이번에 다시 실행하지 않았다.
