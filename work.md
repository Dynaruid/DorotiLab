# work. Doroti 셰이더를 WGSL로 통일하고 빌드 때 자동 생성하기

2027-01-01 KST · DorotiLab `main` · 검토 기준 `85f6b667` · **w1~w4 완료, w5는 Windows·Web 검증 완료 · Android·Apple·Linux 미검증 · 커밋 전**

**개발자는 효과당 WGSL 원본과 효과 정의만 관리한다.** 기존 `dotnet build`, `pack`, `publish`와 Doroti 실행 명령에서 대상별 셰이더, C# 바인딩, 리소스 목록과 해시를 자동으로 만든다. 완료 목표는 직접 작성하는 SkSL 파일 **0개**, 인라인 SkSL **0곳**, 수동 셰이더 변환 단계 **0개**다.

UrivfLab의 `work.md`와 `tools/Urivf.Wgsl/sksl/src/writer.rs`에서 WGSL 단일 원본, 선택한 대상만 생성하는 방식, 로컬 좌표와 자식 셰이더 처리 방식을 참고했다. Doroti는 기존 [Rust 컴파일러](tools/Doroti.Wgsl/src/lib.rs)와 [MSBuild 대상](Doroti/src/Doroti.App.Sdk/Sdk/Doroti.GpuEffects.targets)을 확장한다. UrivfLab을 빌드 의존성으로 추가하지 않는다. 아래 상태는 Doroti의 진행 상황만 나타낸다.

| 단계 | 작업 | 완료 기준 | 상태 |
| --- | --- | --- | --- |
| w1 | WGSL → Skia 출력과 바인딩 | 자식 0·1·2개 효과가 SkiaSharp에서 같은 좌표와 값으로 그려지고 기존 GPU 효과가 유지됨 | 완료 |
| w2 | 공통 빌드와 SDK 공급 | 깨끗한 빌드, 변경분 생성, 패키지 설치본, 오류 복구까지 수동 변환 없이 동작 | 완료 · 컴파일러는 win-x64만 패키지에 포함 |
| w3 | 프레임워크 등록과 가변 블러 | 렌더링 셰이더 3개 전환, 기존 품질·경계·패스 수 유지 | 완료 · Windows 5개 모드 전후 0픽셀 차이 |
| w4 | Widgets·Material·앱 전환 | 나머지 파일 4개와 인라인 1곳 전환, 새 앱과 Testbed에서 생성물 로드 | 완료 |
| w5 | 이전 입력 정리와 제품 검증 | 직접 작성한 SkSL 0개, 배포물과 실행 환경별 결과 기록 | 정리 완료 · Windows·Web 검증 · Android·Apple·Linux 미검증 |

**남은 작업은 두 가지다.** 삭제한 `.sksl` 7개는 아직 커밋하지 않았으므로 `git ls-files '*.sksl'`은 커밋 전까지 7개를 보여 준다. Android·Apple·Linux 기기 검증과 win-x64 이외 빌드 호스트용 컴파일러 패키징은 하지 않았다. 저장소 안에서 빌드하려면 이제 Rust(`tools/Doroti.Wgsl/rust-toolchain.toml`)가 필요하고, 설치된 SDK로 만드는 앱 빌드는 Cargo 없이 동작한다.

### 2027-01-01 검증 결과

| 환경 | 확인한 것 | 결과 |
| --- | --- | --- |
| 릴리스 후보 (Windows + Web, Material) | 패키지 생성, 저장소 밖 템플릿 앱 게시, Cargo 없음 | 통과. 컴파일러 `doroti-wgsl/0.2.0+naga/30.0.2`는 패키지의 win-x64용, 앱 배포물에 컴파일러·효과 빌드 파일 0개 |
| Windows Graphite/Vulkan | 후보 Material 앱 | Increment마다 숫자와 셰이더 글자 색이 바뀜 |
| Windows Graphite/Vulkan, Vulkan(Graphite 끔) | CupertinoApp2 VariableBlur `full`·`adaptive`·`fast`·`fixed`·`kawase`, 커밋된 `f9be79d8` 빌드와 비교 | 10개 화면 모두 0픽셀 차이, 단계 구성과 필터당 패스 비율 동일 |
| Windows Graphite/Vulkan | Testbed `DOROTI_SAMPLE=shader` | Aurora 표시, 위상 변경 시 화면 변경 |
| Web WebGPU, WebGL2 (Edge) | 후보 Material 앱 | 두 렌더러 모두 시작, 오류 0, 숫자와 셰이더 글자 변경, 셰이더 글자 픽셀 동일 |
| Web WebGPU, WebGL2 (Edge) | Gem 앱 | 두 렌더러 모두 시작, 오류 0, 책과 보석이 바로 선 방향으로 표시 |
| Android, iOS, macOS, Linux | — | 미검증 |

가변 블러 비용은 한 번씩 잰 값이다. 필터 전체의 중앙값은 전 0.27ms, 후 0.25~0.26ms이고, 셰이더 컴파일이 들어가는 첫 표시의 최댓값은 전 69~77ms, 후 53~58ms다. `Doroti.App.Sdk` 패키지는 1.44MB이고 그중 컴파일러가 1.40MB다. 캡처 면적은 재지 않았다.

## 1. 검토 결과와 적용 범위

### 두 실행 경로를 유지한다

| 소비자 | 빌드 결과 | 실행 경로 |
| --- | --- | --- |
| Skia 페인트, `ShaderMask`, `ImageFilter.shader`, VariableBlur | `skia-runtime`이 생성한 SkSL, uniform 순서와 자식 목록 | [FragmentProgram](Doroti/src/Doroti.Ui/WidgetBoundaryTypes.cs#L64) → [DorotiSkiaRuntimeEffects](Doroti/src/Doroti.Skia.RuntimeEffects/DorotiSkiaRuntimeEffects.cs) → `SKRuntimeEffect.CreateShader` |
| 독립 GPU 효과와 배경 캡처 | `vulkan-fragment`의 SPIR-V, `metal-fragment`의 MSL, `webgpu-fragment`의 WGSL, `webgl2-fragment`의 GLSL ES와 바인딩 | [GpuEffectProgram](Doroti/src/Doroti.Ui/GpuEffectContracts.cs) → [ISkiaGpuEffectBackend](Doroti/src/Doroti.Skia.Rendering/ISkiaGpuEffectBackend.cs) → [Vulkan](Doroti/src/Doroti.Skia.Vulkan/VulkanGpuEffect.cs), [Metal](packages/platforms/maui/Doroti.Host.Maui/AppleGpuEffects.cs), [WebGPU·WebGL2](packages/platforms/web/Doroti.Host.Web/DorotiWebWorkerSurface.GpuEffects.cs) |

- Skia는 도형의 로컬 좌표, 클립, 변환된 이미지와 자식 셰이더를 그리기 중에 사용한다. 전환 후에도 **SkSL은 빌드가 생성하는 Skia 입력으로 남는다.** 기존 페인트와 필터를 화면 캡처 패스로 바꾸거나 새 GPU 장치를 만들지 않는다. 기기에서 실행하는 효과 컴파일·파이프라인 생성과 캐시도 유지한다.
- [SceneFeatures](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.FeatureSupport.cs)와 [Web 기능 판정](packages/platforms/web/Doroti.Host.Web/BrowserSkiaCapabilities.cs)을 구분한다. `SkSL`은 RuntimeEffect, `Wgsl`은 해당 호스트의 독립 GPU 효과 실행 가능 여부를 나타낸다. WGSL로 작성했다는 이유로 기존 Skia 효과에 `Wgsl == true` 조건을 붙이지 않는다. WebGL2도 변환한 GLSL로 독립 효과를 실행한다.
- [Gem과 Book](samples/DorotiGemApp/assets/shaders)은 이미 WGSL이다. 기존 schema 1과 네 대상, C# API, 선형 필터 및 Gem의 4단 밉맵을 유지한다. 이 두 효과에 Skia 변환을 강제하지 않는다.

### 전환 대상

Git 추적 파일 7개와 템플릿의 인라인 본문 1곳을 확인했다. 아래 float 수는 Skia에서 순서대로 읽는 스칼라 개수다. 이미지 필터의 첫 두 칸은 런타임이 입력 이미지 크기로 채운다.

| 소유자와 현재 원본 | float | 자식 순서 | 보존할 동작 |
| --- | ---: | --- | --- |
| Rendering [variable_blur](Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur.sksl) | 11 | `inputImage` | Gaussian과 Fast Gaussian의 공용 패스 |
| Rendering [kawase_blur](Doroti/src/Doroti.Skia.Rendering/Shaders/kawase_blur.sksl) | 5 | `inputImage` | 실제 크기 비율을 쓰는 축소·확대 |
| Rendering [variable_blur_stage](Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur_stage.sksl) | 17 | `inputImage`, `upperImage` | 잘라낸 하위 단계의 원점 보정과 분산 보간 |
| Widgets [stretch_effect](Doroti/src/Doroti.Framework.Widgets/Shaders/stretch_effect.sksl) | 6 | `u_texture` | 가로·세로 양방향 오버스크롤 |
| Material [ink_sparkle](packages/Doroti.Material/assets/shaders/ink_sparkle.sksl) | 28 | 없음 | 터치 파동과 반짝임을 그리는 페인트 |
| [템플릿 Aurora](Doroti/templates/Doroti.Templates/content/doroti-app/assets/shaders/aurora.sksl)와 [App.cs의 CounterShaderSource](Doroti/templates/Doroti.Templates/content/doroti-app/src/App.cs#L79) | 3 | 없음 | Material 카운터가 현재 쓰는 인라인 본문을 같은 앱의 Aurora로 통합 |
| [Testbed Aurora](samples/DorotiTestbedApp/assets/shaders/aurora.sksl) | 3 | 없음 | 플랫폼 매니페스트에 등록된 앱 자산 로드. 현재 C#에서 직접 그리는 호출은 확인되지 않음 |

## 2. w1 — Doroti.Wgsl에 Skia 출력 추가

### 컴파일러와 정의

1. [Doroti.Wgsl](tools/Doroti.Wgsl/Cargo.toml)은 Naga 30.0.2를 사용하고 참고한 Urivf 출력기는 31.0.1을 사용한다. 우선 Doroti의 고정 버전에서 검증된 Naga 중간 표현을 순회하는 Rust 출력기를 추가한다. 참고 코드를 이식하면 출처와 BSD-3-Clause 고지를 보존한다. 버전 상향이 필요하면 네 GPU 출력과 바인딩 차이를 별도로 확인한다. Node·WASM 실행 계층은 필요 없다.
2. 기존 `validate | reflect | compile | generate`와 schema 1을 유지한다. schema 2는 정의 기준 `source`, 선택적인 공통 WGSL 파일 목록 `common`, `requiredBackends`, `skia` 정보를 읽는다. 정의와 실제 원본 경로가 충돌하면 빌드 오류를 낸다. 진단에는 파일, 줄·열, 대상과 실패한 연산을 포함한다. 공통 파일에서 난 오류도 원래 위치로 돌려준다.
3. Skia 전용 효과는 `fn(point: vec2f) -> vec4f` 형태의 일반 WGSL 함수를 선택한다. 독립 GPU 대상을 요청했을 때만 `@fragment` UV 진입점, 단일 입력과 프레임 uniform 규약을 검사하고 해당 정점·프래그먼트 산출물을 쓴다. 두 경로를 함께 요청하면 `entryPoint`는 GPU 진입점, `skia.entryPoint`는 공유 계산 함수다. 같은 로직을 두 번 작성하지 않는다.

**두 자식 필터의 제안 형식**은 다음과 같다. `assetId`는 C# 식별자다. 기존 `rendering.variable-blur-stage` 같은 등록 키는 `frameworkId`로 구분한다.

```json
{
  "schema": 2,
  "assetId": "VariableBlurStage",
  "frameworkId": "rendering.variable-blur-stage",
  "source": "variable_blur_stage.wgsl",
  "requiredBackends": ["skia-runtime"],
  "skia": {
    "entryPoint": "blend_stage",
    "usage": "image-filter",
    "coordinates": "local",
    "children": [
      { "name": "inputImage", "sample": "sample_lower" },
      { "name": "upperImage", "sample": "sample_upper" }
    ]
  }
}
```

### 좌표와 바인딩

- `paint`와 `image-filter`를 구분한다. `main(float2 p)`의 로컬 좌표를 계산 함수에 그대로 전달한다. 명시한 샘플 함수만 검증 후 `child.eval(point)`로 변환한다. 크기 비율·원점 이동·색 연산은 호출자에 남긴다. 좌표를 UV로 바꾸는 부분이 Skia에서 중복 적용되거나 임의의 텍스처 연산이 사라지지 않게 한다.
- WGSL의 사용자 uniform 블록은 `@group(1) @binding(0)`에 둔다. Skia의 자식은 선언 순서와 각 샘플 함수의 원본 텍스처를 대조한다. 두 번째 자식은 Skia 전용 정의에서 허용하고 기존 GPU의 예약 바인딩과 분리한다. 다중 입력을 지원하지 않는 GPU 대상도 요청하면 해당 대상의 빌드 오류로 알린다.
- WGSL의 패딩을 포함한 바이트 오프셋과 Skia의 연속 float 인덱스를 따로 생성한다. 필드별 원본명·출력명·타입·개수와 자식 순서를 기록한다. 필터는 첫 uniform `float2`와 자식 0을 필수로 두고, 계산에 쓰이지 않는 `size`도 제거하지 않는다. 페인트에는 크기를 자동 삽입하지 않는다.
- 7개 파일에 필요한 스칼라·벡터, 함수 호출, 분기, 조기 반환, 상한이 있는 반복문과 `break`, 누적 대입, 수학 함수를 우선 지원한다. 읽기와 갱신 순서, 미리 곱한 알파와 정밀도를 점검한다. GLSL 문자열 치환, 효과별 SkSL 본문 삽입, 지원하지 않는 연산의 묵시적 생략을 금지한다.
- Skia 출력은 생성된 SkSL 리소스와 C# 바인딩·등록 정보다. 기존 `GpuEffectVariant`는 비어 있지 않은 정점·프래그먼트를 요구하므로 Skia 출력을 분리한다. GPU 대상에는 기존 `Parameters.g.cs`, `Effects.<AssetId>`와 `Snapshot()`을 유지한다. 두 대상의 정보는 같은 효과 정의에서 만든다.
- Skia용 C#에는 프로그램을 가져오는 진입점과 이름으로 값을 설정하는 메서드를 생성한다. 예를 들어 Aurora의 호출자는 `SetUSize(shader, width, height)`와 `SetUPhase(shader, phase)`를 쓰고, 생성 코드가 `setFloat`의 0·1·2번을 지정한다. 이미지 필터의 자동 크기 두 칸은 공개 설정 메서드에서 제외한다. w3~w4에서 숫자 인덱스와 임시 배열을 직접 관리하는 호출부를 전환하고 기존 인덱스 순서는 회귀 테스트로 고정한다.

**w1 완료 기준** — Aurora의 3개 값, `float3` 앞뒤 패딩이 있는 필터, 서로 다른 색과 크기의 두 자식을 사용해 생성한 SkSL을 실제 SkiaSharp로 컴파일하고 출력 픽셀을 대조한다. 혼합 대상 1건으로 공통 계산 함수도 확인한다. 잘못된 자식·진입점·예약 바인딩·지원 범위 밖 연산은 `validate`와 `compile` 모두 거절한다. Gem·Book의 기존 4종 변환과 파라미터 직렬화가 유지돼야 한다.

## 3. w2 — 빌드 자동화와 설치형 SDK

### 하나의 생성 절차

현재 [Doroti.GpuEffects.targets](Doroti/src/Doroti.App.Sdk/Sdk/Doroti.GpuEffects.targets)는 앱이 명시한 `DorotiGpuEffect`만 처리한다. 출력 경로는 WGSL 파일명 기준이고, 컴파일 전에 기존 파일을 삭제하며, `CoreCompile` 직전에 C#만 추가한다. [Rendering](Doroti/src/Doroti.Skia.Rendering/Doroti.Skia.Rendering.csproj)·[Widgets](Doroti/src/Doroti.Framework.Widgets/Doroti.Framework.Widgets.csproj)·[Material](packages/Doroti.Material/Doroti.Material.csproj)은 각각 일반 .NET 프로젝트라서 App SDK만 고치면 적용되지 않는다.

| 진입점 | 연결할 작업 |
| --- | --- |
| 일반 .NET 프로젝트 3개 | 공통 효과 targets만 가져온다. 기존 `Shaders` 또는 `assets/shaders`를 각 프로젝트의 입력 루트로 등록한다. 앱의 시작 코드나 앱 SDK 전체를 가져오지 않는다. |
| [App SDK](Doroti/src/Doroti.App.Sdk/Sdk/Sdk.targets) | `assets/shaders/**/*.effect.json`을 자동 발견한다. 명시적 `DorotiGpuEffect Include="…" Definition="…"`도 같은 입력 목록에 합친다. 같은 정의는 한 번만 처리하고 충돌은 실패시킨다. 정의 없는 공통 WGSL은 독립 효과로 만들지 않는다. |
| MSBuild 리소스·C# | `AssignTargetPaths` 등 리소스 처리 전에 생성과 `EmbeddedResource` 등록을 끝내고 `CoreCompile` 전에 `Compile`을 등록한다. 생성 생략 시에도 항목을 등록한다. `EnableDefaultCompileItems=false`인 소비자, 디자인 타임, 병렬 빌드와 Clean을 확인한다. |
| 계약 조회와 실행 | `GetDorotiApplicationContract`, [launch-inputs.targets](Doroti/eng/launch-inputs.targets), [launch-identity.ps1](Doroti/eng/launch-identity.ps1)에 정의·원본·공통 파일과 도구 의존성을 반영한다. 입력 조회 자체가 컴파일을 유발하지 않게 한다. 실행 시 이전 빌드를 재사용하기 전에 변경을 감지한다. |
| 패키지·게시 | 개별 프로젝트 빌드, 솔루션, `pack`, `publish`, 플랫폼 runner가 같은 생성물을 사용한다. 빌드 생략 경로에서는 원본과 생성·패키징된 결과의 일치를 확인하고 누락·불일치 시 재빌드 필요성을 알린다. |

### 컴파일러 공급

- [Doroti.App.Sdk.csproj](Doroti/src/Doroti.App.Sdk/Doroti.App.Sdk.csproj)는 현재 targets를 패키징하지만 `doroti-wgsl` 실행 파일을 공급하지 않는다. 설치형 SDK에는 지원하는 **빌드 호스트 OS·아키텍처**별 컴파일러, 버전·해시와 라이선스를 빌드 도구로 포함한다. Windows에서 Android 앱을 빌드할 때는 Windows용 도구를 선택한다. 배포 대상 RID로 도구를 찾지 않는다.
- 명시한 `DorotiWgslTool`을 우선하고 설치본은 SDK에 동봉한 도구를 사용한다. 저장소의 프레임워크 소스 빌드에서는 동일 버전의 준비된 도구를 사용하거나, 없을 때 저장소 전용 준비 단계가 [고정 툴체인과 Cargo.lock](tools/Doroti.Wgsl)으로 `cargo build --locked`를 한 번 실행한다. 이 경우 저장소 개발 환경의 Rust 선행 조건을 문서화한다. 설치 앱 빌드에서 Cargo 실행이나 도구 다운로드는 하지 않는다.
- 컴파일러를 수정하면 저장소 준비 단계가 공통으로 새 바이너리를 만들고 병렬 프로젝트가 이를 공유한다. 입력이 없는 프로젝트에서는 도구를 조회하거나 실행하지 않는다. 프레임워크 NuGet을 참조하는 앱은 패키지에 이미 포함된 프레임워크 효과를 다시 만들지 않는다. 지원하지 않는 호스트나 잘못된 재정의에는 요구 버전과 해결 경로를 표시한다.

### 증분 빌드와 실패 처리

1. `$(IntermediateOutputPath)gpu-effects/<assetId>/` 아래에 대상별 결과, C#과 manifest를 둔다. 한 WGSL의 여러 정의·진입점을 허용한다. 프로젝트 내 ID, C# 이름, 리소스명과 출력 경로 충돌을 쓰기 전에 검사한다. 입력 루트 이탈과 링크를 통한 덮어쓰기도 막는다.
2. 원본·공통 파일의 내용과 순서, 정의, 대상·진입점, 컴파일러 바이너리, 생성 규칙 및 ABI 버전을 캐시 키에 포함한다. 전체 출력 목록과 각 해시를 확인한다. 내용이 같으면 컴파일과 파일 쓰기 모두 0회다. 공유 파일을 바꾸면 사용하는 효과만 갱신한다.
3. 임시 디렉터리에 전부 생성하고 검증 후 교체한다. 실패·취소 시 이전 정상본이 남아 있어도 해당 빌드에는 사용하지 않는다. 삭제·이름 변경 때는 이전 목록에서 생성기가 소유한 파일만 정리한다. 마지막 효과를 없앤 경우도 처리한다. 임시 폴더와 잠금은 종료 시 해제한다.

**w2 완료 기준** — 최초 빌드, 동일 입력 재빌드, 원본·정의·공통 파일·컴파일러 변경, 삭제, 출력 일부 누락, 실패 후 수정과 병렬 빌드를 확인한다. [독립 소비자 검증](Doroti/eng/release_candidate_v2.py)에서 저장소 밖의 설치형 SDK 앱을 Cargo 없이 빌드하고, 앱 배포물에는 컴파일러와 불필요한 변환 결과가 없는지 확인한다.

## 4. w3 — 프레임워크 등록과 VariableBlur 전환

### 로딩과 자산 무결성

- [RenderingShaderAssets](Doroti/src/Doroti.Skia.Rendering/RenderingShaderAssets.cs), [WidgetsShaderAssets](Doroti/src/Doroti.Framework.Widgets/WidgetsShaderAssets.cs), [MaterialShaderAssets](packages/Doroti.Material/src/MaterialShaderAssets.cs)의 명시적 `Register()`와 소유 어셈블리를 유지한다. 하드코딩한 해시·uniform·sampler 배열은 효과별 생성 C#으로 대체한다. w3에서 Rendering에 먼저 적용하고 나머지는 w4에서 전환한다.
- [FrameworkShaderManifest와 Loader](Doroti/src/Doroti.Ui/FrameworkShaderAssets.cs)는 현재 `AdaptedSourceSha256`을 임베딩된 바이트와 비교한다. WGSL 원본·정의의 해시와 생성한 SkSL의 해시를 분리하고 실제 로더는 **패키징된 바이트의 해시**를 검사한다. 기존 명세를 읽을 수 있도록 필드 의미와 버전을 구분한다. 중복 소유자·다른 ABI의 재등록 거절, 프로그램 캐시와 진단을 유지한다.
- 로더의 `ValidateAbi`와 런타임의 `ReadUniformDeclarations`가 인식하는 타입 범위가 다르다. 생성 경로는 동일한 메타데이터를 기준으로 이름·순서·타입·자식 수를 검사하고 Skia가 실제 컴파일한 uniform과 자식 목록도 대조한다. 공개 `FragmentProgram.fromSource`와 기존 직접 입력에 대한 검증은 유지한다. AOT에서도 어셈블리 탐색 없이 등록한다.
- [이미지 필터 렌더러](Doroti/src/Doroti.Skia.RuntimeEffects/DorotiSkiaImageFilterRenderer.cs)의 동일 GPU 컨텍스트 캡처·재사용과 [효과 캐시](Doroti/src/Doroti.Skia.RuntimeEffects/DorotiSkiaRuntimeEffects.cs#L339)의 소스 해시·백엔드·세대·소유자 구분을 유지한다. 효과 생성 실패 뒤 재시도와 컨텍스트 교체 시 해제를 확인한다.

### 세 패스의 보존 조건

Gaussian과 단계 합성에서 같은 기울기·sigma 계산은 `common`으로 공유한다. [가변 블러](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.cs#L195)의 축 벡터와 [Kawase](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Kawase.cs)의 단계별 좌표 계산은 기존 C#에 둔다. 변환 전의 유한값·정밀도 검사를 유지하고 계산 결과를 생성 바인딩에 전달한다.

| 순서 | 코드와 전환 작업 | 비교할 핵심 동작 |
| --- | --- | --- |
| 1 | [Gaussian·Fast Gaussian](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.cs)에서 `rendering.variable-blur`를 생성물로 교체 | `size → ramp → sigmas → axis → samples → fastKernel` 순서, 기울기 방향을 먼저 처리하는 두 패스, sigma 0, 64회 상한, 인접 탭 결합과 작업 픽셀 sigma 2~3의 혼합 |
| 2 | [KawaseBlurPass](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Kawase.cs)에서 `rendering.kawase-blur` 전환 | 홀수 크기의 실제 입력·출력 비율, 선형 Clamp, 축소 5개·확대 8개 표본과 가중치, 단계별 보정 sigma |
| 3 | 같은 렌더러의 `rendering.variable-blur-stage` 전환 | 자식 0에 하위 이미지, 1에 상위 이미지. `lowerOffset`은 하위에만 적용한다. 제곱한 sigma로 보간하고 반열린 구간과 `Plus` 합성에서 틈·중복을 막는다. |

[공개 기본값과 커널 선택](Doroti/src/Doroti.Ui/ImageFilter.VariableBlur.cs), [적응형 해상도](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Adaptive.cs), [영역 원점](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Region.cs), [캡처 범위](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Capture.cs)는 유지한다. Dual Kawase에서 약한 sigma, 다른 타일 모드, 지원 범위 밖 변환·반경에 적용하는 기존 Gaussian 대체와 진단도 보존한다. 변환기 오류가 이 대체 처리에 가려지면 실패다.

**w3 완료 기준** — [CupertinoApp2의 VariableBlurPage](samples/DorotiCupertinoApp2/src/VariableBlurPage.cs)에서 `full`, `adaptive`, `fast`, `fixed`, `kawase`를 비교한다. 보조 사례로 가로·세로·역방향, 회전, 홀수 해상도와 잘린 경계, 반투명 입력, 백드롭과 자식 필터를 확인한다. 픽셀·패스 수·캡처 면적 비교는 w5 기준을 따른다.

## 5. w4 — Widgets·Material·템플릿·Testbed

### Flutter에서 옮긴 효과

| 항목 | 작업과 확인 방법 |
| --- | --- |
| [StretchEffect](Doroti/src/Doroti.Framework.Widgets/stretch_effect.cs) | `widgets.stretch-effect`에 생성한 필터를 등록한다. 폭·높이 자동 주입, 2~5번 인덱스의 강도·X·Y·보간값을 보존한다. 양축, 양·음·0 강도, 자식 경계, 셰이더 미지원 시 기존 Transform 동작을 확인한다. |
| [InkSparkle](packages/Doroti.Material/src/ink_sparkle.cs) | `material.ink-sparkle`을 자식 없는 페인트로 생성한다. 기존 `setFloat(0..27)`과 생성 바인딩을 대조한다. 음수 좌표의 `mod`는 `x - y * floor(x / y)` 의미를 유지한다. 고정 `turbulenceSeed`로 시작·확산·소멸 시점의 중심, 반경, 파동, 노이즈와 알파를 비교한다. 테스트에서 효과를 직접 선택한다. |

두 효과의 Flutter 키·원본 경로·SHA-256, 저작권과 라이선스, 기존 지원 대상 목록을 보존한다. [DartToCSharp](tools/Doroti.DartToCSharp)에는 현재 확인한 범위에서 Urivf와 같은 SkSL 파일 생성기가 없다. 일반 빌드에 Flutter 체크아웃을 요구하지 않는다. 재생성 시 이전 호출이 되살아나는 경우 해당 변환 규칙과 테스트를 수정한다.

### 앱의 생성 자산과 플랫폼 매니페스트

현재 [Runner SDK](Doroti/src/Doroti.Runner.Sdk/Sdk/Sdk.targets#L36)는 RID 전용 또는 기본 매니페스트를 runner 어셈블리에 넣는다. [DorotiApplicationBoundary](Doroti/src/Doroti.Hosting/DorotiApplicationBoundary.cs#L159)는 실제 리소스를 앱 어셈블리에서 읽고 길이와 SHA-256을 비교한다. 템플릿과 Testbed의 `application-manifest*.json` 각 11개에 Aurora 정보가 들어 있어, 셰이더 파일만 교체하면 이전 해시가 남는다.

1. 빌드 시 앱 어셈블리에 **생성한 셰이더 리소스 목록 하나**와 실제 SkSL 바이트를 임베딩한다. 목록에는 키, 종류, 논리 리소스명, 길이와 SHA-256을 쓴다. 기존 Aurora 키는 생성 목록에서 유지하고 앱 코드는 생성한 상수나 바인딩으로 참조한다. 실제 프로그램 본문은 C# 문자열과 리소스에 중복 저장하지 않는다.
2. `DorotiApplicationBoundary.Load`와 `Create`의 공통 초기화에서 앱 어셈블리의 목록을 한 번 병합한다. 기존 JSON 소스 생성 컨텍스트를 확장해 AOT를 지원한다. 중복 키·리소스 누락·해시 불일치는 명시적으로 거절한다. 목록 없는 기존 앱, RID 검증, 플러그인·폰트·번역·플랫폼 뷰는 그대로 유지한다.
3. 기존 매니페스트 22개에서 Aurora 수동 항목만 제거한다. 이후 빌드가 추적 중인 JSON을 다시 쓰지 않게 한다. 동일한 앱 DLL을 서로 다른 runner에서 읽어도 같은 생성 자산이 해석돼야 한다.
4. [템플릿](Doroti/templates/Doroti.Templates/content/doroti-app)은 Material 분기에서 `CounterShaderSource`와 직접 `fromSource` 호출을 없앤다. 생성 프로그램을 한 번 로드해 `ShaderMask`에 사용하고 폭·높이·`count × 0.4`를 전달한다. 비동기 로드 중 표시, 로드 후 재그리기와 해제를 처리한다. 표시 문구를 WGSL 예제에 맞춘다. [템플릿 조건](Doroti/templates/Doroti.Templates/content/doroti-app/.template.config/template.json)에 따라 사용하지 않는 Widgets·Cupertino 앱에는 Aurora 입력을 넣지 않는다.
5. [Testbed](samples/DorotiTestbedApp/DorotiTestbedApp.csproj)에도 독립 빌드 가능한 Aurora WGSL과 정의를 둔다. 검증에서 `FragmentProgram.fromAsset`을 통해 실제 등록 키를 읽고 위상에 따른 출력 변화를 확인한다. 매니페스트에 이름만 있는 상태를 화면 검증으로 세지 않는다.

**w4 완료 기준** — 설치한 [Doroti.Templates](Doroti/templates/Doroti.Templates/Doroti.Templates.csproj)에서 `dotnet new doroti-app --design material`, `widgets`, `cupertino`를 각각 생성해 빌드한다. Material에서는 버튼을 눌러 색과 숫자가 바뀌어야 한다. WGSL만 수정한 뒤 새 해시와 화면이 반영되고 이전 JSON의 수동 변경은 없어야 한다. Testbed의 기본 매니페스트와 RID 전용 매니페스트를 모두 검사한다.

## 6. w5 — 정리와 최종 검증

### 정리할 코드와 유지할 코드

- 전환한 7개 `.sksl`, 템플릿 인라인 본문, 수동 등록 배열·해시, 각 프로젝트의 기존 파일 임베딩을 제거한다. [App SDK의 `*.sksl` 자동 임베딩](Doroti/src/Doroti.App.Sdk/Sdk/Sdk.targets#L10)은 외부 앱의 호환성 영향을 점검한다. 기존 앱의 명시적 리소스와 `fromSource`·`fromAsset`은 유지하고, 기존 자동 포함이 필요한 경우에만 호환 경로를 격리해 생성물과 중복 등록을 막는다.
- [컴파일러의 정점 코드](tools/Doroti.Wgsl/src/lib.rs#L9)와 [WebGPU 밉맵 코드](packages/platforms/web/Doroti.Host.Web/Web/doroti.webgpu.ts#L49)는 엔진 내부 WGSL 파일로 분리하고 각각 Rust 빌드와 Web 호스트 빌드에 포함한다. WebGL2 정점은 같은 WGSL에서 생성하되 Y 방향, 정점 인덱스, varying 이름과 링크를 확인한다. [Android 외부 텍스처 브리지](packages/platforms/maui/Doroti.Host.Maui/AndroidSurfaceTextureEntry.cs#L207)의 GLES 전용 `samplerExternalOES` 처리는 이번 UI 효과 전환 범위에서 제외한다.
- [컴파일러 가이드](tools/Doroti.Wgsl/README.md), [한국어](README.ko.md)·[영문](README.md) 시작 가이드, SDK와 템플릿 예제를 갱신한다. 저장소 개발 환경과 설치 앱의 준비 조건, Skia 페인트·필터와 독립 GPU 효과의 선택 방법, 지원하지 않는 문법과 진단을 설명한다. 생성 파일은 중간 출력에만 두고 템플릿 패키지에는 편집 가능한 원본·정의만 공급한다.

### 검증 순서와 판정

먼저 코드·호출 관계와 바인딩을 분석하고 변경을 적용한 뒤, 해당 단계에 필요한 검사부터 실행한다. 단계별로 기존 원본을 제거하기 직전에 같은 환경에서 비교 기준을 확보한다. 아래는 **구현 후 실행할 항목**이다.

| 범위 | 검증 | 통과 기준 |
| --- | --- | --- |
| w1 컴파일러 | Rust 테스트와 생성 결과를 읽는 SkiaSharp 테스트 추가 | 자식 0·1·2개, 패딩, 두 대상의 출력, 오류 위치, 손상된 SkSL 거절 후 정상 프로그램 복구 |
| w2 빌드 | SDK·개별 프로젝트·앱을 깨끗한 상태와 재빌드 상태로 비교 | 변경 없음은 컴파일·파일 쓰기 0회, 공유 파일 변경은 관련 효과만 재생성, 누락·삭제·취소 후 오래된 결과 사용 0건 |
| w3~w4 렌더링 | [렌더링 테스트 실행기](Doroti/tests/Doroti.Skia.Rendering.Tests/Program.cs)에 효과 사례를 추가하고 실제 앱에서 재확인 | 동일 입력의 전후 화면에서 채널별 최대·평균 차이와 변경 픽셀 수를 기록한다. 차이 0을 우선하고 정밀도 차이는 위치·원인과 허용 근거를 남긴다. 경계 이음새, 상하 반전, 색 번짐과 자식 순서 오류는 허용하지 않는다. |
| w4 패키지 | 설치형 SDK·템플릿, Testbed, Gem·Book의 생성 C#과 앱 자산 로드 | 저장소 상대 경로나 별도 변환 명령 없이 동작한다. NuGet 소비자, AOT·트리밍 게시본에서 소유 어셈블리와 리소스 검사를 통과한다. |
| w5 실행 환경 | Windows 앱의 Graphite/Vulkan과 Web의 WebGPU·WebGL2를 먼저 확인한다. Android는 실제 앱, Apple은 Metal 호스트, Linux는 해당 Skia 호스트에서 확인한다. | 백엔드별로 Skia 효과와 지원하는 독립 GPU 효과 결과를 분리한다. 호스트 미지원, 장치 미확보와 실행 실패를 구분한다. 컴파일 성공만으로 기기 실행을 통과 처리하지 않는다. |
| w5 비용 | 같은 기기·배율·장면에서 첫 표시와 반복 프레임을 나눠 [블러 진단](Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.VariableBlur.Profile.cs), 컴파일 횟수, 캡처 면적, 패스 수, 패키지 크기를 비교 | 동일 컨텍스트의 반복 프레임에서 재컴파일·추가 전체 화면 패스·새 CPU 픽셀 읽기 0회. CPU 기록 시간과 GPU 시간을 구분하고 미측정 값은 비워 둔다. |

**저장소 루트에서 쓸 기본 명령**은 다음과 같다. 새 테스트를 각각 Cargo와 기존 실행형 C# 테스트 프로젝트에 연결한 뒤 해당 단계에서 실행한다.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 cargo test --locked --manifest-path tools/Doroti.Wgsl/Cargo.toml
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build Doroti/Doroti.Editor.slnx
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Skia.Rendering.Tests
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiGemApp/DorotiGemApp.csproj
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiTestbedApp/DorotiTestbedApp.csproj
git ls-files '*.sksl'
rg -n 'half4\s+main\s*\(|float4\s+main\s*\(|CounterShaderSource' Doroti/src Doroti/templates packages samples
```

[저장소 지침](.github/copilot-instructions.md)에 따라 테스트별 제한 시간은 20분, 반복은 통상 30회 이내로 둔다. 임시 비교 파일과 검증용 설치본을 누적하지 않는다. 과거 기록과 빌드 산출물은 직접 작성한 셰이더 수에 포함하지 않는다.

**완료 보고**에는 w1~w5 상태, 직접 작성한 파일·인라인 본문·수동 변환 단계의 잔여 수, 변경 감지 결과, 설치형 SDK 검증, 플랫폼별 화면·비용 비교와 미검증 항목을 기록한다. 이 문서를 작성한 시점에는 코드와 빌드 경로만 검토했으며 제품 구현·실행 결과는 없다.
