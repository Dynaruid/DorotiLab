# W4. `return` 직후의 불필요한 `throw` 제거

2026-12-28 KST · 기준 커밋 `a12694c9dbc4` · **제거와 번역기 수정 완료** · [결과](#4-결과)

**약 3,400곳이라는 말은 한 줄짜리 `return` 다음 줄에 한 줄짜리 `Control flow…` 예외가 있는 경우와 맞는다. 정확히 3,382곳이다.** 줄바꿈과 관계없이 같은 블록의 바로 앞 문장이 `return`인 `throw`를 세면 **531개 파일에 6,522곳**이다. 이 6,522개 문장을 제거했고, 번역기도 고쳐 새로 가져오는 코드에 같은 중복이 생기지 않는다. 1–3절은 작업 전에 적은 것이고 수치도 변경 전 값이다. 링크의 행 번호만 변경 뒤의 위치로 고쳤다.

## 1. 확인한 수치

Git이 추적하는 C# 파일 1,539개를 Roslyn 5.9.0으로 읽었다. C# 14 구문 트리에서 예외 문구와 무관하게 같은 문장 목록의 `ReturnStatementSyntax` 바로 다음에 오는 `ThrowStatementSyntax`를 찾았다. 결과는 모두 메서드·지역 함수·람다 본문의 마지막 두 문장이었고, 예외 형식은 모두 `InvalidOperationException`이었다.

대상 531개 파일에는 구문 오류와 조건부 컴파일 분기(`#if`)가 없다. 별도로 플랫폼 기호 없이 읽은 MAUI 소스 4개와 치환 전 앱 템플릿 1개에서 구문 진단이 나왔다. 이 5개 파일에는 아래 두 예외 문구가 없다.

| 앞 문장과 예외 형식 | 건수 | 실제 코드 |
| --- | ---: | --- |
| 한 줄 `return`과 한 줄 `Control flow…` | 3,382 | [ObjectKey.ToString](Doroti/src/Doroti.Framework.Widgets/framework.cs#L67) |
| 여러 줄 `return`과 한 줄 `Control flow…` | 2,159 | [Cupertino 활동 표시기의 build](packages/Doroti.Cupertino/src/activity_indicator.cs#L135) |
| 지역 함수의 세 줄짜리 `Control flow…` | 120 | [Curve2D.generateSamples 안의 isFlat](Doroti/src/Doroti.Framework.Animation/curves.cs#L322) |
| 람다의 `Callback…` | 861 | [ActionsLibrary._getParent 안의 콜백](Doroti/src/Doroti.Framework.Widgets/actions.cs#L12) |
| **합계** | **6,522** | **한 줄짜리 예외 5,802개와 세 줄짜리 예외 720개** |

[work3.md의 5,941곳](work3.md#L398)은 이전 기록이다. 그 문서의 기준 커밋 `c5da82d6`에서 제품 소스의 `Control flow…` 문구 전체는 5,942개였다. 당시 5,941개의 집계 조건은 확인되지 않았다. 이번에는 두 문구를 각각 구문으로 분류했다.

| 예외에 전달한 문자열 | 전체 | `return` 직후에 있어 제거 | 그 밖의 위치에 있어 유지 |
| --- | ---: | ---: | ---: |
| `Control flow completed without returning a value.` | 5,904 | 5,661 | 243 |
| `Callback completed without returning a value.` | 901 | 861 | 40 |
| **합계** | **6,805** | **6,522** | **283** |

**메모리에서만 삭제를 모의했다.** 7,962줄을 제외하고 다시 파싱했을 때 대상 파일 531개 모두 구문 오류가 없었다. 삭제한 문장 외의 토큰은 종류·텍스트·순서가 같았고 같은 규칙을 다시 적용하면 0건이었다. 제품 파일은 쓰지 않았고 빌드·실행 시험과 IL 비교는 하지 않았다. 목적은 소스 가독성과 유지보수성 개선이다.

## 2. 제거할 문장과 남길 문장

아래 예에서 `return`이 값을 돌려주면 함수가 끝나고, 반환식 평가 중에 예외가 나면 예외 처리 경로로 넘어간다. 어느 경우에도 다음 `throw`에 도달하지 않는다. [curves.cs](Doroti/src/Doroti.Framework.Animation/curves.cs#L12)의 예다.

```diff
         return transformInternal(t);
-        throw new InvalidOperationException("Control flow completed without returning a value.");
```

- **제거 조건**은 같은 `BlockSyntax.Statements`의 끝 두 문장이 순서대로 `return`, `throw`이고, 뒤 문장이 위 표의 문자열 리터럴 하나만 받는 `throw new InvalidOperationException(…);`인 것이다. 중첩된 콜백은 자체 블록에서 판정한다.
- **실행 가능한 예외는 보존한다.** [createTicker](packages/Doroti.Cupertino/src/activity_indicator.cs#L154)에서 `if (_ticker is null)` 안의 `return true;` 뒤에 보이는 예외는 디버그 검사에서 이미 티커가 있으면 발생한다. 바깥 블록의 앞 문장은 `if`다. `?? throw`, `default: throw`, 레이블이 붙은 문장, 재던지기, `return default!;`도 건드리지 않는다.
- **나머지 283곳은 별도 판단이 필요하다.** 앞 문장이 `switch` 123곳, `if` 95곳, `throw` 48곳, `try` 14곳, 그 외 3곳이다. [switch 뒤의 예외](packages/Doroti.Icons.Material/src/icons.cs#L14)나 [다른 throw 뒤의 예외](Doroti/src/Doroti.Framework.Animation/curves.cs#L18)까지 이번에 넓히지 않는다. [base.noSuchMethod 호출 뒤](Doroti/src/Doroti.Framework.Widgets/widget_inspector.cs#L298)처럼 C#에서 반환 경로를 완결하려면 끝 문장이 필요한 경우도 있다.

## 3. 작업 순서

### W4.1 제품 소스 정리

[제품 소스 유지보수 원칙](Doroti/README.ko.md#L242)에 따라 현재 C#을 직접 수정한다. Flutter 전체를 다시 번역해 덮어쓰지 않는다.

| 작업 단위 | 파일 | 제거할 문장 |
| --- | ---: | ---: |
| `Doroti/src/Doroti.Framework.*` 중 Widgets 외 8개 프로젝트 | 159 | 1,861 |
| `Doroti/src/Doroti.Framework.Widgets` | 157 | 2,231 |
| `packages/Doroti.Material/src` | 168 | 1,840 |
| `packages/Doroti.Cupertino/src` | 47 | 590 |
| **합계** | **531** | **6,522** |

1. 아래 집계를 다시 실행해 파일·행·종류를 고정한다. 기준 커밋과 차이가 있으면 바뀐 곳의 문장 구조를 다시 본다. 건수에 맞추려고 다른 예외를 추가하지 않는다.
2. Roslyn으로 각 예외의 첫 줄 시작부터 마지막 줄의 개행까지 범위를 구한다. 주석·지시문·다른 코드가 섞인 곳은 자동 삭제하지 않는다. 파일별로 겹치지 않는 범위를 한 번에 적용하고 인코딩과 줄바꿈을 보존한다. 파일 전체 포맷은 생략한다.
3. 제품 변경분은 삭제만 있어야 한다. 원본에서 대상 토큰을 뺀 결과와 새 구문 트리의 토큰을 대조한 뒤 재집계한다. 번역기와 시험 변경은 별도 차이로 검토한다.

[Painting](Doroti/src/Doroti.Framework.Painting/Doroti.Framework.Painting.csproj#L20)과 [Widgets](Doroti/src/Doroti.Framework.Widgets/Doroti.Framework.Widgets.csproj#L22)의 `Compile Remove` 대상 중 4개 파일에도 23곳이 있다. 위 합계에는 `_network_image_web.cs` 9곳, `_web_image_info_web.cs` 2곳, `_platform_selectable_region_context_menu_web.cs` 3곳, `_web_image_web.cs` 9곳을 포함했다. 이 네 파일은 구문과 차이로 확인한다. 나머지는 527개 파일, 6,499곳이다. 프로젝트의 빌드 포함 설정은 유지한다.

### W4.2 번역기에서 재발 방지

Dart-to-C# 번역기는 선택적으로 소스를 가져올 때 사용한다. [EndOfBody](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L586)는 반환형에 따라 `return default!;` 또는 예외를 만든다. 일부 호출부는 본문이 이미 `return`으로 끝나도 이를 덧붙인다. [콜백 생성 경로](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L4110)도 결과 형식을 보고 별도의 예외를 붙인다.

1. [번역기 시험](tools/Doroti.DartToCSharp.Tests/Program.cs#L109)에 출력 구문 트리 검사를 추가한다. [메서드](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L2780)·[최상위 함수](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L3941)·[확장](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L109)·[enum](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L474)·[지역 함수](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L2178)·중첩 람다에 각각 명시적 반환 예제를 넣고 수정 전 중복이 재현되는 경로를 기록한다.
2. **현재 본문에 직접 출력한 마지막 문장이 무조건 반환일 때만** 뒤의 보충 예외 생성을 건너뛴다. 식 본문을 `return 식;`으로 출력하는 경우도 포함한다. [이미 마지막 문장을 확인하는 람다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L2842)는 기존 동작을 유지한다.
3. [소스 맵 계산](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.cs#L208) 전에 처리한다. 출력 문자열을 일괄 치환하거나 `EndOfBody` 자체를 없애지 않는다. [기존 FallThrough 시험](tools/Doroti.DartToCSharp.Tests/fixtures/LostValuesChecks.cs#L40)으로 nullable·dynamic·async의 암묵적 반환과 `switch`를 확인한다. 조건부 반환만 있는 본문과 안쪽 람다만 반환하는 본문은 바깥의 필요한 끝 문장이 유지되는지 검사한다.

### W4.3 검증과 완료 기준

저장소 루트에서 각 시험을 20분 제한으로 실행한다. [Interaction.Tests](Doroti/tests/Doroti.Interaction.Tests/README.md#L1)는 두 디자인 패키지와 프레임워크를 함께 빌드하며 Debug에서만 켜지는 assertion도 검사한다. 번역기 시험에는 [Dart SDK](tools/Doroti.DartToCSharp/README.ko.md#L56)가 필요하다.

```powershell
git diff --check
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Release -m:4 -nr:false
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Debug -m:4 -nr:false
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
```

- [x] 기준 커밋에서 제품 531개 파일의 6,522곳을 제거했다. 재집계 0건이며 나머지 283곳과 대상 밖의 코드·주석은 그대로다.
- [x] 새 번역 결과에도 직접 반환 직후의 두 예외가 없다. 조건부 경로, 반환값, 병렬·직렬 출력 일치 검사를 통과했다.
- [x] 제품 Debug·Release와 번역기 시험 결과를 각각 기록했다. 빌드 제외 파일의 정적 검토와 실제 시험 결과를 구분했다.

## 4. 결과

2026-12-28에 [W4.1](#w41-제품-소스-정리)–[W4.3](#w43-검증과-완료-기준)을 모두 마쳤다. 그때 찾은 번역기 문제도 [이어서 고쳤다](#이어서-고친-것).

| 확인한 것 | 결과 |
| --- | --- |
| 제품 변경분 | 531개 파일에서 7,962줄 삭제, 추가 0줄. 단위별 파일과 문장 수가 W4.1의 표와 같다. |
| 원본에서 대상만 뺀 것과 토큰·주석 대조 | 531개 파일, 2,117,599개 토큰이 모두 일치하고 구문 오류가 없다. 빌드에서 빠지는 네 파일의 23곳은 이 대조로만 확인했다. |
| 재집계 | 대상 0곳. 남은 예외는 283곳이고 앞 문장의 분포도 2절과 같다. |
| Interaction.Tests | Release와 Debug 모두 160개 중 160개 통과. 두 빌드 모두 경고와 오류가 없다. |
| 변경 전후 IL(어셈블리 20개) | Release는 메서드 85,281개의 본문이 모두 같다. Debug는 94,564개의 명령이 모두 같고, 4개에서 `Debug.Assert`의 실패 메시지에 담기는 조건식 글자만 지운 문장만큼 짧아졌다. |
| 번역기 시험 | 전체 통과. 새 시험은 수정 전 번역기에서 17개 본문을 지목하며 실패했다. |
| Flutter 소스 679개 번역(고정 리비전, 수정 전후 비교) | `return` 직후의 예외 5,665곳이 모두 사라졌다. 그 밖의 출력은 글자까지 같다. |

**번역기에서 고친 것.** [EndsWithReturn](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L603)이 본문의 마지막 문장을 보고, `return`이면 [EndOfBody](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L586)를 부르는 곳과 [콜백 경로](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L4110)가 끝 문장을 붙이지 않는다. 중첩 블록은 중괄호 없이 풀려 출력되므로 그 안의 마지막 문장까지 본다. 수정 전 중복은 메서드, 최상위 함수, 확장, enum, 지역 함수(블록과 `=>`), 콜백, 중첩 콜백에서 모두 재현됐다. 예제는 [end_of_body.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/end_of_body.dart)에 있다.

### 이어서 고친 것

처음에는 2절에서 정한 대로 예외만 다뤘다. 아래는 모두 번역기만 고쳤고 제품 소스에는 해당하는 곳이 없다.

1. **`return` 직후의 `return default!;`.** nullable이나 dynamic을 반환하는 본문과 모든 getter에 붙던 것이다. 이제 예외와 같은 조건으로 붙이지 않는다. 위 679개 파일의 번역 결과에서 1,618곳이 모두 사라졌고 그 밖의 출력은 글자까지 같다. [routes.dart의 보정 규칙](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.G53Compatibility.cs#L3126)은 지워진 문장까지 포함해 글자를 맞추고 있어서 함께 고쳤다. 이 규칙이 빠지면 `popDisposition`이 자기 자신을 끝없이 부른다.
2. **enum과 확장 메서드의 `value`와 `index`.** C#에서는 `this`가 `value`라는 매개변수가 된다.
   - 메서드나 그 안의 콜백 · 지역 함수에 `value`라는 매개변수가 있거나 지역 함수 이름이 `value`이면, [수신자 이름](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L132)을 `__this`로 바꾼다. 콜백에서는 컴파일이 되면서 `this` 대신 콜백의 `value`를 읽을 수도 있었다.
   - 한정자 없는 `index`는 [분석기가 준 ID로 구분해](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Expressions.cs#L1482) `this.index`와 같은 코드로 바꾼다. enum에 붙인 확장에서도 동작한다.
   - `name`도 같은 방식으로 구분한다. 전에는 이름만 비교해서, `name`이라는 매개변수를 읽어도 enum 값의 이름이 나왔다.
3. **enum이 자기 값과 getter를 그대로 쓸 때.** 둘 다 [위와 같은 곳에서 ID로 구분한다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Expressions.cs#L1473).
   - 상수는 어느 멤버에서든 `Level.low`가 된다. 전에는 getter에서만 그랬다. `values`와 매개변수의 기본값(`{Level other = high}`)도 같다. 기본값은 전에 `null`이 되어 호출할 때 예외가 났다.
   - getter는 `this.weight`와 같은 호출 `LevelMembers.weight(value)`가 된다. 전에는 괄호가 빠졌다. enum에 붙인 확장에서 enum의 getter를 읽을 때와 `hashCode`, `runtimeType`도 같다.
   - 매개변수가 getter와 이름이 같으면 매개변수를 읽는다. 전에는 getter로 바뀌었다.
4. **`int` 값을 그대로 반환하는 `hashCode`.** Dart의 `int`는 C#에서 `long`이라 블록 본문이 컴파일되지 않았다. 이제 [LowerHashCode](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L870)가 `unchecked((int)(…))`로 바꾼다. `=>` 본문은 컴파일은 됐지만 값이 32비트를 넘으면 `OverflowException`이 났으므로 같은 방법으로 바꿨다. 32비트에 들어가는 값은 그대로 남는다. `Object.hash`나 다른 값의 `hashCode`처럼 이미 `int`인 것은 전과 같게 출력한다.
5. **enum의 필드와 정적 멤버.** 전에는 진단 없이 빠졌다. C#의 enum은 이름만 담을 수 있어서 옆에 두는 클래스로 옮긴다.
   - 정적 필드 · getter · setter · 메서드와 factory 생성자는 `SizeMembers`에 들어간다. `Size.limit`, `Size.find(3)`, `Size.of(3)`은 각각 `SizeMembers.limit`, `SizeMembers.find(3)`, `SizeMembers.CreateOf(3)`이 된다. 이름만 쓰거나, 가져오기 접두사를 붙이거나, 값을 대입하거나, 매개변수의 기본값으로 써도 [같은 곳에서 구분한다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L214).
   - 값마다 다른 필드는 [`SizeFields`](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L78)가 보관한다. 값마다 객체를 [한 번만 만들고](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L139), `size.factor`는 `SizeMembers.factor(size)`가 된다. 초기화 목록, 이름 있는 생성자, 기본값도 Dart와 같게 동작한다.
   - 정적 상수가 리터럴이나 다른 enum 값이면 C# `const`로 만든다. 그래야 `case Size.normal:`과 기본값에 쓸 수 있다. 나머지 정적 필드는 [먼저 필요한 것부터](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Enums.cs#L24) 초기화한다.
   - enum 메서드에서 C# 상수가 될 수 없는 기본값은 본문에서 되살린다. 전에는 인자를 생략하면 예외가 났다.
   - 타입 매개변수가 있는 enum(`enum Typed<T>`)은 C#으로 표현할 수 없다. 전에는 `PASS`였지만 이제 [`DOTF0001` 오류로 알린다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L269).

3과 4를 고치기 전후로 위 679개 파일을 다시 비교했다. 한 줄만 다르다. `widget_state.dart`의 `hashCode` 하나가 `unchecked` 형태로 바뀌었고 값은 같다.

5를 고친 뒤의 비교에서는 필드나 정적 멤버가 있는 enum 5개가 든 네 파일(`hardware_keyboard.dart`, `text_input.dart`, `widget_state.dart`, `menu_anchor.dart`)만 다르다. 진단은 1,646건과 2,383건으로 같다. 번역기에 손으로 적어 둔 `KeyboardLockMode`와 `menu_anchor.dart`의 enum 코드는 필요가 없어져 지웠다. 그중 `_subheadSizes`는 Flutter와 숫자 다섯 개가 달랐다. 제품의 표는 이미 Flutter와 같다. 새로 번역한 코드를 제품 DLL과 함께 컴파일해 글자 스타일 622개, 메뉴 폭 8개, 잠금 키 444개를 비교했고 제품과 모두 같다.

예제는 [end_of_body.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/end_of_body.dart)에 더했고 [enum_members.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/enum_members.dart), [enum_fields.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/enum_fields.dart), [enum_fields_import.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/enum_fields_import.dart), [enum_generic.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/enum_generic.dart), [hash_codes.dart](tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/hash_codes.dart)를 새로 만들었다. 모두 수정 전 번역기에서 실패하고 지금은 통과한다. `enum_fields`의 답은 같은 파일을 `dart run`으로 실행해 얻은 값이다. 시험은 모든 예제에서 `return` 바로 뒤에 어떤 문장도 없는지 확인한다.

### 찾았지만 고치지 않은 것

- **소스 맵의 행 번호.** 일부 파일에서 실제 위치와 어긋난다. `scrollbar.dart`에서 최대 15줄, `menu_anchor.dart`에서 최대 25줄이었다. 행 번호를 계산한 뒤의 후처리가 줄을 끼워 넣기 때문이며, 수정 전에도 같은 폭으로 어긋나 있었다. `menu_anchor.dart`는 5에서 손으로 끼워 넣던 코드를 지워서 이제 어긋나지 않는다.
- **확장의 getter.** 메서드로 선언되지만 읽는 쪽에 괄호가 붙지 않아 컴파일되지 않는다. 비교한 Flutter 파일에는 이런 확장이 없다.
- **enum과 bool의 글자.** Dart의 `'$level $flag'`는 `Level.high true`인데 번역한 C#은 `high True`를 낸다. `toString()`도 같다.
- **null의 글자.** Dart의 `'$label'`은 `label`이 null이면 `null`인데 번역한 C#은 빈 글자를 낸다.
- **확장 메서드의 기본값.** C# 상수가 될 수 없는 기본값은 되살리지 않는다. 인자를 생략하면 예외가 나거나 null이 쓰인다.
- **가져오기 접두사 뒤의 타입.** `import 'a.dart' as p;`를 거친 `p.Foo.bar`는 컴파일되지 않는다. enum의 정적 멤버는 예외지만 enum 값(`p.Size.small`)은 마찬가지다.
- **제품의 enum에 없는 멤버.** 번역기가 빠뜨렸던 `KeyboardLockMode.logicalKey`, `KeyboardLockMode.findLockByLogicalKey`, `SelectionChangedCause.scribble`은 제품에 아직 없다. 제품 안에서 쓰는 곳은 없다.

## 부록. 읽기 전용 재집계

아래 코드를 기준 커밋에서 실행하면 531개 파일의 6,522곳이 나오고, 지금은 0이 나온다. 저장소 루트의 PowerShell 7.7.1에서 아래 블록 전체를 한 번에 실행했다. `$hits`에 파일·행·문구 종류가 남는다. 이 코드는 위에서 확인한 두 문자열의 제거 후보만 센다.

```powershell
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp14)
$hits = foreach ($path in git ls-files -- '*.cs') {
    $source = [IO.File]::ReadAllText((Join-Path $PWD $path))
    if (!$source.Contains('completed without returning a value.')) { continue }
    $root = [CSharpSyntaxTree]::ParseText($source, $options).GetRoot()
    foreach ($t in [Linq.Enumerable]::OfType[ThrowStatementSyntax]($root.DescendantNodes())) {
        if ($t.Parent -isnot [BlockSyntax]) { continue }
        $s = $t.Parent.Statements
        if ($s.Count -lt 2 -or $s[$s.Count-1] -ne $t -or
            $s[$s.Count-2] -isnot [ReturnStatementSyntax]) { continue }
        $e = $t.Expression
        if ($e -isnot [ObjectCreationExpressionSyntax] -or $e.Type.ToString() -cne 'InvalidOperationException' -or
            $e.Initializer -or $e.ArgumentList.Arguments.Count -ne 1) { continue }
        $arg = $e.ArgumentList.Arguments[0].Expression
        if ($arg -is [LiteralExpressionSyntax] -and
            $arg.Token.ValueText -cmatch '^(Control flow|Callback) completed without returning a value\.$') {
            $line = $t.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            [pscustomobject]@{ File=$path; Line=$line; Kind=$Matches[1] }
        }
    }
}
$hits | Group-Object Kind -NoElement
$hits.Count
($hits.File | Sort-Object -Unique).Count
```
