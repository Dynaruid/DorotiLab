# Web 로드 · 시작 성능 개선 요약

원본 `work2.md` · 계획과 측정 2026-12-21 · 셰이더 후속 2026-12-22 KST · 저장소 기준 `4d94fefa` · 대상 net10 Mono Web(threaded · compatible) · 보관 2026-12-28 KST

**계획한 W1~W4를 모두 끝냈다.** 재방문에서 지문 붙은 런타임 자산은 서버에 요청하지 않는다. 왕복 지연이 있는 조건에서 `dotnet.native.wasm` 요청이 약 0.37초 앞서 나가고, 스플래시는 첫 페인트에 보인다. Gem의 Windows Chrome 첫 방문은 보석 셰이더 링크 때문에 첫 프레임이 50~70초였는데, 셰이더를 고치고 링크를 비동기로 걸어 책은 약 2.4초, 광선 추적한 돌은 약 4.6초에 나온다. AOT 범위를 줄이는 안은 효과가 작아 기본값으로 채택하지 않았다.

계획할 때의 가정 두 가지는 측정에서 틀린 것으로 드러났다.

- **.NET 로더는 이미 캐시를 쓰고 있었다.** .NET 10 boot 설정은 `wasmNative` · `icu` · `coreAssembly`에 `cache: "force-cache"`를 붙이고, Doroti 앱의 어셈블리는 모두 `coreAssembly`다. 이전 기록의 "재로드 13 MB"는 측정 서버의 `no-store` 때문이었다. 그래서 W1의 효과는 주로 서버 쪽에서 나온다.
- **셰이더 컴파일은 세션마다가 아니라 첫 방문에 한 번 든다.** Chrome은 같은 프로필에서 컴파일 결과를 디스크에 캐시한다.

## 측정 도구

- [serve-publish.mjs](../../../../packages/platforms/web/tests/serve-publish.mjs) `--cache production`: 아래 공통 규칙, sha256 `ETag`, 304, br → gzip 선택. 기본값은 전과 같은 `no-store`다.
- [measure-execution.mjs](../../../../packages/platforms/web/tests/measure-execution.mjs): 캐시 세 칸(새 브라우저, 같은 페이지 재로드, 같은 프로필의 새 페이지), `--network=loopback,rtt150`, `--modes`, `--compare-interpret`. 요청 · 304 수, wasm 요청 시작, 스플래시와 FCP, 첫 3초의 paint · commit을 기록한다.
- [cache-contracts.mjs](../../../../packages/platforms/web/tests/cache-contracts.mjs), [measure-gem-scenes.mjs](../../../../packages/platforms/web/tests/measure-gem-scenes.mjs).

## 전후 비교

Testbed AOT auto 게시본, headless Chromium 158(SwiftShader), production 캐시 규칙, 칸마다 3회의 중앙값이다. RTT 150 ms 칸은 CDP 에뮬레이션(10 Mbps)이다.

| threaded 칸 | 첫 프레임 | `dotnet.native.wasm` 요청 시작 | 스플래시가 보인 시각 | 지문 `_framework` 서버 요청 |
| --- | --- | --- | --- | --- |
| 루프백 · 새 브라우저 | 3438 → 3226 ms | 214 → 186 ms | 126 → 116 ms | 63 → 63 |
| 루프백 · 새 페이지 | 2025 → 2029 ms | 150 → 121 ms | 97 → 86 ms | 1 → 0 |
| RTT 150 · 새 브라우저 | 20169 → 19803 ms | 2384 → 2019 ms | 790 → 453 ms | 63 → 63 |
| RTT 150 · 재로드 | 5171 → 4797 ms | 2117 → 1743 ms | 710 → 370 ms | 1 → 0 |
| RTT 150 · 새 페이지 | 5248 → 4806 ms | 2150 → 1781 ms | 743 → 396 ms | 1 → 0 |

- compatible의 RTT 150 칸은 새 브라우저 19780 → 19389 ms, 새 페이지 5046 → 4697 ms다. 이쪽은 런타임 먼저 시작(W2-2)이 없으므로 차이는 modulepreload와 정적 스플래시에서 온다.
- RTT 150 · 새 브라우저의 첫 프레임은 16.4 MB를 10 Mbps로 받는 시간(약 13 s)이 대부분이다.
- 재방문에 남은 비용은 `_content/*` 등 이름이 고정된 파일의 304 재확인 약 75건이다. 더 줄이려면 호스트 모듈에 지문을 붙이거나 번들링해야 한다.
- 루프백 · 새 페이지 threaded의 managedPaint p95(9.9 → 12.9 ms)는 10% 검토 기준을 넘었지만 반복별 값이 겹치고 paint 경로를 바꾸지 않았다. 하드웨어 GPU 측정에서는 ±4% 안이어서 잡음으로 보았다.

## W1 · 캐시 정책

세 서버(로컬 미리보기, 터널 nginx, 테스트 서버)가 같은 규칙을 쓴다.

| 대상 | `Cache-Control` |
| --- | --- |
| `_framework/` 아래의 지문(`.<소문자 · 숫자 10자>.`) 파일과 그 `.br` · `.gz` | `public, max-age=31536000, immutable` |
| `doroti.runtime-profile.json` | `no-store` |
| 그 밖(`index.html`, `_content/*`, `doroti_bootstrap.js`) | `no-cache` |

- 런타임 생성 두 곳에 `disableNoCacheFetch`를 넣고 Doroti ICU 로더의 `cache: "no-cache"`를 뺐다. 재방문 때 남아 있던 ICU 304 한 건이 없어졌다.
- 로컬 미리보기는 전에 `no-store`라 방문마다 전부(Testbed br 약 14 MB)를 다시 받았다. [WebPreviewServer.cs](../../../../helpers/deploy-helper/Doroti.DeployHelper/WebPreviewServer.cs)의 `WebCachePolicy`가 규칙과 br · gzip 선택을 맡는다.
- 터널 nginx는 brotli 모듈이 든 이미지([web.Dockerfile](../../../../helpers/deploy-helper/cloudflared/web.Dockerfile))로 바꿨다(Gem native wasm gzip 12.3 MB → br 8.1 MB). `location`마다 `add_header`를 두지 않고 server 단계의 `map`과 `add_header` 하나로 COOP · COEP · CORP와 함께 붙여, 격리 헤더가 빠지는 상속 문제를 피했다.
- 확인: 다시 게시한 뒤 재로드하면 바뀐 지문 파일 25개만 받고 SRI 오류가 없다. `browser-smoke.mjs`는 Chrome과 Firefox에서, 계약 테스트는 27/27 · 30/30 · 38/38로 통과했다. 터널은 compose의 `web` 서비스를 로컬에 띄워 확인했고 공개 터널은 열지 않았다. watch(핫 리로드)는 보지 않았다.

## W2 · 시작 순서

- **정적 스플래시.** 템플릿과 샘플의 `index.html`에 스플래시 마크업을 넣었다. 스크립트를 모두 막아도 그려지고, loader는 그 요소를 이어받는다. 실패 때의 재시도 버튼과 동작 줄이기 처리는 전과 같다.
- **런타임 먼저 시작(threaded).** loader가 실행 모드를 고른 직후 `import("./doroti.web.js")`와 런타임 생성을 동시에 시작한다. 렌더러 시작 검사, WebGL2 확인, dotnet URL 해석은 [doroti.web.startup.ts](../../../../packages/platforms/web/Doroti.Host.Web/Web/doroti.web.startup.ts)에 모았다.
- **modulepreload.** [MergeWebPublish.cs](../../../../packages/platforms/build/MergeWebPublish.cs)의 `DorotiWebModulePreload` 작업이 게시 검증 단계에서 정적 import 그래프 36개를 `index.html`에 넣고 압축본과 endpoints 매니페스트를 갱신한다. `DorotiWebModulePreload=false`로 끈다.
- 번들러는 도입하지 않았다. 첫 방문에 남은 직렬 단계는 HTML → bootstrap → 런타임 프로필 → `dotnet.js` → wasm이다.

## W3 · 시작 폰트

폰트 대기는 체감상 크지 않아 작은 정리만 했다. 폰트를 JS에서 미리 받는 설계는 하지 않기로 했다.

- Gem은 [WebFonts.cs](../../../../samples/DorotiGemApp/web/WebFonts.cs)에서 `DefaultFamily = "Source Serif 4"`와 `LoadDefaultFontsFromCdn = false`를 지정했다. 시작할 때 외부 요청이 없고, 한글처럼 필요한 글자가 나올 때만 Noto 부분집합을 받는다. `AssetsOnly`는 대체 글꼴 다운로드까지 꺼서 한글이 빈칸으로 나오므로 쓰지 않았다.
- 템플릿과 샘플의 `index.html`에 쓰는 CDN에 맞춰 preconnect를 넣었다. 효과는 따로 재지 않았다.

## W4 · 엔진

**W4-1 AOT 범위: 기본값으로 채택하지 않는다.** `DorotiWebInterpretAssemblies` 목록 속성을 만들었고 값은 WebCIL 캐시 식별자와 런타임 프로필 provenance에 들어간다. 후보 여섯 개(`System.Text.RegularExpressions`, `Microsoft.AspNetCore.Components.WebAssembly`, `Microsoft.JSInterop`, `System.Net.Http`, `System.IO.Compression`, `System.Private.Uri`)를 한꺼번에 인터프리터로 돌려 비교했다(Radeon 780M, ANGLE D3D11, 5회 중앙값).

| 항목 | AOT 전부 | 여섯 개 인터프리터 |
| --- | --- | --- |
| `dotnet.native.wasm` raw · br | 48.64 MB · 9.86 MB | 46.49 MB · 9.46 MB |
| boot 파일 전체 raw · br | 65.71 MB · 14.44 MB | 63.56 MB · 14.10 MB (−2.4%) |
| 첫 프레임(새 브라우저 · 새 페이지) | 3480 · 1997 ms | 3553 · 1971 ms |
| 스크롤 managedPaint p95 · 입력 → commit p95 | 8.1 · 88.2 ms | 8.1 · 87.8 ms |

줄어드는 양이 boot 전체의 2.4%에 그쳐 크기 조건에서 기각했다. 속성은 opt-in으로 남는다.

**W4-2 터널의 WebKit 전용 변형: 하지 않는다(2026-12-21 결정).** 터널 게시는 Safari 때문에 Widgets · Rendering · Runtime을 인터프리터로 돌리며, 같은 링크를 여는 Chrome과 Android도 그 빌드를 받는다.

**W4-3 첫 셰이더 컴파일.** 하드웨어 GPU에서 Gem 터널 게시본의 첫 방문 첫 프레임이 49.7–62.3 s였다. 원인은 Gem 효과의 GLSL(37 KB) 링크로, ANGLE이 HLSL로 옮긴 셰이더를 D3D 컴파일러가 컴파일하는 시간이다. 보석은 첫 프레임에 나오므로 스플래시 동안 미리 그리는 워밍업은 도움이 되지 않는다. 대신 두 가지를 했다(2026-12-22).

1. **셰이더.** D3D 컴파일러는 함수 호출을 모두 펼쳐 넣으므로, 비용은 무거운 함수(`hull` 사본 하나에 약 4 s)가 몇 번 복사되느냐를 따랐다. [gem.wgsl](../../../../samples/DorotiGemApp/assets/shaders/gem.wgsl)에서 `fs_main`의 광선들과 `trace`의 반사를 각각 루프 하나로 합쳐 `trace` · `hull` · `seen`이 한 곳에서만 불리게 했다. 새 프로필의 링크가 **45.9–47.2 s → 2.5–3.0 s**가 됐고, 앱의 uniform 21가지에서 픽셀 차이는 1/255 이하다. 루프 상한을 uniform으로 두기(54 s), 분기 없는 `cut`(62 s), 면을 표로 돌리는 범용 `hull`(링크 2.5 s지만 GPU 1.7–2배 느림)은 기각했다.
2. **비동기 링크.** `ISceneHostCapability`에 `PrepareGpuEffectAsync(GpuEffectProgram)`을 더했다. 웹에서는 `KHR_parallel_shader_compile`이 있으면 `COMPLETION_STATUS_KHR`를 16 ms마다 확인하고, 준비 중인 효과를 그리려는 프레임은 child만 그린다. Gem은 시작할 때 효과를 준비하고 끝날 때까지 `GemOutline`의 윤곽 돌을 그린다. 동기 링크는 GPU 프로세스 전체를 막아 다른 canvas가 2,333 ms 동안 프레임을 내지 못했고, 병렬 링크에서는 가장 긴 프레임이 17 ms였다. WebGPU는 `createRenderPipelineAsync`로 같은 일을 하지만 측정하지 않았다.

| 새 프로필 | 원래 셰이더 | 새 셰이더, 동기 링크 | 새 셰이더, 비동기 링크 |
| --- | --- | --- | --- |
| 첫 프레임 | 69.0–71.3 s | 4.13–4.23 s | 2.35–2.48 s |
| 광선 추적한 돌이 보인 시각 | 첫 프레임과 같음 | 첫 프레임과 같음 | 4.47–4.81 s |
| 첫 3 s의 최대 paint | 66.2–68.6 s | 2.7–4.2 s | 323–355 ms |
| 같은 프로필 새 페이지의 첫 프레임 | 1.85–4.43 s | 1.66–1.93 s | 1.40–1.48 s |

조건은 Radeon 780M, ANGLE D3D11, threaded WebGL, 매번 새 프로필이다. 새 셰이더 두 칸의 첫 프레임은 `measure-gem-ready.mjs` 값이고, `measure-gem-scenes.mjs`로는 5.0–7.0 s와 2.22–2.37 s였다. 책이 먼저 나오는 대신 광선 추적한 돌은 동기 링크보다 0.3–0.6 s 늦다.

**W4-4.** WebGL2 지원 여부만 보고 버리던 context를 `WEBGL_lose_context`로 바로 놓고 결과를 기억한다.

## 작업 중 발견한 것

- deploy-helper의 auto AOT 게시(Testbed)는 처음부터 빌드하면 약 28분이 걸려 20분 제한을 넘는다. 자식 게시와 병합을 직접 돌려야 한다.
- 같은 `--artifacts-path`로 셰이더만 바꿔 다시 게시하면, 복사한 `gem.wgsl`의 수정 시각이 이전 빌드 출력보다 오래된 경우 이전 GLSL이 그대로 들어간다.
- `browser-gpu-effect-failure.mjs`의 renamed 장면은 이 작업 전 코드에서도 실패한다. 원인은 보지 않았다.
- Carousel에서 `browser-smoke.mjs`가 `SpecialNumberValuesNotSupported`(NaN · Infinity의 JSON 직렬화)로 실패한다. 이번 변경과 무관하다.
- 터널 출력 폴더에 이전 게시의 지문 파일이 쌓인다(Gem 폴더 263 MB). 로드 성능과는 무관하다.

입력 지연(compatible 입력 → commit p95)은 [다음 베타 계획](../09/next-beta-plan.md)의 M2 범위이고, net11 · Safari 장시간 응답성 · CoreCLR WASM은 다루지 않았다.

측정 원본은 `Doroti/artifacts/web-perf/`의 삭제 가능한 로컬 산출물이다. 근거 표, 완료 기준별 확인 방법과 전체 수치가 담긴 원문은 `git show 0d33d3c0:work2.md`로 볼 수 있다.
