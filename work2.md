# Web 로드·시작 성능 개선

2026-12-21 KST · 저장소 기준 **`4d94fefa`** · 대상: net10 Mono Web(threaded · compatible) · [근거](#0-근거) · [측정 준비](#1-측정-준비) · [W1 캐시](#w1-캐시-정책) · [W2 시작 순서](#w2-시작-순서) · [W3 폰트](#w3-시작-폰트) · [W4 엔진](#w4-엔진) · [순서](#순서와-완료-기준)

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

## 범위 밖

- 입력 지연(compatible 입력 → commit p95)은 [plan.md](plan.md)의 M2에서 다룬다.
- net11, Safari 장시간 응답성, CoreCLR WASM.
- deploy-helper의 터널 출력 폴더에는 이전 게시의 지문 파일이 남아 쌓인다(Gem 폴더는 압축본을 빼고 263 MB, native wasm 여섯 벌). 브라우저는 boot 설정이 가리키는 파일만 받으므로 로드 성능과는 무관하며, 정리는 따로 한다.
