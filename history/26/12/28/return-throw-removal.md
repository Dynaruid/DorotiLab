# `return` 직후의 불필요한 `throw` 제거 요약 (W4)

원본 `work4.md` · 2026-12-28 KST · 기준 커밋 `a12694c9dbc4` · **완료** · 보관 2026-12-28 KST

**같은 블록에서 `return` 바로 다음에 오는, 도달할 수 없는 `throw` 6,522개를 제품 소스 531개 파일에서 지웠다.** 삭제만 7,962줄이고 추가는 없다(커밋 `5fd32fae`). 변경 전후의 IL이 같고 Interaction.Tests 160개가 Release와 Debug에서 통과했다. Dart-to-C# 번역기도 고쳐 새로 가져오는 코드에 같은 중복이 생기지 않는다. 이어서 번역기의 enum 멤버와 `hashCode` 문제도 고쳤다(커밋 `ff683270`과 그 뒤).

## 무엇을 지웠나

Git이 추적하는 C# 파일 1,539개를 Roslyn 5.9.0으로 읽어, 같은 문장 목록의 `return` 바로 다음에 오는 `throw`를 찾았다. 모두 메서드 · 지역 함수 · 람다 본문의 마지막 두 문장이었고 예외 형식은 `InvalidOperationException`이었다.

```diff
         return transformInternal(t);
-        throw new InvalidOperationException("Control flow completed without returning a value.");
```

| 예외에 전달한 문자열 | 전체 | `return` 직후라 제거 | 그 밖이라 유지 |
| --- | ---: | ---: | ---: |
| `Control flow completed without returning a value.` | 5,904 | 5,661 | 243 |
| `Callback completed without returning a value.` | 901 | 861 | 40 |
| **합계** | **6,805** | **6,522** | **283** |

| 작업 단위 | 파일 | 제거한 문장 |
| --- | ---: | ---: |
| `Doroti/src/Doroti.Framework.*` 중 Widgets 외 8개 프로젝트 | 159 | 1,861 |
| `Doroti/src/Doroti.Framework.Widgets` | 157 | 2,231 |
| `packages/Doroti.Material/src` | 168 | 1,840 |
| `packages/Doroti.Cupertino/src` | 47 | 590 |

- "약 3,400곳"이라는 말은 한 줄짜리 `return` 다음 줄에 한 줄짜리 예외가 있는 3,382곳과 맞는다. [구조 개선 기록](../22/structure-improvements.md)의 5,941곳은 집계 조건이 확인되지 않은 이전 값이다.
- **제거 조건.** 같은 `BlockSyntax.Statements`의 끝 두 문장이 순서대로 `return`, `throw`이고, 뒤 문장이 위 문자열 리터럴 하나만 받는 `throw new InvalidOperationException(…);`인 것.
- **남긴 283곳.** 앞 문장이 `switch` 123곳, `if` 95곳, `throw` 48곳, `try` 14곳, 그 외 3곳이다. 실행될 수 있거나 C#에서 반환 경로를 완결하려면 필요한 것이 섞여 있어 따로 판단해야 한다. `?? throw`, `default: throw`, `return default!;`도 건드리지 않았다.
- 제품 소스는 번역기로 다시 덮어쓰지 않고 현재 C#을 직접 고쳤다. Roslyn으로 구한 범위만 지웠고 파일 전체 포맷은 하지 않았다.

## 검증

| 확인한 것 | 결과 |
| --- | --- |
| 원본에서 대상만 뺀 것과 토큰 · 주석 대조 | 531개 파일, 2,117,599개 토큰이 모두 일치하고 구문 오류가 없다. 빌드에서 빠지는 네 파일(`_network_image_web.cs` 등)의 23곳은 이 대조로만 확인했다. |
| 재집계 | 대상 0곳, 남은 예외 283곳 |
| Interaction.Tests | Release와 Debug 모두 160개 중 160개 통과 |
| 변경 전후 IL(어셈블리 20개) | Release는 메서드 85,281개의 본문이 모두 같다. Debug는 94,564개의 명령이 모두 같고, 4개에서 `Debug.Assert`의 실패 메시지에 담기는 조건식 글자만 짧아졌다. |
| 번역기 시험 | 전체 통과. 새 시험은 수정 전 번역기에서 17개 본문을 지목하며 실패했다. |
| Flutter 소스 679개 번역(고정 리비전, 전후 비교) | `return` 직후의 예외 5,665곳이 모두 사라졌다. 그 밖의 출력은 글자까지 같다. |

**번역기에서 고친 것.** [EndsWithReturn](../../../../tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.Members.cs)이 본문의 마지막 문장을 보고, `return`이면 `EndOfBody`를 부르는 곳과 콜백 경로가 끝 문장을 붙이지 않는다. 중복은 메서드, 최상위 함수, 확장, enum, 지역 함수, 콜백, 중첩 콜백에서 모두 재현됐다. 예제는 [end_of_body.dart](../../../../tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/end_of_body.dart)에 있다.

## 이어서 고친 번역기 문제

모두 번역기만 고쳤고 제품 소스에는 해당하는 곳이 없다.

1. **`return` 직후의 `return default!;`.** nullable이나 dynamic을 반환하는 본문과 모든 getter에 붙던 것이다. 679개 파일에서 1,618곳이 사라졌다. `routes.dart`의 보정 규칙은 지워진 문장까지 포함해 글자를 맞추고 있어 함께 고쳤다(빠지면 `popDisposition`이 자기 자신을 끝없이 부른다).
2. **enum과 확장 메서드의 `value` · `index` · `name`.** C#에서는 `this`가 `value`라는 매개변수가 된다. 같은 이름의 매개변수나 지역 함수가 있으면 수신자 이름을 `__this`로 바꾸고, 한정자 없는 `index` · `name`은 분석기가 준 ID로 구분한다.
3. **enum이 자기 값과 getter를 그대로 쓸 때.** 상수는 어느 멤버에서든 `Level.low`가 되고, getter는 `LevelMembers.weight(value)` 호출이 된다. 매개변수의 기본값(`{Level other = high}`)이 `null`이 되어 호출할 때 예외가 나던 것도 고쳤다.
4. **`int` 값을 그대로 반환하는 `hashCode`.** Dart의 `int`는 C#에서 `long`이라 블록 본문이 컴파일되지 않았고, `=>` 본문은 값이 32비트를 넘으면 `OverflowException`이 났다. `unchecked((int)(…))`로 바꾼다.
5. **enum의 필드와 정적 멤버.** 전에는 진단 없이 빠졌다. 정적 멤버와 factory 생성자는 `SizeMembers`에, 값마다 다른 필드는 `SizeFields`에 옮긴다. 리터럴이나 다른 enum 값인 정적 상수는 C# `const`로 만든다. 타입 매개변수가 있는 enum은 표현할 수 없어 `DOTF0001` 오류로 알린다.

3과 4의 전후로 679개 파일은 한 줄(`widget_state.dart`의 `hashCode`)만 다르다. 5 뒤에는 필드나 정적 멤버가 있는 enum 5개가 든 네 파일만 다르고, 진단은 1,646건과 2,383건으로 같다. 번역기에 손으로 적어 둔 `KeyboardLockMode`와 `menu_anchor.dart`의 enum 코드는 지웠다(그중 `_subheadSizes`는 Flutter와 숫자 다섯 개가 달랐고, 제품의 표는 이미 Flutter와 같다). 새로 번역한 코드를 제품 DLL과 함께 컴파일해 글자 스타일 622개, 메뉴 폭 8개, 잠금 키 444개가 제품과 같은 것을 확인했다.

새 예제는 `enum_members.dart`, `enum_fields.dart`, `enum_fields_import.dart`, `enum_generic.dart`, `hash_codes.dart`다. 모두 수정 전 번역기에서 실패하고, `enum_fields`의 답은 같은 파일을 `dart run`으로 실행해 얻었다.

## 남긴 것

- **소스 맵의 행 번호.** 일부 파일에서 실제 위치와 어긋난다(`scrollbar.dart`에서 최대 15줄). 행 번호를 계산한 뒤의 후처리가 줄을 끼워 넣기 때문이며 수정 전에도 같았다.
- **enum과 bool의 글자.** Dart의 `'$level $flag'`는 `Level.high true`인데 번역한 C#은 `high True`를 낸다.
- null의 글자, 확장 메서드의 기본값, 가져오기 접두사 뒤의 타입, 제품 enum에 없는 멤버, 확장의 getter는 [번역기 후속 수정(W5)](translator-null-prefix-extensions.md)에서 고쳤다.

읽기 전용 재집계 스크립트(Roslyn, PowerShell)와 작업 전에 적은 순서가 담긴 원문은 `git show 0d33d3c0:work4.md`로 볼 수 있다.
