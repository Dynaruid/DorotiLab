# Web 로드·시작 성능 개선

2026-12-21 KST · 저장소 기준 **`4d94fefa`** · 대상: net10 Mono Web(threaded · compatible) · [근거](#0-근거) · [측정 준비](#1-측정-준비) · [W1 캐시](#w1-캐시-정책) · [W2 시작 순서](#w2-시작-순서) · [W3 폰트](#w3-시작-폰트) · [W4 엔진](#w4-엔진) · [순서](#순서와-완료-기준) · [결과](#결과)

**재방문이 느린 것은 캐시가 꺼져 있어서이고, 첫 방문이 느린 것은 가장 큰 다운로드가 늦게 시작해서다.** 런타임 자산은 모두 내용 해시가 든 파일명과 SRI를 갖는데도, .NET 로더와 배포 서버가 매번 다시 받거나 다시 확인하게 만든다. 첫 방문에서는 brotli 8 MB인 `dotnet.native.wasm` 요청이 JS 모듈과 설정 파일을 여덟 번쯤 직렬로 주고받은 뒤에야 나간다. 엔진 쪽에서는 모든 어셈블리를 AOT한 38.5 MB native wasm과, 세션마다 처음 쓰는 셰이더의 컴파일이 다음 후보다. W1은 변경이 작고 위험이 낮으므로 먼저 하고, W2~W4는 측정으로 효과를 확인하며 진행한다.

**결정 (2026-12-21).** 터널 게시본에 WebKit 전용 변형을 따로 두지 않는다([W4-2](#w4-엔진)). 시작 폰트 대기는 사용해 보며 크게 느껴지지 않았으므로, W3는 작은 정리만 남기고 마지막 순서로 미룬다. 폰트를 JS에서 미리 받는 설계(W3-3)는 하지 않는다.

## 0. 근거

아래 수치는 게시본 파일과 기존 기록에서 읽은 것이다. 이 문서를 쓰면서 브라우저를 실행하지는 않았다.

| 항목 | 확인한 것 | 출처 |
| --- | --- | --- |
| 게시본 크기 | Gem AOT threaded 터널 게시본의 boot 설정이 가리키는 파일은 63개로, raw 53.0 MB · brotli 11.8 MB다. `dotnet.native.wasm` 하나가 38.5 MB(br 8.1 MB, gzip 12.3 MB)이고, 다음은 `DorotiGemApp.wasm` 3.3 MB, `System.Private.CoreLib.wasm` 1.8 MB다. | `Doroti/artifacts/gem-web-aot-net10-release-threaded-tunnel/publish/wwwroot/_framework/dotnet.235ih6mjkl.js`의 boot JSON |
| 기존 측정의 캐시 조건 | 새 브라우저 전송 15.4–16.7 MB, 같은 페이지 재로드 13.1–14.4 MB. 측정 서버가 모든 응답에 `no-store`를 붙이므로 이 기록은 캐시 효과를 재지 않았다. | [next-beta-measurements.json](history/26/12/09/next-beta-measurements.json) · [serve-publish.mjs:40](packages/platforms/web/tests/serve-publish.mjs#L40) · [measure-execution.mjs:196](packages/platforms/web/tests/measure-execution.mjs#L196) |
| .NET 로더 | `config.disableNoCacheFetch`가 없으면 boot 자원마다 `fetch(url, { cache: "no-cache", integrity })`로 요청한다. | 위 `dotnet.*.js` |
| Doroti ICU 로더 | 같은 `cache: "no-cache"`를 쓴다. | [doroti.web.execution.ts:150](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.execution.ts#L150) |
| SDK가 선언한 정책 | 게시본의 `*.staticwebassets.endpoints.json`은 지문 붙은 `_framework/*`에 `max-age=31536000, immutable`을, `index.html` · `_content/*` · `doroti.runtime-profile.json`에 `no-cache`를 선언하고 br · gzip 선택자를 둔다. | `publish/DorotiGemApp.Web.staticwebassets.endpoints.json` |
| 서버 | devserver는 `MapStaticAssets`로 이 매니페스트를 따른다. 로컬 미리보기는 모든 응답에 `no-store`를 붙이고, `UseStaticFiles`라 `.br` · `.gz`를 고르지 않는다. 터널 nginx는 모든 응답에 `no-cache`를 붙이고 `gzip_static`만 쓴다. | [devserver Program.cs:108](packages/platforms/web/devserver/Program.cs#L108) · [WebPreviewServer.cs:43](helpers/deploy-helper/Doroti.DeployHelper/WebPreviewServer.cs#L43) · [nginx.conf](helpers/deploy-helper/cloudflared/nginx.conf) |
| 시작 순서 | `index.html → doroti_bootstrap.js → doroti.loader.js → 의존 3개 → doroti.runtime-profile.json → doroti.web.js(155 KB) → 의존 28개 → 3개 → dotnet.js → dotnet.native.wasm`. `_content`의 JS는 번들링되지 않은 43개 파일이다. 스플래시는 loader의 의존 모듈이 도착한 뒤 JS가 만든다. | [doroti.loader.ts:36-59](packages/platforms/web/Doroti.Host.Web/Web/doroti.loader.ts#L36-L59) · 게시본 `_content/Doroti.Host.Web` |
| 시작 폰트 | 런타임이 뜬 뒤 폰트를 모두 받아야 첫 뷰를 만든다. 기본값이 `LoadDefaultFontsFromCdn = true`라서, `DorotiWebFontOptions`를 지정하지 않은 Gem도 fonts.gstatic.com에서 Roboto TTF 세 개를 받는다. Testbed는 `ko` preload로 Noto Sans KR 전체와 jsDelivr의 WOFF2 디코더까지 받는다. | [DorotiWebWorkerRunner.cs:52-59](packages/platforms/web/Doroti.Target.Web.browser-wasm/DorotiWebWorkerRunner.cs#L52-L59) · [BrowserFontFallbackLoader.cs:12](packages/platforms/web/Doroti.Host.Web/Fonts/BrowserFontFallbackLoader.cs#L12) · [Testbed WebFonts.cs](samples/DorotiTestbedApp/web/WebFonts.cs) |
| AOT 범위 | 모든 어셈블리를 AOT한다. 예외는 Windows 호스트에서의 SkiaSharp, 그리고 `DorotiWebInterpretWidgetTree=true`일 때의 Widgets · Rendering · Runtime이다. 터널 게시는 Safari 스택 때문에 이 옵션을 켠다. | [Doroti.Web.targets:40-58](packages/platforms/build/Doroti.Web.targets#L40-L58) · [WebDeploymentCli.cs:53](helpers/deploy-helper/Doroti.DeployHelper/WebDeploymentCli.cs#L53) |
| 셰이더 | `GRContext.CreateGl(_glInterface)`를 옵션 없이 만들고, 워밍업이 없다. WebGL에는 프로그램 바이너리를 저장할 방법이 없어 세션마다 처음 쓰는 셰이더를 컴파일한다. | [DorotiWebWorkerSurface.cs:343](packages/platforms/web/Doroti.Host.Web/DorotiWebWorkerSurface.cs#L343) |

## 1. 측정 준비

변경 전에 기준선을 남긴다. 기존 [measure-execution.mjs](packages/platforms/web/tests/measure-execution.mjs)를 쓰되 다음을 더한다.

- **서버 캐시 모드.** [serve-publish.mjs](packages/platforms/web/tests/serve-publish.mjs)에 opt-in 모드(예: `--cache production`)를 더한다. 이 모드는 [W1](#w1-캐시-정책)의 공통 규칙대로 `Cache-Control`을 붙이고, `ETag`와 `If-None-Match` → 304를 지원한다. 기본값은 지금의 `no-store`로 두어 기존 테스트 결과를 바꾸지 않는다.
- **세 번째 캐시 칸.** 지금은 새 브라우저와 같은 페이지 재로드 두 칸이다. 같은 브라우저 프로필에서 페이지를 닫고 새 페이지로 여는 칸을 더한다. 재로드는 렌더러 프로세스 안에 남은 컴파일된 모듈을 다시 쓸 수 있으므로, HTTP 캐시와 디스크 코드 캐시의 효과는 새 페이지 칸에서 드러난다.
- **기록할 값.** 지금의 `firstFrameMs` · `runtimeReadyMs` · `transferBytes`에 더해 다음을 남긴다.
  - 요청 수와 304 응답 수
  - `dotnet.native.wasm` 요청의 시작 시각(Resource Timing `startTime`)
  - 스플래시가 처음 보인 시각
  - 첫 프레임 뒤 3초 동안의 프레임 간격(`?dorotiFrameCost=1`)
- **네트워크 조건.** 로컬 루프백 칸 외에, CDP `Network.emulateNetworkConditions`로 RTT 150 ms · 10 Mbps 칸을 더한다. W2의 효과는 RTT가 있어야 보인다.
- **GPU.** SwiftShader 결과는 GPU 성능이 아니다. W4의 셰이더 항목은 하드웨어 GPU 브라우저에서 잰다.

## W1 캐시 정책

**목표: 재방문 때 지문 붙은 런타임 자산은 네트워크에 나가지 않고, HTML과 이름이 고정된 파일만 재확인한다.**

1. **클라이언트.** 두 런타임 생성 지점의 빌더에 `withConfig({ disableNoCacheFetch: true })`를 더한다. threaded는 [doroti.web.managed-worker.ts:163](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.managed-worker.ts#L163) 근처, compatible은 [doroti.raster.worker.ts:1036](packages/platforms/web/Doroti.Host.Web/Web/doroti.raster.worker.ts#L1036)이다. [doroti.web.execution.ts:150](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.execution.ts#L150)의 ICU 요청에서는 `cache: "no-cache"`를 빼고 `integrity`는 유지한다. boot 자원은 모두 내용 해시로 이름이 정해지고 SRI로 검사되므로 오래된 파일이 섞일 수 없다. 이름이 고정된 `doroti.runtime-profile.json`은 지금처럼 `no-store`로 받는다.
2. **공통 규칙.** 세 서버(로컬 미리보기, 터널 nginx, 테스트 서버)가 같은 규칙을 쓴다.
   - `_framework/` 또는 `runtimes/<mode>/_framework/` 아래에 있고 파일명에 지문(`.<소문자 · 숫자 10자>.`)이 든 파일, 그리고 그 `.br` · `.gz`: `public, max-age=31536000, immutable`
   - `doroti.runtime-profile.json`: `no-store` (기존 계약 테스트 [http-contracts.mjs:11](packages/platforms/web/tests/http-contracts.mjs#L11) 유지)
   - 그 밖(`index.html`, SPA 폴백, `_content/*`, `doroti_bootstrap.js`): `no-cache`
   - 압축본이 있으면 `Accept-Encoding`에 따라 br, gzip 순으로 고르고 `Content-Encoding`과 `Vary: Accept-Encoding`을 붙인다.
3. **로컬 미리보기** [WebPreviewServer.cs](helpers/deploy-helper/Doroti.DeployHelper/WebPreviewServer.cs). 전역 `no-store`를 공통 규칙으로 바꾸고 압축본 선택을 더한다. `UseStaticFiles`는 `ETag` · `Last-Modified`와 304를 이미 처리한다. [deploy-helper README.md:127](helpers/deploy-helper/README.md#L127)의 `no-store` 설명도 고친다.
4. **터널 nginx** [nginx.conf](helpers/deploy-helper/cloudflared/nginx.conf).
   - 지문 파일용 `location`에 `Cache-Control`을 넣는다. nginx는 한 단계에 `add_header`가 하나라도 있으면 상위 단계의 `add_header`를 물려받지 않는다. 그래서 그 `location`에 COOP · COEP · CORP 세 헤더도 다시 적어야 한다. 빠뜨리면 threaded가 격리를 잃고 시작하지 못한다.
   - brotli는 `ngx_brotli`가 든 이미지로 바꾸고 `brotli_static on`을 켠다(native wasm 12.3 → 8.1 MB). 이미지는 출처와 유지 상태를 검토해 고르고, 마땅한 이미지가 없으면 gzip을 유지한다.
5. **계약 테스트.**
   - 단일 게시: SDK endpoints 매니페스트가 `immutable`로 선언한 경로와 공통 규칙의 결과가 일치하는지 검사한다.
   - auto 게시: 병합 코드 [MergeWebPublish.cs](packages/platforms/build/MergeWebPublish.cs)에서 endpoints 매니페스트를 다루는 부분을 찾지 못했다. 그래서 선택된 런타임의 boot 설정이 가리키는 모든 파일이 `immutable` 규칙에 해당하는지를 검사한다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| 새 페이지 · 재로드에서 지문 붙은 `_framework` 요청은 전송 0, 304 0 | Resource Timing `transferSize`, 서버 로그 |
| 다시 게시(문자열 하나 변경)한 뒤 재로드하면 새 내용이 보이고, SRI 오류와 DOROTIWEB055가 없다 | 게시 A → 로드 → 게시 B → 재로드 |
| run/watch 개발 경로에서 수정 · 재빌드가 반영된다 | devserver로 한 번 |
| threaded · compatible, Chrome · Firefox에서 첫 프레임 · 입력 · 종료 통과 | `browser-smoke.mjs`, `--firefox` |
| 기존 계약 테스트 통과 | `run-contract-tests.ps1`, `http-contracts.mjs` |
| 터널에서 threaded가 시작된다(격리 헤더 유지) | `deploy-web.ps1 -WebAction tunnel` |
| 새 페이지 칸의 첫 프레임과 첫 3초 프레임 간격을 전후로 기록 | [§1](#1-측정-준비) |

## W2 시작 순서

**목표: 첫 페인트에 스플래시가 보이고, `dotnet.native.wasm` 요청이 지금보다 여러 RTT 앞서 나간다.**

1. **정적 스플래시.** 템플릿([index.html](Doroti/templates/Doroti.Templates/content/doroti-app/web/wwwroot/index.html))과 네 샘플의 `web/wwwroot/index.html`에 `attachDorotiSplash`가 만드는 것과 같은 마크업을 넣는다. `doroti.web.css`는 이미 `<head>`에서 렌더링을 막고 읽히므로 첫 페인트부터 스타일이 맞다. [doroti.web.splash.ts](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.splash.ts)는 `#doroti-splash`가 이미 있으면 새로 만들지 않고 이어받고, `splash: false`면 그것을 지운다. 마크업이 없는 앱은 지금처럼 동작한다.
2. **런타임 먼저 시작(threaded).** loader가 실행 모드를 고른 직후, `import("./doroti.web.js")`([doroti.loader.ts:59](packages/platforms/web/Doroti.Host.Web/Web/doroti.loader.ts#L59))와 런타임 생성을 동시에 시작한다.
   - `doroti.web.managed-worker.ts`에 `runtimePromise`를 채우는 `prestartMainRuntime(dotnetUrl, selection)`을 내보낸다.
   - `doroti.web.ts`의 `resolveCurrentDotnetModuleUrl`은 작은 모듈로 옮겨, 두 쪽이 같은 URL을 쓰게 한다. `createManagedDorotiWorker`는 URL이 다르면 두 번째 런타임으로 보고 실패한다.
   - Worker 관찰자는 지금처럼 `create()` 전에 설치된다.
   - 미리 시작한 런타임이 실패하면, 지금과 같은 경로를 거쳐 스플래시의 재시도 버튼까지 가야 한다.
   - compatible은 런타임이 렌더 Worker 안에서 뜨므로 이번 범위에서 뺀다.
3. **모듈 왕복 줄이기.** 게시할 때 `doroti.loader.js`와 `doroti.web.js`의 정적 import 그래프(지금 32개, 깊이 2)를 `<link rel="modulepreload">`로 `index.html`에 넣는다. auto 게시는 [MergeWebPublish.cs:247](packages/platforms/build/MergeWebPublish.cs#L247)에서 import map을 다시 쓰고 있다. 단일 게시는 HTML이 확정되는 지점을 찾아 같은 작업을 넣는다. 번들러(esbuild 등)는 새 빌드 의존성이 생기므로, modulepreload의 효과를 본 뒤에 판단한다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| 스플래시가 첫 페인트에 보인다. 실패 시 재시도 버튼과 동작 줄이기 처리가 그대로다 | 스크린샷, `browser-smoke.mjs` |
| RTT 150 ms 칸에서 `dotnet.native.wasm` 요청 시작과 첫 프레임이 앞당겨진 양을 기록 | [§1](#1-측정-준비) |
| threaded 시작 실패(CSP `worker-src`, 런타임 404)의 진단이 이전과 같다 | `browser-smoke.mjs`의 CSP 경로 |

## W3 시작 폰트

**목표: 앱이 쓰지 않는 폰트는 받지 않는다.** 폰트 대기는 체감상 크지 않았으므로(2026-12-21 확인) 낮은 우선순위의 정리 작업으로 둔다. 측정에서 폰트 대기가 첫 프레임의 큰 몫으로 드러날 때만 다시 키운다.

1. **Gem.** Gem은 Source Serif 4를 내장하지만, `ThemeData.CreateLight()`의 기본 글꼴은 Roboto다. Controls 등에서 Roboto로 그려지는 글이 있는지 캡처로 확인한다.
   - 없으면 Gem의 web 프로젝트에 `DorotiWebFontOptions`로 `BrowserFontFallbackOptions.AssetsOnly(...)`를 지정한다.
   - 있으면 Roboto를 앱 자산으로 넣어 같은 출처에서 받는다. CupertinoApp2의 [WebFonts.cs](samples/DorotiCupertinoApp2/web/WebFonts.cs)가 예다.
2. **preconnect.** CDN 기본 폰트를 쓰는 템플릿 `index.html`에 `<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>`를 넣는다. `PreloadLanguages`를 쓰는 앱(Testbed, CupertinoApp2)은 `https://cdn.jsdelivr.net`도 넣는다.
3. **미리 받기 — 하지 않는다.** 시작 폰트 URL을 빌드 때 HTML에 써서 loader가 wasm과 함께 받게 하는 설계를 검토했다. 체감 지연이 크지 않아 새 빌드 산출물과 C# · JS 사이의 계약을 늘릴 이유가 없다고 판단했다.

| 완료 기준 | 확인 방법 |
| --- | --- |
| Gem 게시본이 fonts.gstatic.com에 요청하지 않는다(1에서 AssetsOnly로 정한 경우) | 네트워크 기록 |

## W4 엔진

**목표: native wasm을 줄이고, 처음 나타나는 효과에서 끊김이 생기는지 확인한다.** 이 절의 항목은 측정 결과에 따라 채택하거나 닫는다.

1. **AOT 범위 실험.**
   - [Doroti.Web.targets](packages/platforms/build/Doroti.Web.targets)의 `AOT_InternalForceToInterpret` 지정을 목록 속성(예: `DorotiWebInterpretAssemblies`)으로 일반화한다. 그 값을 WebCIL 캐시 식별자([Doroti.Web.targets:84](packages/platforms/build/Doroti.Web.targets#L84))에 넣어, 값이 바뀌면 캐시가 무효화되게 한다.
   - 시작할 때만 쓰일 법한 어셈블리부터 하나씩 인터프리터로 돌린다: `System.Text.RegularExpressions`, `Microsoft.AspNetCore.Components.WebAssembly`, `Microsoft.JSInterop`, `System.Net.Http`, `System.IO.Compression`, `System.Private.Uri`.
   - native 크기(raw · br), 첫 프레임, Gem 끌기 · 책장 넘김과 Testbed 스크롤의 프레임 p95를 비교한다.
   - 프레임 p95 회귀가 5% 안이면서 크기가 의미 있게 줄어든 것만 기본값으로 삼는다.
2. **터널의 인터프리터 빌드 — 지금대로 둔다(2026-12-21 결정).** 터널 게시는 Safari 때문에 Widgets · Rendering · Runtime을 인터프리터로 실행하므로, 같은 링크를 여는 Chrome과 Android도 느린 build/layout을 받는다. WebKit용 변형을 하나 더 게시해 loader가 고르게 하는 방안은 채택하지 않는다. 터널 게시본에서 W4-1을 측정할 때는 이 세 어셈블리가 이미 인터프리터라는 점을 기록에 적는다.
3. **첫 셰이더 컴파일.**
   - 하드웨어 GPU 브라우저에서 `?dorotiFrameCost=1`로 세 장면을 잰다: Gem의 첫 보석 표시, 첫 책장 넘김, Controls 첫 열기.
   - `raster.phase`가 native paint인 긴 프레임이 처음 한 번에만 몰리면, 워밍업을 설계한다. 스플래시가 떠 있는 동안 앱의 GPU 효과와 자주 쓰는 paint를 오프스크린에 한 번씩 그리는 방식이다.
   - 그런 몰림이 없으면 이 항목은 닫는다.
4. **WebGL2 확인용 context 정리.** [doroti.web.ts:1924](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.ts#L1924)에서 지원 여부만 보고 버리는 context를 `WEBGL_lose_context`로 바로 해제한다.

## 순서와 완료 기준

| 순서 | 작업 | 끝났다고 보는 조건 |
| --- | --- | --- |
| 1 | [§1](#1-측정-준비) 측정 준비, 변경 전 기준선 | 캐시 세 칸 × threaded · compatible × 루프백 · RTT 150 ms 기록 |
| 2 | W1 | W1 표 전부 |
| 3 | W2-1 정적 스플래시, W4-4 context 정리 | 해당 표 항목 |
| 4 | W2-2 · W2-3 | W2 표, 기준선 대비 수치 |
| 5 | W4-1 · W4-3 실험 | 채택 · 기각과 근거 수치를 이 문서에 기록 |
| 6 (낮은 우선순위) | W3-1 · W3-2 | W3 표 |
| 하지 않음 | W4-2 WebKit 변형, W3-3 폰트 미리 받기 | 2026-12-21 결정 |

## 결과

2026-12-21 KST. 변경은 커밋하지 않은 작업 트리에 있다. 측정 원본은 `Doroti/artifacts/web-perf/`에 있다.

**측정 조건.** 변경 전은 `4d94fefa`의 코드로, 변경 후는 이 작업의 코드로 만든 Testbed AOT auto 게시본(threaded + compatible)이다. headless Chromium 158(SwiftShader)에서 테스트 서버의 production 캐시 규칙으로 쟀고, 칸마다 3회의 중앙값이다. RTT 150 ms 칸은 CDP 에뮬레이션(10 Mbps)이며, 전용 Worker의 fetch에도 걸리는 것을 확인했다(main 986 ms, Worker 979 ms, 기대 950 ms). 테스트 서버는 HTTP/1.1이라 호스트당 연결이 6개다. 원본: `testbed-production-headless.json`.

| threaded 칸 | 첫 프레임 | `dotnet.native.wasm` 요청 시작 | 스플래시가 보인 시각 | 지문 `_framework` 서버 요청 |
| --- | --- | --- | --- | --- |
| 루프백 · 새 브라우저 | 3438 → 3226 ms | 214 → 186 ms | 126 → 116 ms | 63 → 63 |
| 루프백 · 새 페이지 | 2025 → 2029 ms | 150 → 121 ms | 97 → 86 ms | 1 → 0 |
| RTT 150 · 새 브라우저 | 20169 → 19803 ms | 2384 → 2019 ms | 790 → 453 ms | 63 → 63 |
| RTT 150 · 재로드 | 5171 → 4797 ms | 2117 → 1743 ms | 710 → 370 ms | 1 → 0 |
| RTT 150 · 새 페이지 | 5248 → 4806 ms | 2150 → 1781 ms | 743 → 396 ms | 1 → 0 |

compatible의 RTT 150 칸은 새 브라우저 첫 프레임 19780 → 19389 ms, 새 페이지 5046 → 4697 ms다. wasm 요청 시작은 3573 → 3191 ms와 3328 → 2992 ms, 스플래시는 755 → 410 ms와 711 → 372 ms로 당겨졌다. compatible에는 W2-2가 없으므로 이 차이는 modulepreload와 정적 스플래시에서 온다.

- RTT 150 · 새 브라우저의 첫 프레임은 16.4 MB를 10 Mbps로 받는 시간(약 13 s)이 대부분이다.
- 재방문에 남은 비용은 `_content/*` 등 이름이 고정된 파일의 304 재확인 약 75건이다(`no-cache`). HTTP/1.1 테스트 서버에서는 왕복 13번쯤이 되고, HTTP/2인 Cloudflare 터널에서는 더 작다. 더 줄이려면 호스트 모듈에 지문을 붙이거나 번들링해야 한다. W2-3에서 미룬 번들러 판단의 근거가 이것이다.
- Testbed 첫 화면은 첫 프레임 뒤 다시 그리지 않는다. 그래서 "첫 3초 프레임 간격"은 첫 paint 하나(16–28 ms)뿐이고 전후 차이가 없다.
- 루프백 · 새 페이지 threaded의 managedPaint p95(9.9 → 12.9 ms)와 commit 간격 p95(79 → 95 ms)가 10% 검토 기준을 넘었다. 반복별 값이 전 9.5–11.8 ms, 후 9.4–13.5 ms로 겹치고, SwiftShader 측정이며, paint 경로는 바꾸지 않았다. 하드웨어 GPU로 잰 W4-1 측정(같은 코드 기준)에서는 이 두 값의 차이가 ±4% 안이었다. 잡음으로 본다.

### §1 측정 준비 — 완료

- [serve-publish.mjs](packages/platforms/web/tests/serve-publish.mjs) `--cache production`: 공통 규칙, sha256 `ETag`, `If-None-Match` → 304, br → gzip 선택. 기본값은 그대로 `no-store`다.
- [measure-execution.mjs](packages/platforms/web/tests/measure-execution.mjs): 캐시 세 칸(새 브라우저, 같은 페이지 재로드, 같은 프로필의 새 페이지), `--network=loopback,rtt150`, `--modes`, `--compare-interpret`. 요청 · 304 수, wasm 요청 시작, 스플래시와 FCP, 첫 3초의 paint · commit을 기록한다.
- [cache-contracts.mjs](packages/platforms/web/tests/cache-contracts.mjs): boot 설정이 가리키는 모든 파일이 `immutable` 규칙에 들고, 단일 게시는 SDK endpoints 매니페스트와 일치하며, 서버 헤더 · `ETag` · 304가 맞는지 검사한다.
- [measure-gem-scenes.mjs](packages/platforms/web/tests/measure-gem-scenes.mjs): W4-3 장면.

### W1 — 완료

**근거 표의 ".NET 로더" 행은 이 앱들에 맞지 않았다.** .NET 10 boot 설정은 `wasmNative` · `icu` · `coreAssembly`에 `cache: "force-cache"`를 붙이고, Doroti 앱의 어셈블리는 모두 `coreAssembly`다(Testbed 57개). .NET 로더는 `cache`가 지정된 자원에는 `no-cache`를 쓰지 않는다. 그래서 변경 전에도 재방문 때 지문 파일을 다시 받지 않았고, 예외는 Doroti ICU 로더의 `no-cache` 한 건(304)뿐이었다. 이전 기록의 재로드 13 MB는 측정 서버의 `no-store` 때문이었다. `disableNoCacheFetch`는 `cache`가 없는 자원(위성 어셈블리, pdb, lazy 어셈블리)에만 영향을 준다. 따라서 W1의 효과는 주로 서버 쪽에서 나온다.

- 로컬 미리보기: 전에는 `no-store`라 HTTP 캐시에 저장되지 않아 방문마다 전부(Testbed br 약 14 MB)를 다시 받았다. 이제 지문 파일은 `immutable`이다.
- 터널 nginx: 전에도 `no-cache` 응답이 저장되어 `force-cache`로 다시 쓰였다. 이번에 달라진 것은 ICU 재확인이 없어진 것과 brotli다(Gem native wasm gzip 12.3 MB → br 8.1 MB).

| 완료 기준 | 결과 |
| --- | --- |
| 새 페이지 · 재로드에서 지문 붙은 `_framework` 전송 0, 304 0 | 통과. 서버 요청 1(ICU 304) → 0. nginx를 거친 새 페이지의 `_framework` `transferSize` 합도 0이다. |
| 다시 게시한 뒤 재로드하면 새 내용, SRI 오류 · DOROTIWEB055 없음 | 통과. Carousel non-AOT auto 게시 A → B(문자열 하나 변경)를 같은 URL에 차례로 올렸다. 같은 페이지 재로드에서 바뀐 지문 파일 25개만 200으로 받고, 바뀌지 않은 파일은 요청하지 않았다. 빌드 ID는 B로 바뀌었고 오류는 없었다. threaded · compatible 모두 같다. |
| run/watch 개발 경로에서 수정 · 재빌드 반영 | run 통과. Carousel Debug를 `dotnet run`으로 띄우고, 문자열 수정 → 빌드 → 다시 run 하자 같은 브라우저 프로필에서 새 앱 어셈블리(`vryqlf7owq` → `o0lu17t5j8`)를 받았다. watch(핫 리로드)는 따로 보지 않았다. |
| threaded · compatible, Chrome · Firefox | 통과. 변경 후 Testbed 게시본에서 `browser-smoke.mjs`를 Chrome과 `--firefox`로 돌렸다. 변경 전 게시본도 Chrome에서 통과한다. |
| 기존 계약 테스트 | 통과. `run-contract-tests.ps1` 27/27, PublishContracts 30/30(새 module-preload 포함), `http-contracts.mjs`, `cache-contracts.mjs`, deploy-helper 테스트 38/38. |
| 터널에서 threaded 시작 | 로컬에서 확인. compose의 `web` 서비스(Alpine 3.23의 nginx 1.28.3 + `nginx-mod-http-brotli`, [web.Dockerfile](helpers/deploy-helper/cloudflared/web.Dockerfile))를 `127.0.0.1`에 띄웠다. 변경 후 게시본에서 threaded 시작, `crossOriginIsolated`, br, `immutable`, 304를 확인했다. 공개 터널(cloudflared)은 열지 않았다. |
| 새 페이지 칸의 첫 프레임과 첫 3초 프레임 간격 | 위 표 |

nginx는 `location`마다 `add_header`를 두지 않고, server 단계의 `map $uri $doroti_cache_control`과 `add_header` 하나로 COOP · COEP · CORP와 함께 붙였다. 그래서 `add_header` 상속 문제가 생기지 않는다. 미리보기 서버는 [WebPreviewServer.cs](helpers/deploy-helper/Doroti.DeployHelper/WebPreviewServer.cs)의 `WebCachePolicy`가 같은 규칙과 br · gzip 선택을 맡는다.

### W2 — 완료

| 완료 기준 | 결과 |
| --- | --- |
| 스플래시가 첫 페인트에 보인다. 실패 시 재시도 버튼과 동작 줄이기 처리가 그대로다 | 통과. 스크립트를 모두 막아도 스플래시가 그려진다(`splash/splash-no-script.png`). 정상 로드에서는 loader가 정적 요소 하나를 이어받아 첫 프레임 뒤에 지운다. 런타임 wasm을 404로 만든 threaded · compatible 실패에서 재시도 버튼, 상태 문구, `prefers-reduced-motion`의 애니메이션 중지가 변경 전 게시본과 같다. |
| RTT 150 ms 칸의 wasm 요청 시작과 첫 프레임 | threaded 새 브라우저 2384 → 2019 ms(−365 ms), 새 페이지 2150 → 1781 ms(−369 ms). 첫 프레임은 각각 −366 ms, −442 ms다. |
| threaded 시작 실패(CSP `worker-src`, 런타임 404)의 진단이 이전과 같다 | 통과. `browser-smoke.mjs`의 CSP 경로, `http-contracts.mjs`의 런타임 404. |

- W2-2: [doroti.web.startup.ts](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.startup.ts)에 렌더러 시작 검사, WebGL2 확인, dotnet URL 해석을 모아 loader와 host가 같이 쓴다. loader는 threaded일 때 `assertRendererStart`를 거친 뒤 `prestartMainRuntime`을 부르므로, 실패 메시지는 .NET을 가져오기 전에 이전과 같은 문구로 난다.
- W2-3: [MergeWebPublish.cs](packages/platforms/build/MergeWebPublish.cs)의 `DorotiWebModulePreload` 작업이 게시 검증 단계(`DorotiValidatePublishedBrowserProduct`)에서 돈다. 정적 import 그래프 36개를 import map 뒤의 마커 사이에 넣고, `index.html.gz` · `.br`와 endpoints 매니페스트의 크기 · ETag · integrity를 갱신한다. auto 게시는 자식의 HTML을 병합이 그대로 쓴다. `DorotiWebModulePreload=false`로 끈다.
- 번들러는 도입하지 않았다. 첫 방문에서 남은 직렬 단계는 HTML → bootstrap → 런타임 프로필 → `dotnet.js` → wasm이다. 재방문 비용은 위의 304 재확인이다.

### W3 — 완료

**W3-1 Gem.** Gem의 글은 모두 `Type.Face` · `Tone.Caps`(Source Serif 4)로 그려진다. 계획의 `AssetsOnly(...)` 대신 [WebFonts.cs](samples/DorotiGemApp/web/WebFonts.cs)에서 `DefaultFamily = "Source Serif 4"`와 `LoadDefaultFontsFromCdn = false`를 지정하고, Source Serif 4 Regular를 내장 자산으로 등록했다. `AssetsOnly`는 대체 글꼴 다운로드까지 끄므로, 책 여백 메모에 한글을 입력하면 글자가 빈칸으로 나온다. 이 방식은 시작할 때 외부 요청을 하지 않고, 필요한 글자가 나올 때만 Noto 부분집합을 받는다.

| 완료 기준 | 결과 |
| --- | --- |
| Gem 게시본이 fonts.gstatic.com에 요청하지 않는다 | 시작 기준 통과. 변경 전 게시본은 시작할 때 `fonts.gstatic.com/s/roboto`를 받았고, 변경 후 게시본은 외부 요청이 없다. 첫 화면 캡처는 전후 픽셀이 같다. Controls 화면은 페이드 중의 작은 차이(채널 차 40 이하)뿐이다. 여백 메모에 "가나다"를 입력하면 그때 Noto Sans KR 부분집합을 받아 그린다. 캡처는 `gem-fonts/`에 있다. |

**W3-2 preconnect.** `fonts.gstatic.com`은 템플릿과 Carousel의 `index.html`에, `fonts.gstatic.com`과 `cdn.jsdelivr.net`은 CupertinoApp2에, `cdn.jsdelivr.net`은 Testbed에 넣었다. Testbed에는 `fonts.gstatic.com`이 이미 있었다. Carousel은 계획에 없었지만 템플릿처럼 CDN 기본 폰트를 쓰므로 함께 넣었다. Gem은 이제 시작할 때 CDN을 쓰지 않으므로 넣지 않았다. preconnect의 효과는 따로 재지 않았고, 위에서 잰 Testbed 게시본에는 jsDelivr preconnect가 들어 있지 않다.

### W4

**W4-1 AOT 범위 — 기본값으로 채택하지 않는다.** `DorotiWebInterpretAssemblies` 목록 속성을 만들었다. 이 값은 WebCIL 캐시 식별자와 런타임 프로필 provenance(`interpretAssemblies`)에 들어간다. 기본값은 비어 있다. 후보 여섯 개(`System.Text.RegularExpressions`, `Microsoft.AspNetCore.Components.WebAssembly`, `Microsoft.JSInterop`, `System.Net.Http`, `System.IO.Compression`, `System.Private.Uri`)를 한꺼번에 인터프리터로 돌린 Testbed threaded 게시본과 비교했다.

| 항목 | AOT 전부 | 여섯 개 인터프리터 |
| --- | --- | --- |
| `dotnet.native.wasm` raw · br | 48.64 MB · 9.86 MB | 46.49 MB · 9.46 MB |
| boot 파일 전체 raw · br | 65.71 MB · 14.44 MB | 63.56 MB · 14.10 MB (−341 KB, −2.4%) |
| 첫 프레임(루프백, 새 브라우저 · 새 페이지) | 3480 · 1997 ms | 3553 · 1971 ms |
| 스크롤 managedPaint p95 · commit 간격 p95 · 입력 → commit p95(새 페이지) | 8.1 · 28.2 · 88.2 ms | 8.1 · 27.5 · 87.8 ms |

하드웨어 GPU(AMD Radeon 780M, ANGLE D3D11), production 캐시 규칙, 5회 중앙값이다. 원본은 `w41-testbed-threaded-hardware.json`이다. 프레임 p95는 모든 칸에서 ±4% 안이었다. 인터프리터로 돌린 어셈블리는 IL 본문을 남기므로 그 파일들이 br 58 KB 커진다. 그래서 줄어드는 양은 boot 전체의 2.4%(10 Mbps에서 약 0.27 s)에 그치고, 첫 프레임에서는 차이가 보이지 않았다. 반면 Regex · Http · Uri를 많이 쓰는 앱은 느려질 수 있다. 의미 있게 줄지 않았으므로 크기 조건에서 기각하며, Gem 끌기 · 책장 넘김 비교와 하나씩 나눠 재는 실험은 하지 않았다. 속성은 opt-in으로 남긴다.

**W4-3 첫 셰이더 컴파일 — 처음 한 번에 몰린다. 워밍업은 만들지 않는다.** 하드웨어 GPU(AMD Radeon 780M, ANGLE D3D11, Chromium 158)에서 Gem 터널 게시본(`4d94fefa`)을 3회 쟀다. 원본은 `gem-scenes-hardware.json`이다.

| 장면 | 새 프로필(첫 방문) | 같은 프로필의 새 페이지 |
| --- | --- | --- |
| 첫 프레임 | 49.7–62.3 s | 1.53–1.66 s |
| 첫 보석 표시의 최대 paint | 47.4–59.3 s | 144–156 ms |
| 책장 넘김 최대 paint, 1회째 / 2회째 | 68–72 / 21–25 ms | 34–35 / 20 ms |
| Controls 열기 최대 paint, 1회째 / 2회째 | 86–109 / 60–70 ms | 64–66 / 56–66 ms |

원인은 Gem 효과의 GLSL(37 KB, WGSL의 중첩 루프 10개) 링크다. 따로 재 보니 새 프로필에서 `linkProgram` + `LINK_STATUS`가 50.1 s 걸렸고, 같은 프로필에서는 11 ms였다. Book 효과는 32 ms다. ANGLE이 HLSL로 옮긴 셰이더를 D3D 컴파일러가 컴파일하는 시간이다. 근거 표의 "세션마다 처음 쓰는 셰이더를 컴파일한다"와 달리, Chrome은 같은 프로필에서 컴파일 결과를 디스크에 캐시한다. 그래서 비용은 세션마다가 아니라 첫 방문(또는 캐시가 비워진 뒤)에 한 번 든다.

계획한 워밍업(스플래시가 떠 있는 동안 오프스크린에 그리기)은 Gem에 도움이 되지 않는다. 보석은 첫 프레임에 나오므로 지금도 스플래시가 그 컴파일 시간을 가리고 있고, 위치를 옮겨도 50 s는 그대로다. 책장 넘김과 Controls의 첫 회 추가 비용은 30–50 ms로 작다. 대신 다음을 남긴다.

1. **셰이더 자체(가장 큼, 별도 작업).** D3D 컴파일러가 루프를 펼치는 비용으로 보인다. 루프 상한을 uniform으로 두어 펼치지 않게 하거나, 반복 수와 분기를 줄이고 ANGLE D3D11에서 링크 시간을 다시 잰다.
2. **비동기 링크.** 이 GPU에서 `KHR_parallel_shader_compile`을 쓸 수 있다. [doroti.web.gpu-effects.ts](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.gpu-effects.ts)의 `pipeline()`은 `COMPILE_STATUS` · `LINK_STATUS`를 바로 물어 렌더 Worker를 막는다. 링크를 걸어 두고 `COMPLETION_STATUS_KHR`를 프레임마다 확인하면서 끝날 때까지 효과 대신 대체 그리기를 쓰면, 첫 프레임과 UI가 셰이더를 기다리지 않는다. 대체 그리기의 모양은 앱이 정해야 한다.
3. 위 두 가지가 들어가기 전에는, Windows Chrome의 첫 방문에서 Gem 스플래시가 1분 가까이 떠 있을 수 있다.

**W4-3 후속 — 1 · 2 완료(2026-12-22).** 측정 원본과 도구는 `Doroti/artifacts/web-perf/gem-shader/`에 있다. 조건은 위와 같다(Radeon 780M, ANGLE D3D11, threaded WebGL, 매번 새 프로필).

*1. 셰이더.* D3D 컴파일러(FXC)는 함수 호출을 모두 펼쳐 넣는다. 비용은 루프를 펼치는 양이 아니라 무거운 함수(`hull` 사본 하나에 약 4 s, `room`)가 몇 번 복사되느냐를 따랐다. 루프 상한을 uniform으로 둔 시험(링크 54 s), 분기 없는 `cut`(62 s), ANGLE의 nested-break 최적화 끄기(49 s, 같은 DXBC)는 효과가 없었다. [gem.wgsl](samples/DorotiGemApp/assets/shaders/gem.wgsl)에서 `fs_main`의 광선들과 `trace`의 반사를 각각 루프 하나로 합쳐, `trace` · `hull` · `seen`이 한 곳에서만 불리게 했다. 광학 식과 `hull` · `cut`은 그대로다. 이 규칙은 `trace` 위 주석에 적었다.

| | 변경 전 | 변경 후 |
| --- | --- | --- |
| 새 프로필 `linkProgram` + `LINK_STATUS` | 45.9–47.2 s | 2.5–3.0 s |
| 앱의 실제 uniform 21가지, 픽셀 최대 차이 | — | 1/255 이하 |
| GPU 그리기(21가지, 40회 중 최선) | — | 16가지는 같거나 0.1–0.3 ms 빠름. Ultra 네 가지와 amethyst는 0.1–0.2 ms 느림(가장 큰 차이는 prism Ultra 1.1 → 1.3 ms) |

Windows 네이티브의 기본 화면 캡처는 픽셀까지 같다. 기각한 안: 면을 표로 돌리는 범용 `hull`은 링크 2.5 s였지만 GPU가 1.7–2배 느렸고, 면 묶음마다 직선 코드로 쓴 안도 링크 3.7 s에 더 느렸다.

*2. 비동기 링크.* [GraphicsAndSemanticsContracts.cs](Doroti/src/Doroti.Ui/GraphicsAndSemanticsContracts.cs)의 `ISceneHostCapability`에 `PrepareGpuEffectAsync(GpuEffectProgram)`을 더했다. 기본 구현은 바로 끝나므로 네이티브 호스트는 달라지지 않는다. 웹에서는 렌더 소유자가 다음 프레임을 flush한 뒤 링크를 걸고, `KHR_parallel_shader_compile`이 있으면 `COMPLETION_STATUS_KHR`를 16 ms마다 확인한다([doroti.web.gpu-effects.ts](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.gpu-effects.ts)). 끝나면 `MarkBrowserEffectReady`가 Task를 끝내고 다시 그리게 한다. 준비 중인 효과를 그리려는 프레임은 실패처럼 건너뛴다(배경은 두고 child를 그린다. 경고는 내지 않는다). 준비하지 않은 효과는 전처럼 그 자리에서 링크한다. WebGPU는 `createRenderPipelineAsync`로 같은 일을 하지만 측정하지 않았다. Gem은 시작할 때 효과를 준비하고, 끝날 때까지 `GemOutline`의 윤곽 돌을 그린다([GemScreen.cs](samples/DorotiGemApp/src/GemScreen.cs)).

동기 링크는 렌더 Worker만이 아니라 GPU 프로세스 전체를 막는다. Worker에서 2.3 s 걸리는 링크 동안 페이지 스레드의 다른 WebGL canvas는 2,333 ms 동안 프레임을 내지 못했고, 병렬 링크에서는 가장 긴 프레임이 17 ms였다(`parallelprobe.mjs`).

| 새 프로필 | 같은 커밋, 원래 셰이더 | 새 셰이더, 동기 링크 | 새 셰이더, 비동기 링크 |
| --- | --- | --- | --- |
| 첫 프레임 | 69.0–71.3 s | 4.13–4.23 s (5.0–7.0 s)* | 2.35–2.48 s (2.22–2.37 s)* |
| 광선 추적한 돌이 보인 시각 | 첫 프레임과 같음 | 첫 프레임과 같음 | 4.47–4.81 s |
| 첫 3 s의 최대 paint | 66.2–68.6 s | 2.7–4.2 s | 323–355 ms(첫 프레임) |
| 책장 넘김 1회째 / 2회째 | 77–132 / 29–45 ms | 72–82 / 25–29 ms | 70–78 / 24–32 ms |
| Controls 열기 1회째 / 2회째 | 103–184 / 80–137 ms | 88–127 / 67–80 ms | 82–91 / 63–66 ms |
| 같은 프로필 새 페이지의 첫 프레임 | 1.85–4.43 s | 1.66–1.93 s | 1.40–1.48 s |

\* 앞 값은 Gem 프로그램의 링크와 첫 그리기 시각을 잡는 `measure-gem-ready.mjs`, 괄호 값은 `measure-gem-scenes.mjs`다. 나머지 칸은 `measure-gem-scenes.mjs`이고, 원본은 `gem-scenes-hardware-{before-samecommit,after,async}.json`, `gem-ready-{sync,final}.json`이다.

- 책이 1.8 s 먼저 나오는 대신, 광선 추적한 돌은 동기 링크보다 0.3–0.6 s 늦다. 병렬 링크가 조금 더 오래 걸리고(2.1–2.4 s 대 1.9 s), 첫 프레임 뒤에 시작하기 때문이다. 원래 셰이더로 잘못 게시한 판에서는 병렬 링크가 62–65 s 걸렸다(동기 46–50 s). 그동안에도 페이지는 계속 그려졌다.
- 같은 프로필의 재방문에서는 링크가 몇 ms라, 스플래시가 사라지는 동안 윤곽 돌이 몇 프레임 보인 뒤 바뀐다.
- `gl.flush()`를 빼도 Chrome에서는 링크가 같은 시각에 시작했다. 다른 브라우저에서 앱이 그리기를 멈춘 채 기다리는 일을 막으려고 남겼다.
- [browser-gpu-effect-failure.mjs](packages/platforms/web/tests/browser-gpu-effect-failure.mjs)는 기준 화면을 찍기 전에 준비한 효과가 한 번 그려지기를 기다린다(`effectsAwaitingDraw`). 4K에서 64 MiB를 넘는지 보는 단계는 새 셰이더에서 최고치가 64.1 MB(동기 · 비동기 모두)로 나와 4096 × 2304(73 MB)로 바꿨다. normal · Book · Gem 장면은 통과한다. renamed 장면은 아래 "작업 중 발견한 것"을 본다.

*3.* 이제 Windows Chrome의 첫 방문에서 책은 약 2.4 s, 광선 추적한 돌은 약 4.6 s에 나온다(루프백, 하드웨어 GPU).

**W4-4 — 완료.** [doroti.web.startup.ts](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.startup.ts)의 `offscreenWebGl2Available()`이 확인용 context를 `WEBGL_lose_context`로 바로 놓고 결과를 기억한다. loader와 host가 같은 결과를 쓴다.

### 작업 중 발견한 것

- deploy-helper의 auto AOT 게시(Testbed)는 처음부터 빌드하면 20분 제한(`Command timed out after 1200s`)을 넘는다. threaded 자식과 compatible 자식이 각각 약 14분, 합쳐 약 28분 걸렸다. 이 문서의 게시본은 자식 게시와 병합을 직접 돌려 만들었다.
- `browser-gpu-effect-failure.mjs`의 renamed 장면이 이 작업 전 코드(같은 커밋, 원래 셰이더, HEAD의 테스트)에서도 실패한다. 72행에서 책 종이 부분이 기준 화면과 같아지지 않는다. W4-3 변경과 무관하며 원인은 보지 않았다.
- 같은 `--artifacts-path`로 셰이더만 바꿔 다시 게시하면, 복사한 `gem.wgsl`의 수정 시각이 이전 빌드 출력보다 오래된 경우 이전 GLSL이 그대로 들어간다(`Copy-Item`은 원본의 수정 시각을 유지한다). 셰이더를 바꾼 게시본은 wasm 안의 GLSL을 확인하거나, 파일 시각을 갱신하고 게시한다.
- Carousel에서 `browser-smoke.mjs`가 실패한다. 클릭 · 스크롤 뒤 `__dorotiDirectDiagnostics()`가 `ManagedError: SpecialNumberValuesNotSupported`(NaN · Infinity를 JSON으로 직렬화)를 던지기 때문이다. 이번 변경과 무관하며, Testbed는 전후 모두 통과한다.

## 범위 밖

- 입력 지연(compatible 입력 → commit p95)은 [plan.md](plan.md)의 M2에서 다룬다.
- net11, Safari 장시간 응답성, CoreCLR WASM.
- deploy-helper의 터널 출력 폴더에는 이전 게시의 지문 파일이 남아 쌓인다(Gem 폴더는 압축본을 빼고 263 MB, native wasm 여섯 벌). 브라우저는 boot 설정이 가리키는 파일만 받으므로 로드 성능과는 무관하며, 정리는 따로 한다.
