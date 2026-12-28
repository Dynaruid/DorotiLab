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
