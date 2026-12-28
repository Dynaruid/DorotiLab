# 번역기 후속 수정 요약 (W5): null 글자 · 확장 · 가져오기 접두사 · 파트

원본 `work5.md` · 2026-12-28 KST · 기준: 커밋 `ff683270`에 [W4](return-throw-removal.md)의 enum 필드 · 정적 멤버 수정을 더한 상태 · **완료** · 보관 2026-12-28 KST

**Dart-to-C# 번역기가 진단 없이 틀린 C#이나 컴파일되지 않는 C#을 내던 경우를 다섯 차례에 걸쳐 고쳤다.** W4에서 남긴 네 가지(null 글자, 확장 메서드의 기본값, 가져오기 접두사, 제품 enum의 빠진 멤버)로 시작해, 시험을 만들다 찾은 것을 이어서 고쳤다. 같은 이름의 변수 문제는 제품에도 남아 있어 값이나 동작이 달랐던 여섯 곳을 고쳤다. 마지막 상태에서 번역기 시험은 PASS 30줄, Interaction.Tests는 Release와 Debug 모두 166개가 통과했다.

방법은 매번 같다. 작은 Dart 예제를 만들어 수정 전 번역기에서 실패하는 것을 먼저 보고, 정답은 같은 파일을 `dart run --enable-asserts`로 실행해 얻는다. 그 뒤 고정 리비전의 Flutter 679개 파일을 전후 번역기로 번역해 달라진 줄을 모두 읽는다. 진단은 비교한 단계마다 1,646건과 2,383건으로 같았다.

## W5.1~W5.4: W4에서 남긴 네 가지

| 항목 | 수정 전 | 지금 | Flutter 번역 결과에서 달라진 곳 |
| --- | --- | --- | --- |
| W5.1 `'$label'`의 값이 null | 빈 글자. Dart는 `null` | `String?`은 `{label ?? "null"}`, 그 밖의 nullable · `dynamic` · 타입 매개변수는 `DartRuntimePrimitives.Text(…)` | 111개 파일의 267줄(`Text(…)` 315곳, `?? "null"` 92곳, `join` 1곳) |
| W5.2 확장 메서드의 기본값 | 인자를 생략하면 `NullReferenceException`이거나 null | 클래스의 메서드처럼 본문에서 되살린다 | `_window_macos.dart`의 1곳 |
| W5.3 `p.Foo.bar`(가져오기 접두사 뒤의 타입) | 컴파일되지 않는다 | 전체 선언에서 찾는다. `p.topAdd(2)`, `p.Size.values`, 기본값 `const p.Foo(12)`도 된다 | 예상한 18곳 |
| W5.4 제품 enum의 멤버 세 개 | 없다 | `KeyboardLockModeMembers.logicalKey` · `findLockByLogicalKey`, `SelectionChangedCauseMembers.scribble` | 제품 파일 2개 |

- null을 글자로 바꾸는 다른 곳도 Dart와 같게 했다: nullable 값의 `toString()`, `StringBuffer.write(null)` · `writeln(null)`, 원소가 null일 수 있는 `join`. `StringBuffer.writeln`은 Windows에서도 `\n`만 쓴다.
- null이 될 수 없는 식의 출력은 글자까지 그대로다.
- W5.2는 계획과 달리 `=>` 본문도 블록 본문으로 바꾼다. `WithParameterDefaults`가 콜백이 같은 이름의 매개변수를 쓰거나 본문이 매개변수에 대입하면 틀린 코드를 만들었기 때문이다. enum 메서드의 같은 문제도 없어졌다.
- 제품의 `hardware_keyboard.cs`는 같은 표를 두 번 적지 않도록 `switch` 대신 `findLockByLogicalKey`를 부른다.
- 보정 규칙([G53Compatibility](../../../../tools/Doroti.DartToCSharp/src/Backend/CSharp/Lowering/FrameworkCSharpLowerer.G53Compatibility.cs))은 출력이 바뀌면 아무 말 없이 적용되지 않으므로 적용된 규칙과 횟수를 전후로 비교했다. 같았다.

## 같은 이름의 변수

다른 파일이나 클래스에 같은 이름이 있으면 번역기가 엉뚱한 쪽을 가리켰다. 이제 식은 분석기가 준 id의 선언을, 대입의 왼쪽은 Dart의 순서(클래스의 멤버, 자기 라이브러리, 물려받은 멤버)를, 매개변수의 기본값은 기본값을 적은 곳에서 찾은 id의 선언을 쓴다. Flutter 679개 파일에서 31개 파일의 78줄이 달라졌다.

제품은 전에 번역한 결과에서 시작했으므로 같은 잘못이 남아 있었다. 값이나 동작이 달랐던 여섯 가지다.

| 고친 곳 | 수정 전 | 지금(Flutter와 같다) |
| --- | --- | --- |
| Material 드로어를 밀어서 닫는 속도 | 700(바텀 시트의 값) | 365 |
| Cupertino 라디오의 테두리(비활성, 어두운 모드) | 불투명도 13/255, 회색 50/255(체크박스의 값) | 불투명도 64/255, 검정 64/255 |
| 슬라이딩 세그먼트의 모서리 | 14(대화 상자의 값) | 9 |
| 열린 컨텍스트 메뉴가 옆으로 끌리는 거리 | 최대 8(슬라이더의 값) | 최대 20 |
| 두 번 탭으로 인식하는 버튼 | 모든 버튼 | 주 버튼만 |
| 드래그로 인식하는 버튼의 기본값 | 모든 버튼 | 주 버튼만 |

앞의 다섯은 수정 전 제품에서 실패하는 [시험](../../../../Doroti/tests/Doroti.Interaction.Tests/WidgetCases.cs)이 있다. 값이 같아서 동작에 차이가 없던 6개 파일의 35곳도 자기 것을 쓰게 했고, 제품에 남은 곳은 없다.

## 확장의 정적 멤버와 파트 파일

- **확장의 정적 멤버.** 정적 필드는 출력되지 않았고 정적 메서드에는 `this` 매개변수가 붙었다. 이제 확장의 클래스 `XExtension`의 정적 멤버가 되고, 쓰는 곳은 `XExtension.이름`을 가리킨다. enum의 정적 멤버(`XMembers`)를 다루던 코드를 함께 쓴다.
- **파트 파일.** 파트의 선언 id는 파트 이름으로, 쓰는 곳의 id는 라이브러리 이름으로 되어 있어 서로 찾지 못했다. 이제 파트의 선언은 파트가 속한 라이브러리의 것이다. 최상위 멤버의 클래스는 `partial`이라 파일마다 나누어 적고, getter와 setter가 다른 파일에 있으면 getter가 있는 파일에 속성 하나로 낸다.

새 시험 `extension_statics`(40개)는 수정 전 컴파일 오류 131개, `parts`(40개)는 86개였다. Flutter에서는 5개 파일이 달라졌고, `animated_icons` 파트 때문에 디자인의 보정 규칙 셋을 고쳤다.

## 비공개 타입, 확장의 여러 모양, 출력 파일 이름

- **공개 선언이 쓰는 비공개 타입.** Dart는 공개 선언이 `_` 타입을 받거나 돌려주는 것을 막지 않지만 C#은 막는다(CS0050~CS0059, CS0703). 선언 자신의 서명에 나오는 비공개 타입도 `public`으로 낸다. 이름은 전처럼 `_T__파일`이다.
- **최상위 setter.** getter 없는 setter의 속성 타입이 `void`가 되던 것, 매개변수 이름이 `value`가 아닐 때 본문이 없는 이름을 읽던 것을 고쳤다.
- **확장.** 이름 없는 확장이 둘 이상이면 둘째부터 번호를 붙인다. 제네릭 인스턴스 메서드와 타입 매개변수가 있는 확장(`extension E<T> on List<T>`)의 타입 매개변수를 적는다. 확장 안에서 `this` 없이 쓰는 대상 타입의 멤버는 `value.x`가 되고, 확장의 인스턴스 getter를 읽는 곳은 호출(`a.g()`)이 된다.
- **출력 파일 이름.** `material/animated_icons.dart`와 그 파트 `material/animated_icons/animated_icons.dart`가 같은 파일에 써서 늦게 쓴 쪽만 남았다. 같은 이름이 되는 입력끼리는 서로 다른 폴더를 이름 앞에 남긴다.

새 시험 `exposed_types`(23개)는 수정 전 컴파일 오류 25개, `extension_shapes`(18개)는 132개였다. Flutter에서는 프레임워크 4개 파일의 8줄이 달라졌고 디자인은 `animated_icons` 파일 하나가 둘로 나뉘었다. 달라진 8줄은 제품에 파일이 없거나 제품이 손으로 쓴 파일에 해당한다.

## 제네릭 호출과 확장 setter, 라이브러리 이름

| 항목 | 지금 |
| --- | --- |
| 제네릭 메서드에 넘기는 클로저 | 분석기가 타입 인수를 적용한 뒤의 매개변수 타입을 넘긴다. `keyed<int>((s) => s.length)`의 콜백이 `Func<string, long>`이다. |
| `as num`과 `as R` | [DartNumeric.Cast](../../../../Doroti/src/Doroti.Runtime/DartNumeric.cs)가 `num`일 때만 정수를 받아들인다. 전에는 `(double)(object)1L`이 되어 실행할 때 예외가 났다. |
| 확장의 인스턴스 setter | C# 14 확장 속성으로 낸다. 같은 이름의 getter가 있으면 합친다. |
| 타입 인수를 생략한 생성자 | 분석기가 추론한 타입을 쓴다. 전에는 `Box(['a'])`가 `new Box<object>(…)`가 되어 `is Box<String>`의 답이 Dart와 달랐다. |
| 같은 이름의 라이브러리 | 같은 출력 네임스페이스 안에서 라이브러리 URI 순으로 이름을 정한다(`XLibrary`, `X__lib2Library`). |

새 예제 [resolved_calls.dart](../../../../tools/Doroti.DartToCSharp.Tests/fixtures/flutter/lib/resolved_calls.dart)의 23건이 통과했다. 이 단계에서는 Flutter 679개 파일 비교를 다시 실행하지 않았다. Interaction.Tests의 Release 첫 실행에서 더블 탭 2건이 실패했고, 같은 바이너리를 단독으로 다시 실행했을 때 통과했다.

## 남긴 것

- **제품 소스의 null 글자.** 번역기를 고쳐도 제품은 바뀌지 않는다. 프레임워크 · Material · Cupertino에서 null이 들어갈 수 있다고 C# 컴파일러가 보는 문자열 속 식은 270곳이다(`toString` 105, 디버그 검사 74, 예외 문구 30, 디버그용 메서드 20, 그 밖 41). 대부분 개발자가 읽는 글자여서 급하지 않다.
- **enum, bool, double의 글자.** Dart의 `Level.high`, `true`, `1.0`이 C#에서는 `high`, `True`, `1`이 된다.
- **nullable 매개변수에 null을 직접 넘길 때.** `{Pt? p = const Pt(2)}`에 `p: null`을 넘기면 Dart는 null을, C#은 기본값을 쓴다.
- **지역 함수와 콜백의 기본값.** 빠져서, 인자를 생략하는 호출이 컴파일되지 않는다.
- **`async` 확장 메서드와 enum 메서드.** `async`가 빠진다.
- 그 밖: `StringBuffer.writeAll(…)`과 인자 없는 `join()`, 제네릭 클래스 안의 문자열 `+`가 `dynamic`이 되는 것, `T extends num?`이 `where T : struct`가 되는 것, `typedef Maybe = String?`이 `delegate`로 나오는 것, 소스 맵의 행 번호.

시험 명령에는 `-m:4 -nr:false`를 붙이지 않는다. `dotnet run`이 이 옵션을 시험 프로그램에 넘겨 "No case has that name."으로 끝난다.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Release
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Interaction.Tests -c Debug
```

수정 전 확인 표, 원인별 설명(가~마)과 바꾼 소스 위치가 담긴 원문은 `git show 0d33d3c0:work5.md`로 볼 수 있다.
