# Doroti.DartToCSharp

[English](README.md) | **한국어**

`Doroti.DartToCSharp`는 Doroti의 typed semantic compiler입니다. Manifest가 선택한 Dart와 Flutter source를 분석하고, 해석된 언어·framework 의미를 versioned intermediate representation으로 lowering한 뒤 source map, diagnostic, provenance를 포함한 deterministic C# project를 생성합니다.

일반적인 text-to-text Dart transpiler는 아닙니다. 지원하는 언어 범위는 pinned fixture와 framework selection을 통해 확장하며, 지원하지 않는 의미는 동작을 조용히 바꾸는 대신 명시적인 diagnostic으로 보고해야 합니다.

## Pipeline

```text
selection manifest
       │
       ▼
compiler-owned Dart analyzer
       │  resolved elements and source origins
       ▼
typed Dart IR ──► Core IR ──► structured C# IR
                                      │
                                      ▼
                           C# projects and packages
                         + reports, maps, provenance
```

각 logical input은 한 번만 분석합니다. Library별 analysis, lowering, emission은 제한된 병렬 실행을 사용하고, 최종 report 집계와 atomic publication은 deterministic한 단일 owner 단계로 유지합니다.

## 요구 사항

- .NET SDK 10.0.400 또는 호환되는 최신 patch
- Compiler-owned analyzer package와 호환되는 Dart SDK
- Flutter selection을 위한 repository의 pinned `reference/flutter-master` checkout
- Shared runtime과 tooling project를 포함한 전체 DorotiLab checkout

Selection과 source path가 일관되게 해석되도록 repository root에서 명령을 실행합니다. 선택 fixture 사용 전 `pwsh -File ./Doroti/eng/prepare-flutter-sdk.ps1`로 선택적 Flutter checkout을 준비합니다. graph-only tolerance 입력도 이 checkout이 필요합니다. `--manifest`에는 직접 준비한 selection 파일을 지정하세요.

## Build와 실행

Compiler를 build합니다.

```powershell
dotnet build ./tools/Doroti.DartToCSharp/Doroti.DartToCSharp.csproj --nologo
```

Selection을 명시적인 output directory에 compile합니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- `
  --manifest ./selection.json `
  --output ./Doroti/artifacts/converter
```

명령은 한 줄로 입력해도 됩니다. 성공 시 exit code `0`, review가 필요하면 `2`, 잘못된 input이나 처리하지 못한 실패에는 `1`을 반환합니다.

## 테스트

[`Doroti.DartToCSharp.Tests`](../Doroti.DartToCSharp.Tests/)는 작은 Dart fixture를 번역하고, 결과를 컴파일해 실행한 답이 Dart와 같은지 봅니다. `==`와 `switch` 상수는 어떤 C# 형태가 되는지와 값 비교가 메모리를 할당하지 않는지도 확인합니다. null 단언, 맞는 case가 없는 `switch` 문, 기본 인자, 나머지 연산, 패턴, mixin과 외부 기반 클래스를 거친 override, `dart:math`와 `dart:io` 호출, 그리고 C#으로 옮기며 값이 사라지기 쉬운 곳(정수 나눗셈, 함수의 끝, 값 형식의 `null`, 목록의 범위, 이름 있는 생성자)을 다룹니다. `return`으로 끝나는 본문 뒤에 아무 문장도 붙이지 않는지, enum과 확장의 멤버가 `this`와 자기 값, getter, 매개변수를 Dart와 같게 읽는지, enum의 필드와 정적 멤버, factory 생성자가 그대로 남고 타입 매개변수가 있는 enum은 진단으로 알리는지, `hashCode`가 `int`로 바뀌며 예외를 내지 않는지, null의 글자가 `null`인지, 확장 메서드가 C#에 선언할 수 없는 기본값을 되살리는지, 가져오기 접두사 뒤의 이름이 가져온 라이브러리의 것인지, 여러 라이브러리나 클래스에 같은 이름이 있을 때 Dart와 같은 것을 가리키는지도 확인합니다. 기반 클래스가 없을 때의 진단, 둘째 기반 클래스(`DOTCONV905`)와 값 형식에서 실패하는 `T?`의 null 검사(`DOTCONV904`)에 대한 경고, 그리고 병렬 번역과 직렬 번역의 출력이 같은지도 확인합니다. 분석 결과는 `Doroti/artifacts/dart-to-csharp-tests`에 캐시됩니다. Dart SDK는 필요하지만 Flutter checkout은 필요하지 않습니다.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project tools/Doroti.DartToCSharp.Tests -c Release
```

## Selection compilation

주요 option은 다음과 같습니다.

| Option | 역할 |
| --- | --- |
| `--manifest <file>` | 직접 준비한 selection manifest 경로 |
| `--output <directory>` | Compiler-owned output directory에 직접 publish |
| `--workspace-root <directory>` | `--output` 대신 content-addressed workspace에 publish |
| `--cache-dir <directory>` | 명시적인 cache의 analyzer result 재사용 |
| `--parallelism <n>` / `-j <n>` | 공통 bounded parallelism 지정 |
| `--analyzer-workers <n>` | Dart analyzer worker 수 별도 지정 |
| `--lowering-parallelism <n>` | Lowering/emission parallelism 별도 지정 |
| `--telemetry <file>` | Generated output 밖에 compiler telemetry 기록 |
| `--dump-ir <directory>` | 선택적으로 canonical compiler stage snapshot 기록 |
| `--dump-stage <list>` | `analyzer`, `dart`, `core`, `csharp`, `all` 중 stage 선택 |

병렬 compile과 일부 IR dump를 함께 실행하는 예시입니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- `
  --manifest ./selection.json `
  --output ./Doroti/artifacts/converter-g4-4 `
  --parallelism 8 `
  --dump-ir ./Doroti/artifacts/compiler-ir `
  --dump-stage analyzer,dart,core,csharp
```

IR dump와 telemetry는 compiler-owned generated workspace 밖에 두어야 합니다. 일반 generated project와 package에는 debug dump가 포함되지 않습니다.

## Port workspace

`doroti-port.json` manifest는 immutable generated base에 명시적인 replacement, partial extension, adopted product code 또는 platform port를 합성합니다. 기본 output은 repository root의 `.doroti/workspaces/<workspace-id>`입니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- `
  compile --port ./path/to/doroti-port.json
```

Workspace에는 다음 항목이 들어 있습니다.

- `generated-base/`: 수정할 수 없는 generated source
- `manual-snapshot/`: 검토된 manual input의 hash-addressed snapshot
- `effective/`: publication 전에 반드시 build되어야 하는 합성 project
- `port-state.json`, `provenance.json`, `source-map.json`: ownership과 추적 정보

Port 예제의 `./path/to/doroti-port.json`, `CounterModel`, `YOUR_SOURCE_REVISION`은 직접 준비한 port manifest·symbol·source revision으로 바꾸는 자리표시자입니다. manifest가 선언한 customization input을 수정하고 compiler-owned workspace tree는 직접 수정하지 마세요.

제품 source를 수정하지 않고 review-only adoption bundle을 만듭니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- `
  adopt --port ./path/to/doroti-port.json `
  --symbol CounterModel `
  --output ./Doroti/artifacts/adoption-counter
```

이전 workspace를 기준으로 upstream revision 변경을 검토합니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- `
  rebase --port ./path/to/doroti-port.json `
  --source-revision YOUR_SOURCE_REVISION `
  --output ./Doroti/artifacts/rebase-c0
```

Rebase result는 `clean`, `manual-review`, `conflict`, `upstream-symbol-removed`, `fixture-required` 상태를 구분합니다.

## Analyzer cache

Cache 확인과 정리는 명시적인 command로 실행합니다.

```powershell
dotnet run --project ./tools/Doroti.DartToCSharp -- cache-status --cache-dir ./.doroti/cache
dotnet run --project ./tools/Doroti.DartToCSharp -- cache-prune --cache-dir ./.doroti/cache --max-bytes 2147483648 --max-age-days 30
```

## Source 구성

| 경로 | 역할 |
| --- | --- |
| [`analyzer/`](analyzer/) | Pinned Dart frontend, protocol extraction, stub |
| [`src/Application/`](src/Application/) | Compilation plan, orchestration, port composition, adoption과 rebase |
| [`src/Frontend/Dart/`](src/Frontend/Dart/) | Analyzer process/cache client와 protocol decoding |
| [`src/Dart/`](src/Dart/) | Typed Dart symbol, type, declaration, expression과 statement |
| [`src/Core/`](src/Core/) | Target-neutral semantic IR과 runtime intrinsic |
| [`src/Backend/CSharp/`](src/Backend/CSharp/) | C# lowering, structured syntax IR과 formatting-only printer |
| [`src/Publishing/`](src/Publishing/) | Atomic workspace와 artifact publication |
| [`src/Configuration/`](src/Configuration/) | Versioned selection, profile, port manifest와 policy |
| [`src/Diagnostics/`](src/Diagnostics/) | 안정적인 `DOTCONV` diagnostic과 telemetry contract |
| [`src/Identity/`](src/Identity/) | Compiler identity와 content-addressed fingerprint |
