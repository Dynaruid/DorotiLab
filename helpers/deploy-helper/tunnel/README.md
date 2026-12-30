# Doroti 웹 HTTPS Quick Tunnel

Doroti Web 게시본을 Docker의 Nginx와 Cloudflare Quick Tunnel로 공유합니다.
다른 기기에서 터미널에 표시된 공개 HTTPS 주소를 열 수 있습니다.
Cloudflare 계정이나 도메인 없이 임시 주소를 발급받을 수 있습니다.

## 시작

PowerShell 7, Linux 컨테이너를 실행하는 Docker Compose, Doroti Web 빌드용 .NET SDK와 WASM 도구가 필요합니다.
샘플은 `deploy-web.ps1`의 배포 방식 메뉴에서 **Cloudflare Quick Tunnel**을 선택하거나
`-WebAction tunnel`로 시작합니다. SDK·게시 구성·AOT·실행 모드는 Web 도우미에서 선택합니다.

저장소 루트에서 실행합니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed -WebAction tunnel
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Sample2 -WebAction tunnel -NoLaunch
```

워크스페이스 경로를 지정해 Release로 게시할 때는 `deploy-tunnel.ps1 start`를 사용합니다.
이 경로는 `doroti-workspace.json`에 선언된 Web 프로젝트를 게시하며 기본 앱은 `DorotiTestbedApp`입니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -App ./samples/DorotiCupertinoApp2
```

## ngrok 터널

Quick Tunnel 대신 ngrok 컨테이너로 같은 게시본을 공유할 수 있습니다. Cloudflare가 새 Quick Tunnel
이름을 늦게 등록하거나 응답하지 않을 때 씁니다. ngrok 계정의 authtoken이 필요합니다.
이 폴더의 `.env.example`을 `.env`로 복사하고 `NGROK_AUTHTOKEN=` 뒤에
[ngrok 대시보드](https://dashboard.ngrok.com/get-started/your-authtoken)의 authtoken을 적습니다.
`.env`는 Git이 무시하며, Docker Compose가 터널 명령마다 읽어 ngrok 컨테이너에 넘깁니다.
셸에 같은 이름의 환경 변수가 있으면 그 값이 우선합니다. 토큰이 없으면 게시 전에 중단합니다.
`.env`에는 로컬 포트 `DOROTI_PREVIEW_PORT`도 적을 수 있습니다.

```powershell
Copy-Item ./helpers/deploy-helper/tunnel/.env.example ./helpers/deploy-helper/tunnel/.env   # 처음 한 번, 그다음 토큰 입력
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Sample2 -WebAction ngrok
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -App ./samples/DorotiCupertinoApp2 -Provider ngrok
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -App ./samples/DorotiCupertinoApp2 -Provider ngrok
```

`url`·`status`·`logs`·`stop`은 어느 터널이 실행 중이든 그대로 씁니다. 한 번에 한 터널만 실행합니다.
무료 계정은 브라우저의 첫 방문에 ngrok 경고 페이지를 먼저 보여 줍니다. **Visit Site**를 누르면 앱이 열립니다.
무료 계정의 전송량·요청 수 한도는 ngrok 요금제를 확인하세요. AOT 게시본은 한 번 여는 데 수십 MB를 받습니다.

다른 앱을 공유하려면 현재 터널을 `Ctrl+C`로 종료한 뒤 새 앱을 선택하세요.
`-SkipPublish`로 재실행할 때는 이전 `-App` 또는 해당 게시본의 `-PublishRoot`를 지정하세요.

`-ExecutionMode auto`는 두 variant 전체를 게시하고, `compatible`은 비공유 Worker
하나를 게시합니다. 두 모드는 같은 root의 manifest에서 선택합니다. `-PublishRoot`
로 별도 `wwwroot` 경로를 지정할 수 있으며, `start`는 그 부모를 PublishDir로 씁니다.
Docker나 공개 터널을 시작하지 않고 게시 구조만 확인하려면 다음을 실행합니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 validate -PublishRoot C:/path/to/publish/wwwroot
```

검사는 양 variant의 build ID/runtime/thread 설정과 실제 loader를 확인합니다.
Mono 10의 별도 pthread `.mjs`와 Mono 11의 loader-entry Worker를 구분하며,
공개 검사에서는 각 loader/native JS/WASM과 필요한 pthread의 MIME을 확인합니다.
이 tunnel은 격리 헤더를 제공하는 개발 미리보기이며, net11 제품 인수는 별도입니다.

앱 DLL 난독화를 사용하려면 WASM AOT를 끄고 게시합니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -Obfuscate -DisableAot
```

`-Obfuscate`는 Obfuscar 2.2.50으로 공용 앱 DLL의 내부 이름을 변경합니다.
`-DisableAot`는 이 게시 명령에만 `RunAOTCompilation=false`를 전달합니다.
기본 Release AOT 설정은 유지하며, AOT 경로에서는 난독화를 건너뜁니다.
두 옵션을 사용하려면 새 게시본을 생성해야 합니다.

스크립트는 게시 → Nginx 상태 확인 → 익명 터널 연결 → 공개 HTTPS 페이지와
COOP/COEP 헤더 및 워커/WASM MIME 확인 후 주소를 출력합니다. 주소는
`helpers/deploy-helper/tunnel/generated-url.txt`에도 저장됩니다. 주소가 표시되면 터미널을 열어 두세요.
**같은 터미널에서 `Ctrl+C`를 누르면** 도우미가 Nginx, cloudflared, 전용 네트워크와 URL 파일을 정리하고 종료합니다.
컨테이너 하나가 종료되거나 시작에 실패해도 나머지 컨테이너를 함께 정리합니다.

```powershell
# 이미 게시된 Release 파일을 재사용 (소스 변경을 반영하지 않음)
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -SkipPublish
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -SkipPublish -PublishRoot C:/path/to/publish/wwwroot

# 다른 터미널에서 현재 주소 / 컨테이너 상태 / 실시간 로그 확인
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 url
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 status
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 logs

# 공유 종료: 웹 서버, 터널, 전용 네트워크와 URL 파일 정리
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 stop
```

소스 수정 후에는 실행 중인 터미널에서 `Ctrl+C`를 누른 뒤 `start`로 다시 게시합니다.
새 세션은 새 터널 주소를 발급받습니다. 기존 게시 파일을 공유하려면 `-SkipPublish`를 사용하세요.

## 기기별 렌더러 선택

같은 URL에서도 Android는 WebGPU를 우선하고, Windows·iOS/iPadOS·macOS 등은
WebGL2를 사용합니다. Android에서 WebGPU API·어댑터를 사용할 수 없거나
런타임·출처 조건이 맞지 않으면 시작 전에 WebGL2를 선택합니다.

비교할 때는 URL에 `?dorotiRenderer=worker-direct-webgl` 또는
`?dorotiRenderer=worker-direct-webgpu`를 붙여 고정합니다. 기존 쿼리가 있으면
`&dorotiRenderer=...`를 붙입니다. 명시적인 지정은 플랫폼보다 우선하며,
지정한 렌더러의 초기화 실패는 오류로 표시합니다.

## 구성

```text
다른 기기의 브라우저
  → https://<임의 이름>.trycloudflare.com
  → Docker cloudflared
  → Docker Nginx:80
  → 게시된 wwwroot
```

- Nginx는 게시 결과를 읽기 전용으로 마운트합니다.
- `Cross-Origin-Opener-Policy: same-origin` 및
  `Cross-Origin-Embedder-Policy: require-corp`를 페이지·JS·WASM·워커 응답에
  붙입니다. HTTPS와 함께 Doroti의 WASM 스레드/`SharedArrayBuffer` 조건을 충족합니다.
- `.wasm` MIME은 Nginx 기본 `mime.types`의 `application/wasm`을 사용합니다.
  `.mjs` 워커는 별도로 `application/javascript`를 지정합니다. 게시된 `.br`·`.gz`
  파일은 요청의 `Accept-Encoding`에 따라 br, gzip 순으로 제공됩니다.
- 지문 붙은 `_framework` 파일은 `public, max-age=31536000, immutable`,
  `doroti.runtime-profile.json`은 `no-store`, 나머지는 `no-cache`입니다. 규칙은
  `nginx.conf`의 `map` 하나에 있어 격리 헤더 세 개와 같은 서버 단계의 `add_header`로 붙습니다.
  location 안에 `add_header`를 새로 쓰면 격리 헤더가 상속되지 않으므로 그렇게 하지 마세요.
- 로컬 확인 주소는 `http://localhost:5089`입니다. 기존 `doroti.ps1 run`의
  5088 포트 및 `launchSettings.json`과 독립적입니다.
- 다른 호스트 포트를 쓰려면 `-Port 5090` 또는 `$env:DOROTI_PREVIEW_PORT = '5090'`을 지정합니다.
- 이미지: `web.Dockerfile`로 만드는 `doroti-web-tunnel-nginx:alpine3.23`(공식 `alpine:3.23`과
  Alpine main 저장소의 `nginx`·`nginx-mod-http-brotli`), `cloudflare/cloudflared`와 `ngrok/ngrok`(태그 미지정).
  처음 `up` 때 이미지를 빌드합니다. Dockerfile을 바꾼 뒤에는 `docker compose build`로 다시 만드세요.
  cloudflared는 UDP 통신 환경에 영향을 덜 받도록 HTTP/2를 사용합니다.
- 시작 시 공개 HTTP 응답만 자동 확인합니다. 실제 기기의 렌더링·터치·브라우저
  WebGPU 지원 여부는 그 기기에서 별도로 확인해야 합니다.

Quick Tunnel은 인터넷에 공개되는 임시 테스트 URL이며 주소를 아는 사람은
접속할 수 있습니다. 같은 공유기에 있지 않아도 접속됩니다. 터널 재생성 시 주소가
바뀌고, 가용성 보장 없이 동시 진행 요청 200개 제한 및 SSE 미지원 제약이 있습니다.
테스트 후에는 `stop`으로 공유를 종료하세요.

공식 문서: [Cloudflare Quick Tunnels](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/do-more-with-tunnels/trycloudflare/),
[SharedArrayBuffer 조건](https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/SharedArrayBuffer).
