# W4. `return` 직후의 불필요한 `throw` 제거

2026-12-28 KST · 기준 커밋 `a12694c9dbc4` · **검토 완료 · 제거 및 번역기 수정 전**

**약 3,400곳이라는 말은 한 줄짜리 `return` 다음 줄에 한 줄짜리 `Control flow…` 예외가 있는 경우와 맞는다. 정확히 3,382곳이다.** 줄바꿈과 관계없이 같은 블록의 바로 앞 문장이 `return`인 `throw`를 세면 **531개 파일에 6,522곳**이다. 이 6,522개 문장을 제거하고, 새로 가져오는 코드에서도 같은 중복을 막는 것을 목표로 한다.

## 1. 확인한 수치

Git이 추적하는 C# 파일 1,539개를 Roslyn 5.9.0으로 읽었다. C# 14 구문 트리에서 예외 문구와 무관하게 같은 문장 목록의 `ReturnStatementSyntax` 바로 다음에 오는 `ThrowStatementSyntax`를 찾았다. 결과는 모두 메서드·지역 함수·람다 본문의 마지막 두 문장이었고, 예외 형식은 모두 `InvalidOperationException`이었다.

대상 531개 파일에는 구문 오류와 조건부 컴파일 분기(`#if`)가 없다. 별도로 플랫폼 기호 없이 읽은 MAUI 소스 4개와 치환 전 앱 템플릿 1개에서 구문 진단이 나왔다. 이 5개 파일에는 아래 두 예외 문구가 없다.

| 앞 문장과 예외 형식 | 건수 | 실제 코드 |
| --- | ---: | --- |
| 한 줄 `return`과 한 줄 `Control flow…` | 3,382 | [ObjectKey.ToString](Doroti/src/Doroti.Framework.Widgets/framework.cs#L67) |
| 여러 줄 `return`과 한 줄 `Control flow…` | 2,159 | [Cupertino 활동 표시기의 build](packages/Doroti.Cupertino/src/activity_indicator.cs#L135) |
| 지역 함수의 세 줄짜리 `Control flow…` | 120 | [Curve2D.generateSamples 안의 isFlat](Doroti/src/Doroti.Framework.Animation/curves.cs#L333) |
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
- **실행 가능한 예외는 보존한다.** [createTicker](packages/Doroti.Cupertino/src/activity_indicator.cs#L155)에서 `if (_ticker is null)` 안의 `return true;` 뒤에 보이는 예외는 디버그 검사에서 이미 티커가 있으면 발생한다. 바깥 블록의 앞 문장은 `if`다. `?? throw`, `default: throw`, 레이블이 붙은 문장, 재던지기, `return default!;`도 건드리지 않는다.
- **나머지 283곳은 별도 판단이 필요하다.** 앞 문장이 `switch` 123곳, `if` 95곳, `throw` 48곳, `try` 14곳, 그 외 3곳이다. [switch 뒤의 예외](packages/Doroti.Icons.Material/src/icons.cs#L14)나 [다른 throw 뒤의 예외](Doroti/src/Doroti.Framework.Animation/curves.cs#L19)까지 이번에 넓히지 않는다. [base.noSuchMethod 호출 뒤](Doroti/src/Doroti.Framework.Widgets/widget_inspector.cs#L300)처럼 C#에서 반환 경로를 완결하려면 끝 문장이 필요한 경우도 있다.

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

Dart-to-C# 번역기는 선택적으로 소스를 가져올 때 사용한다. [EndOfBody](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L580)는 반환형에 따라 `return default!;` 또는 예외를 만든다. 일부 호출부는 본문이 이미 `return`으로 끝나도 이를 덧붙인다. [콜백 생성 경로](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Compatibility.cs#L4090)도 결과 형식을 보고 별도의 예외를 붙인다.

1. [번역기 시험](tools/Doroti.DartToCSharp.Tests/Program.cs#L246)에 출력 구문 트리 검사를 추가한다. [메서드](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L2701)·[최상위 함수](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs#L3817)·[확장](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L108)·[enum](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Declarations.cs#L345)·[지역 함수](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L2122)·중첩 람다에 각각 명시적 반환 예제를 넣고 수정 전 중복이 재현되는 경로를 기록한다.
2. **현재 본문에 직접 출력한 마지막 문장이 무조건 반환일 때만** 뒤의 보충 예외 생성을 건너뛴다. 식 본문을 `return 식;`으로 출력하는 경우도 포함한다. [이미 마지막 문장을 확인하는 람다](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Statements.cs#L2806)는 기존 동작을 유지한다.
3. [소스 맵 계산](tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.cs#L208) 전에 처리한다. 출력 문자열을 일괄 치환하거나 `EndOfBody` 자체를 없애지 않는다. [기존 FallThrough 시험](tools/Doroti.DartToCSharp.Tests/fixtures/LostValuesChecks.cs#L40)으로 nullable·dynamic·async의 암묵적 반환과 `switch`를 확인한다. 조건부 반환만 있는 본문과 안쪽 람다만 반환하는 본문은 바깥의 필요한 끝 문장이 유지되는지 검사한다.

### W4.3 검증과 완료 기준

저장소 루트에서 각 시험을 20분 제한으로 실행한다. [Interaction.Tests](Doroti/tests/Doroti.Interaction.Tests/README.md#L1)는 두 디자인 패키지와 프레임워크를 함께 빌드하며 Debug에서만 켜지는 assertion도 검사한다. 번역기 시험에는 [Dart SDK](tools/Doroti.DartToCSharp/README.ko.md#L56)가 필요하다.

```powershell
git diff --check
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Release -m:4 -nr:false
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Debug -m:4 -nr:false
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
```

- [ ] 기준 커밋에서 제품 531개 파일의 6,522곳을 제거했다. 재집계 0건이며 나머지 283곳과 대상 밖의 코드·주석은 그대로다.
- [ ] 새 번역 결과에도 직접 반환 직후의 두 예외가 없다. 조건부 경로, 반환값, 병렬·직렬 출력 일치 검사를 통과했다.
- [ ] 제품 Debug·Release와 번역기 시험 결과를 각각 기록했다. 빌드 제외 파일의 정적 검토와 실제 시험 결과를 구분했다.

## 부록. 읽기 전용 재집계

저장소 루트의 PowerShell 7.7.1에서 아래 블록 전체를 한 번에 실행했다. `$hits`에 파일·행·문구 종류가 남는다. 이 코드는 위에서 확인한 두 문자열의 제거 후보만 센다.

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
