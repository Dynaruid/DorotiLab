# Doroti WebView 개선 계획

상태 `PARTIAL` · 작성일과 검증일 2026-11-30 · 검증 소스 `9dc284e5` + 이 작업의 변경분

Testbed의 **Material → WebView**에서 사용하는 `WebViewController`와 플랫폼별 어댑터를 개선했다. 각 절은 변경 전 문제와 구현 범위를 설명한다. 실행 검증 결과와 남은 환경은 문서 하단에 기록한다. [Testbed 실행 안내](samples/DorotiTestbedApp/README.ko.md) · [공통 WebView 계약](Doroti/src/Doroti.Ui/WebViewContracts.cs)

## 작업 순서

| 순서 | 작업 | 완료 기준 |
| --- | --- | --- |
| WV-01 | Windows 동일 문서 탐색 | 앵커 이동과 같은 문서의 뒤로·앞으로 이후 로딩이 끝나고 JS를 실행할 수 있다. |
| WV-02 | Windows 프로세스 복구 | 자동 복구 오류 후 명령을 계속 사용할 수 있고, 재생성이 필요한 장애에서 앱이 복구할 수 있다. |
| WV-03 | Android 탐색 콜백 | 이전 요청의 콜백이 현재 상태를 덮어쓰지 않고, 탐색당 종료 결과가 한 번 전달된다. |
| WV-04 | Web iframe 상태와 툴바 | 확인 가능한 로딩 상태를 표시하고, 현재 문서에서 실행 가능한 동작만 활성화한다. |
| WV-09 | Apple 탐색 콜백과 문서 세대 | `WKNavigation`이 없는 콜백을 처리하고, 동일 문서 이동이나 커밋 전 실패 뒤에도 기존 페이지와 통신할 수 있다. |
| WV-10 | Apple 프로필 삭제와 프로세스 복구 | 탐색이 겹쳐도 삭제 결과를 확인할 수 있고, 콘텐츠 프로세스 종료 후 앱에서 복구할 수 있다. |
| WV-06 | 컨트롤러 문서 준비 대기 | 앱이 요청한 문서를 기다리고, 해당 문서에서 JS를 실행할 수 있다. |
| WV-07 | JS 실행 결과와 오류 | 반환값과 실패 원인을 공통 API에서 구분하고, 호스트별 Promise 지원을 알 수 있다. |
| WV-08 | 앱 페이지와 양방향 호출 | 브리지 준비 후 C#에서 페이지 함수를 호출하고, 문서가 바뀌면 이전 호출을 종료한다. |
| WV-05 | Web 혼합 합성 성능 | 기존 경로와 `ImageBitmap` 후보를 같은 장면에서 비교하고 측정값과 채택 판단을 남긴다. |

WV-06은 WV-01·03·04·09에서 정리한 탐색과 문서 상태를 사용한다. WV-07은 해당 문서에 실행을 묶고, WV-08은 그 위에서 브리지 준비와 호출 수명을 관리한다. Apple 복구 뒤에는 새로 준비된 문서에서 WV-06·07·08을 다시 확인한다.

## WV-01 Windows 동일 문서 탐색

공유 세션의 `Navigate`는 호출 직후 `DocumentGeneration`을 올리고 `_loading`을 설정한다. `CompleteNavigation`은 일치하는 네이티브 탐색 ID의 완료로 로딩을 해제한다. 동일 문서의 앵커 이동은 `NavigationStarting` 없이 URL이 바뀔 수 있어, 현재 코드에서 로딩이 남거나 실행 중인 JS가 불필요하게 취소될 수 있다. 이 수정은 Windows App SDK와 Windows MAUI에 공통으로 적용한다. [공유 세션](packages/platforms/shared/Windows/WindowsWebViewSession.cs) · [WebView2 탐색 이벤트](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/navigation-events)

- [x] `SourceChanged`의 `IsNewDocument`와 `HistoryChanged`를 연결한다. 동일 문서 이동에서는 주소와 이력을 갱신하고, 기존 문서 세대와 JS 요청을 유지한다.
- [x] 탐색 명령 접수부터 실제 문서 교체까지 로딩과 요청 귀속을 관리한다. 새 문서로 확정된 탐색의 이전 JS는 `NavigationChanged`로 끝내고, 중첩 탐색에서 오래된 완료나 거부 콜백이 최신 로딩 상태를 바꾸지 않도록 한다. 핸들러 해제도 세션 종료 경로에 연결한다.
- [x] 두 Windows runner에서 앵커 이동, 같은 문서의 뒤로·앞으로, 새 문서 이동, 리다이렉트, 중단, 연속 탐색을 검증한다. 주소와 이력, `IsLoading`, 문서 세대, 대기 중인 JS의 완료 결과를 확인한다.

## WV-02 Windows 프로세스 복구

현재 `ProcessFailed`는 모든 `ProcessFailedKind`에서 `_processFailed`를 설정하고 이후 명령을 거부한다. WebView2는 GPU·유틸리티 프로세스 종료를 자동 복구할 수 있으며, 메인 렌더러 종료와 브라우저 프로세스 종료에는 서로 다른 조치가 필요하다. [오류 처리 코드](packages/platforms/shared/Windows/WindowsWebViewSession.cs) · [WebView2 프로세스 복구](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-related-events)

- [x] 자동 복구되는 GPU·유틸리티 종료와 하위 프레임 장애는 진단으로 남기고 세션을 계속 사용할 수 있게 한다. 메인 렌더러의 응답 지연은 재시도 여부를 판단할 수 있게 표시한다.
- [x] 메인 렌더러 종료에서는 새로고침 복구를 제공하고, 브라우저 프로세스 종료 또는 새로고침 복구 실패에서는 기존 컨트롤러를 해제한 뒤 새 컨트롤러를 연결한다. Testbed WebView 화면에서 복구 동작을 제공하고 기존 `PlatformViewCoordinator`로 종료·재생성 순서를 관리한다.
- [x] 실패 시 대기 명령을 한 번만 끝내고, 이전 컨트롤러에서 늦게 도착한 콜백이 복구된 화면에 반영되지 않게 한다. 자동 복구 후 `State`·JS가 동작하는지, 재생성 후 탐색·입력·포커스가 돌아오는지 두 runner에서 확인한다. 프로세스 유형별 분기는 제어된 입력으로 검증하고 실제 런타임 복구 결과도 기록한다.

## WV-03 Android 탐색 콜백

`OnReceivedError`는 메인 프레임 여부만 확인한 뒤 현재 `_loading`을 끄고 `Failed`를 보낸다. `OnPageFinished`는 `_expectedUrl`과 일치하면 이미 종료된 탐색에도 `Completed`를 보낼 수 있다. 이전 요청의 늦은 실패나 같은 URL 재탐색에서 상태 귀속이 잘못될 가능성이 있다. [Android 세션](packages/platforms/maui/Doroti.Host.Maui/AndroidWebViewSession.cs) · [Android WebViewClient 계약](https://developer.android.com/reference/android/webkit/WebViewClient)

- [x] 명령 요청, 메인 프레임 시작, 리다이렉트, 표시 가능 시점, 종료를 한 흐름으로 관리한다. 요청 세대와 관측한 콜백 상태를 사용하고, 같은 URL의 연속 요청에서는 URL 비교 외에 콜백 순서와 요청 시작 여부를 확인한다.
- [x] 실패·중단·완료를 한 번만 반영한다. 이전 요청의 늦은 완료·오류와 하위 리소스 오류가 현재 탐색의 결과를 바꾸지 않게 한다. TLS 오류 시 인증서 거부를 유지하며 브리지 설치는 유효한 문서의 완료에 연동한다.
- [x] 기존 콜백 경로에서 제어된 페이지로 A→B 연속 탐색, 같은 URL 새로고침, 리다이렉트, 네트워크 실패와 복귀, 중단 직후 재탐색을 검증한다. Testbed Vulkan의 provider 버전·ABI, 주소·상태와 이전 문서 JS 무효화 결과를 기록한다. [Android Testbed manifest](samples/DorotiTestbedApp/android/application-manifest.json) · [Android 합성 호스트](packages/platforms/maui/Doroti.Host.Maui/AndroidPlatformViewHost.cs)
- [x] `NavigationListener`를 제공하는 provider에서 같은 입력으로 네이티브 탐색 ID별 종료 결과를 확인한다.

## WV-04 Web iframe 상태와 툴바

iframe의 `load`는 페이지 표시가 차단된 경우에도 도착할 수 있다. 현재 `#loaded`는 `Committed`와 `Completed`를 발행하고, Testbed는 초기 HTML에서 읽은 `Features`를 이후에도 사용한다. 교차 출처 이동 후에도 JS 또는 새로고침 버튼이 활성화될 수 있다. [iframe 어댑터](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts) · [Testbed 툴바](samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs) · [iframe 로딩 동작](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe#error_and_load_event_behavior)

- [x] iframe 이벤트 수신, 확인된 문서 준비, 결과 확인 불가를 앱에 전달할 수 있게 한다. `NavigationStateKnown` 등 기존 상태 필드를 활용하고, 교차 출처의 표시 여부와 최종 URL은 관측 가능한 범위에서만 보고한다. 공통 DTO를 확장할 경우 기존 생성자·열거값과 직렬화 호환성을 확인한다.
- [x] 현재 문서의 동일 출처 여부와 로딩 상태에 따라 JS·새로고침 가능 여부를 갱신한다. Testbed는 최신 상태를 사용하고, 앞선 문서의 늦은 상태 응답이 버튼이나 주소를 되돌리지 않게 한다. 동일 출처 HTML로 돌아오면 지원 동작이 다시 활성화되어야 한다.
- [x] 로컬 HTML, 동일 출처 페이지, 표시를 허용한 교차 출처 페이지, iframe 포함이 차단된 페이지, 로컬 복귀를 기존 브라우저 검증 흐름에서 확인한다. 상태 문구와 버튼, 입력 포커스, 숨겼다 표시할 때 문서가 유지되는지를 확인한다. [브라우저 기능 검증](packages/platforms/web/tests/browser-features.mjs)

## WV-09 Apple 탐색 콜백과 문서 세대

macOS AppKit·iOS·Mac Catalyst는 `AppleWebViewSession`을 공유한다. WebKit은 일부 뒤로·앞으로 캐시 탐색에서 `DidCommit`이나 커밋 전 실패 콜백에 `nil`을 넘길 수 있다. 현재 `Notify`는 `navigation.Handle`을 바로 읽는다. 또한 탐색을 시작하면서 문서 세대를 올리고, 브리지는 커밋에서만 새 세대를 받는다. 커밋 전 실패로 기존 페이지가 남으면 그 페이지의 메시지가 이전 세대로 거절될 수 있다. [Apple 탐색 상태](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [브리지의 문서 세대 검사](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [WebKit 콜백 구현](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/Cocoa/NavigationState.mm#L882-L926)

- [x] `WKNavigation`이 없는 콜백을 받아도 핸들을 역참조하지 않도록 한다. 현재 탐색과의 관계를 확인할 수 있는 경우에만 진행·종료 상태를 반영하고, 늦거나 귀속이 불명확한 콜백이 다른 요청의 성공으로 처리되는 경로를 막는다.
- [x] 요청을 식별하는 `NavigationId`와 실제 활성 문서의 `DocumentGeneration`을 각각 추적한다. 새 문서 커밋과 캐시에서 돌아온 문서의 재활성화에서 세대와 브리지를 갱신한다. 커밋 전 실패·중단으로 기존 문서가 남으면 기존 세대로 통신을 이어간다.
- [x] `WKWebView`의 공개 속성 관찰로 앵커 이동과 `pushState` 이후 주소·뒤로·앞으로 상태를 갱신한다. 동일 문서 이동에서는 문서 세대를 유지하고, 세션을 닫을 때 관찰을 해제한다. [WKWebView 속성 관찰 계약](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/API/Cocoa/WKWebView.h#L161-L219)
- [ ] 콜백에 탐색 객체가 없는 경우와 연속 탐색 중 늦은 콜백을 확인한다. Testbed에서 앵커 이동, `pushState`, 캐시를 통한 뒤로·앞으로, 커밋 전 실패·중단 후 기존 페이지의 JS와 메시지를 검증한다.

## WV-10 Apple 프로필 삭제와 프로세스 복구

`ClearData`는 프로필을 대상으로 하지만 현재 JS 평가와 같은 대기 목록을 사용한다. 탐색 시 호출은 `NavigationChanged`로 끝날 수 있고, 이미 요청한 삭제의 완료 콜백은 그 뒤에 도착할 수 있다. 또 콘텐츠 프로세스가 종료되면 `_failed` 검사에서 `Reload`도 거절한다. [탐색 시 대기 종료](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [프로필 삭제](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [프로세스 종료](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [WebKit 삭제 완료 계약](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/API/Cocoa/WKWebsiteDataStore.h#L63-L74)

- [x] 프로필 삭제 요청을 문서별 JS 대기에서 분리한다. 탐색과 중첩돼도 WebKit의 완료 콜백으로 삭제 결과를 한 번만 반영한다. 호출자 취소는 결과를 기다리는 동작에 적용하고, 이미 진행 중인 프로필 삭제의 실제 완료는 콜백까지 추적한다.
- [x] 콘텐츠 프로세스 종료 시 이전 문서의 대기와 브리지 상태를 정리한다. WKWebView의 복구용 새로고침을 제공하고, 새로고침으로 복구할 수 없는 경우에는 컨트롤러를 재생성한다. Testbed의 재시도 동작은 WV-02와 같은 화면 흐름을 사용한다.
- [ ] 검증용 프로필의 삭제 중 탐색·취소·해제를 확인한다. 진행 중인 프로필 삭제는 실제 완료 신호와 대조한다. 콘텐츠 프로세스 종료 후 대기 요청이 한 번 종료되고, 복구 후 탐색과 JS·브리지가 동작하며 이전 콜백이 새 문서에 반영되지 않는지 확인한다.

## WV-06 컨트롤러 문서 준비 대기

`Ready`는 플랫폼 뷰 핸들이 생성되면 완료된다. Windows는 첫 HTML 로드를 뷰가 표시될 때 시작한다. 현재 앱은 `ExecuteAsync`와 `Changed` 이벤트, `State` 조회를 조합해 어느 문서에 JS를 실행할지 판단한다. [WebViewController](Doroti/src/Doroti.Framework.Services/WebViewController.cs) · [Windows App SDK 초기 로드](packages/platforms/windowsappsdk/Doroti.Host.WindowsAppSdk/WindowsWebViewComposition.cs) · [Windows MAUI 초기 로드](packages/platforms/maui/Doroti.Host.Maui/WindowsMauiPlatformViewFactory.cs)

- [x] `NavigateAndWaitAsync()`와 `WaitForDocumentAsync()`를 추가한다. 탐색 완료 후 `NavigationId`와 `DocumentGeneration`이 담긴 문서 정보를 반환한다. 현재 문서가 이미 준비됐다면 상태를 즉시 반환하고, 교차 출처 iframe의 상태를 확인할 수 없으면 WV-04의 상태 계약을 적용한다.
- [x] 탐색을 요청할 때부터 결과를 추적해 빠른 완료 이벤트도 놓치지 않게 한다. 탐색 실패, 대체 탐색, 취소, 시간 초과, 컨트롤러 해제 시 대기를 종료한다. 새로 준비된 다른 문서를 이전 탐색의 결과로 반환하는 경로를 막는다.
- [x] `EvaluateJavaScriptAsync()`에서 대상 문서의 세대를 받도록 한다. Testbed에서 초기 HTML과 URL을 연 직후 제목 읽기, A→B 연속 탐색, 앵커 이동, 실패·취소·해제를 확인한다. JS가 목표 문서에 적용되고 완료된 대기가 남지 않는지를 함께 확인한다. [명령의 문서 세대](Doroti/src/Doroti.Ui/WebViewContracts.cs) · [Testbed 제목 읽기](samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs)

## WV-07 JS 실행 결과와 오류

현재 Web은 `Promise`의 결과를 기다리고 Windows·Android·Apple·Qt의 평가 코드는 `Promise` 반환을 거부한다. 문서가 로딩 중일 때도 Web은 `Unsupported`를, Windows와 Android는 `NotReady`를 반환한다. `WebViewFeatures.JavaScript`는 이 차이를 표현하지 못한다. [Web JS 평가](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts) · [Windows JS 평가](packages/platforms/shared/Windows/WindowsWebViewSession.cs) · [Android JS 평가](packages/platforms/maui/Doroti.Host.Maui/AndroidWebViewSession.cs) · [Apple JS 평가](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [Qt JS 평가](packages/platforms/qt/native/src/doroti_webview_qt.cpp)

- [x] `EvaluateJavaScriptAsync()`의 결과에서 JSON 값과 `undefined`를 구분한다. `EvaluateJavaScriptAsync<T>()`에서 형식을 지정해 읽을 수 있게 하고, AOT 경로에서는 호출자가 제공하는 `JsonTypeInfo<T>`로 역직렬화한다. 명시적인 JSON `null`을 보존한다. [현재 결과 형식](Doroti/src/Doroti.Ui/WebViewContracts.cs)
- [x] 즉시 반환값 평가와 Promise 결과 대기의 지원 범위를 기능 조회로 제공한다. 준비 대기, 미지원, JS 예외, 직렬화 실패, 시간 초과, 문서 교체, 호출자 취소가 호출 코드에서 구분되게 한다. 호출자 대기와 엔진 실행의 종료 시점이 다를 수 있으므로 실제 실행이 끝날 때까지 요청 한도를 관리한다.
- [x] Apple의 Promise 결과 대기는 WebKit 공개 `callAsyncJavaScript`에 연결한다. 호출 완료와 네이티브 실행 종료를 추적해, 지연된 콜백이 결과를 덮거나 엔진의 대기 한도가 조기에 풀리지 않도록 한다. [Apple 대기 정리](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [WebKit 비동기 JS API](https://developer.apple.com/documentation/webkit/wkwebview/callasyncjavascript%28_%3Aarguments%3Ain%3Ain%3Acompletionhandler%3A%29)
- [x] 공통 회귀와 Chromium 두 실행 모드에서 원시값, 배열·객체, `null`, `undefined`, 예외, 직렬화 실패, Promise 성공·거부와 탐색·취소·해제에 따른 대기 종료를 확인한다.
- [ ] Apple 런타임에서 Promise 완료·거부와 탐색·취소·해제 후 지연 콜백을 확인한다.

## WV-08 앱 페이지와 양방향 호출

현재 페이지는 `postMessage`로 앱에 이벤트를 보낼 수 있다. Windows에서는 `Completed` 발행과 브리지 설치 완료 사이에 간격이 생길 수 있다. Web의 iframe도 초기화 메시지를 보내며 페이지 쪽 응답이 준비되었는지를 별도 상태로 전달할 필요가 있다. [공개 명령·이벤트](Doroti/src/Doroti.Ui/WebViewContracts.cs) · [Windows 브리지 설치](packages/platforms/shared/Windows/WindowsWebViewSession.cs) · [Web 브리지 초기화](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts)

- [x] 앱이 관리하는 페이지에서 브리지 초기화 응답을 받은 뒤 문서별 `BridgeReady`를 전달한다. 문서 교체와 프로세스 종료·해제 시 상태를 갱신한다. Apple은 WV-09의 활성 문서 세대를 사용하고, 커밋 전 실패로 같은 페이지가 남으면 기존 브리지 상태를 유지한다. 기존 `MessageOrigins`와 메인 프레임 정책을 사용하고, 호스트가 확인한 출처, 문서 세대, 요청 ID로 응답을 대조한다.
- [x] `CallPageAsync()`로 페이지에서 등록한 함수를 호출하고 JSON 인자와 결과를 주고받는다. 비동기 결과, 오류, 시간 초과, 호출자 취소, 문서 교체를 처리하고, 대체되거나 해제된 문서에서 온 늦은 응답을 폐기한다.
- [x] Testbed의 제목 읽기에 **C#에서 설정 전달 → 페이지에서 비동기 응답 → 대기 중 탐색 시 이전 호출 종료** 시나리오를 추가한다. 네이티브에서는 manifest에 등록된 앱 콘텐츠를, Web에서는 동일 출처에 배포한 페이지를 사용한다. 정상 응답, 페이지 오류, 브리지 준비 전 호출, 허용 출처 밖의 메시지와 이전 문서 응답을 확인한다. [앱 콘텐츠 열기](Doroti/src/Doroti.Framework.Services/WebViewController.cs) · [Qt 메시지 지원 범위](packages/platforms/qt/Doroti.Host.Qt/QtWebViewSession.cs)

페이지의 첫 스크립트부터 테마나 초기 설정이 필요하면 **문서 시작 스크립트 등록**을 후속으로 추가한다. 등록 완료 후 탐색을 시작하고, 적용할 출처와 메인 프레임, 호스트별 지원 여부, 해제 시점을 명시한다. 검증에서는 페이지 첫 스크립트보다 먼저 실행되고 등록을 해제한 뒤 다음 문서에는 적용되지 않는지 확인한다. [WebView2 문서 시작 API](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.addscripttoexecuteondocumentcreatedasync) · [AndroidX 문서 시작 API](https://developer.android.com/reference/androidx/webkit/WebViewCompat)

## WV-05 Web 혼합 합성 성능

Web 혼합 장면은 캐시를 재사용할 수 없는 일반 래스터 조각을 `SKBitmap`으로 그리고 RGBA 배열로 변환해 DOM 캔버스로 전달한다. 외부 텍스처가 들어간 조각에는 기존 `ImageBitmap` 경로가 있다. 비용을 확인한 뒤, GPU로 렌더링하는 일반 조각에도 이 경로를 적용할 수 있는지 비교한다. [캐시와 래스터 전송](packages/platforms/web/Doroti.Host.Web/BrowserPlatformViewHost.cs) · [텍스처 조각 캡처](packages/platforms/web/Doroti.Host.Web/DorotiWebWorkerSurface.Textures.cs) · [DOM 합성](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.composition.ts)

- [x] WebView 0·1·4개에서 유휴, 스크롤, 창 크기 변경, 패널 이동의 기준선을 남긴다. 변경 전후에 브라우저·렌더러·실행 모드·화면 배율·입력·장면을 맞추고, 캐시 재사용과 새로 그리는 조각을 확인한다.
- [x] CPU 조각 그리기·RGBA 변환, 프레임당 전송 바이트, DOM 반영 시간과 프레임 간격 p95를 계측한다. `ImageBitmap` 후보에서는 GPU 조각 캡처 비용과 자원 해제까지 포함한다. Android 비교 시 Testbed Vulkan에서 HardwareBuffer 공유와 readback 중 실제 경로를 기록한다. [Android 전송 선택](packages/platforms/maui/Doroti.Host.Maui/AndroidPlatformViewHost.cs)
- [x] 투명도·클립·레이어 순서·입력 동작과 래스터 캐시·프레임 자원 한도·해제를 확인한다. 기존 RGBA 경로와 GPU 후보의 측정 환경, 지표와 채택 판단을 남긴다.

### Web 성능 측정

빌드 `817e0e3b27ad47d4adad0cc1d7b0f935`의 같은 장면을 두 차례 비교했다. Windows `10.0.26300`, Chrome `158.0.8127.37`, AMD Radeon 780M의 ANGLE D3D11, `compatible`의 `worker-direct-webgl`, 1180×760·DPR 1을 사용했다. 4개 장면은 프레임 4개의 콘텐츠를 모두 확인한 뒤 시작했다. 생성 설정을 갱신할 때마다 다시 만들어 오류 화면이 섞이던 초기 측정은 이 표에서 제외했다.

휠 입력 16회, 너비 24px 변경 8회, 드래그 이동 20회를 각각 적용했다. 유휴 구간에는 휠이나 포인터 입력을 보내지 않았다. 셀의 범위는 각 실행에서 구한 값의 최솟값과 최댓값이다. 커밋이 1회인 경우에는 간격을 계산할 수 없다.

| WebView 수 | 입력 | DOM 커밋 수 RGBA → ImageBitmap | 커밋 간격 p95(ms) | DOM 적용 p95(ms) |
| --- | --- | --- | --- | --- |
| 0 | 유휴 | 0 → 0 | — → — | — → — |
| 0 | 스크롤 | 13–15 → 48–55 | 75.6–112.9 → 46.9–48.0 | 5.0–5.4 → 0.5 |
| 0 | 창 크기 변경 | 1–4 → 32–34 | 491.3 → 92.7–97.5 | 4.2–5.8 → 0.4–0.7 |
| 0 | 패널 이동 | 22–23 → 22 | 53.8–55.1 → 49.4–52.1 | 2.5–3.3 → 0.3 |
| 1 | 유휴 | 0 → 0 | — → — | — → — |
| 1 | 스크롤 | 20–21 → 46–53 | 56.3–95.2 → 47.6–48.7 | 3.2–3.3 → 0.5 |
| 1 | 창 크기 변경 | 7–9 → 26–29 | 186.6–198.5 → 99.0–100.3 | 3.0–3.8 → 0.4–0.5 |
| 1 | 패널 이동 | 22 → 22 | 49.8–50.0 → 49.3–50.4 | 0.4–0.5 → 0.2 |
| 4 | 유휴 | 0 → 0 | — → — | — → — |
| 4 | 스크롤 | 18 → 43–48 | 74.8–91.0 → 46.7–64.1 | 3.5–4.0 → 0.6 |
| 4 | 창 크기 변경 | 5–7 → 16–30 | 198.1–395.5 → 89.6–97.9 | 3.1–3.9 → 0.4–0.7 |
| 4 | 패널 이동 | 22 → 22–23 | 50.0–50.4 → 53.0–53.7 | 0.4 → 0.3 |

스크롤 중 새 조각을 그릴 때의 프레임당 p95다. `ImageBitmap` 바이트는 GPU 픽셀의 논리 크기다.

| WebView 수 | RGBA CPU 그리기 / 변환(ms) | RGBA 관리 배열(bytes) | ImageBitmap GPU 그리기·제출 / 캡처(ms) | ImageBitmap 논리 크기(bytes) | 재사용 조각 RGBA → ImageBitmap |
| --- | --- | --- | --- | --- | --- |
| 0 | 11.5–15.0 / 42.8–46.0 | 7,174,400 | 3.9–4.0 / 4.1–4.2 | 7,174,400 | 1 → 1 |
| 1 | 4.7–4.8 / 27.1–27.9 | 4,270,728 | 6.9–8.2 / 5.5–7.4 | 4,270,728 | 4 → 4 |
| 4 | 14.4–15.0 / 30.0–40.4 | 4,270,728 | 6.0–6.5 / 7.0–8.5 | 4,270,728 | 4 → 4 |

두 번의 정지 장면 비교에서 채널 차이가 8을 넘은 픽셀은 896,800개 중 각각 0·74·74개였다. 입력 포커스와 값 입력, 클립과 패널 겹침을 확인했다. 화면의 `requestAnimationFrame` 간격 p95는 약 6ms였다. 커밋과 rAF는 브라우저에서 관측한 시간 신호이며 화면 출력 주기는 별도 계측 대상이다.

같은 빌드의 자원 검증에서 장면당 두 경로를 모두 실행했다. 관측한 프레임의 최대 래스터 저장량은 7,320,320바이트로 64MiB 한도 이내였다. `pagehide` 이후 모든 조합에서 worker가 `disposed`에 도달하고 WebView DOM이 제거되는 것을 확인했다. 일반 실행의 RGBA 경로는 Chromium 소프트웨어 GPU에서도 검증했다.

`ImageBitmap`은 스크롤과 창 크기 변경의 DOM 적용 비용을 줄였고, 패널 이동의 커밋 간격은 개선이 일정하지 않았다. 확인 범위는 Chrome 호환 모드와 한 하드웨어 조합이다. 기본은 RGBA로 두고, GPU 캡처가 가능한 환경에서 계측 옵션으로 `ImageBitmap`을 선택하도록 했다. [계측 스크립트](packages/platforms/web/tests/measure-webview-composition.mjs)

`python Doroti/eng/run-with-timeout.py node packages/platforms/web/tests/measure-webview-composition.mjs <wwwroot> <output-dir> --hardware`를 실행하면 조각별 비교 로그와 `composition.json`, 0·1·4개 스크린샷을 저장한다. 원본 자료는 삭제 가능한 `Doroti/artifacts`에 두고 위 표에 시행 조건과 결과를 보존했다.

## 공통 검증과 인계

- 콜백과 상태 전이, 자원 소유권을 코드에서 먼저 분석하고 수정안을 적용한 뒤 실행으로 확인한다. 관련 변경을 묶어 해당 플랫폼을 검증하고, 공통 계약이 바뀌면 Apple·Qt 소비 경로도 빌드와 기본 동작을 확인한다.
- Apple 검증은 macOS AppKit, Mac Catalyst, iOS Simulator, iPhone에서 각각 실행한 범위를 기록한다. iOS·Catalyst의 WebView는 UIKit Graphite Metal 경로에서 확인한다. 2026-10-05의 iPhone HTML·JS·메시지 결과는 당시 실행 기록이다. 이번 계획의 캐시 탐색, 삭제 중 탐색, Promise 결과, 프로세스 복구는 변경한 빌드에서 검증한다. [UIKit 호스트 연결](packages/platforms/maui/Doroti.Host.Maui/DorotiMauiSurface.cs) · [이전 iPhone 검증](history/26/10/05/work3-summary.md#L45)
- 테스트 실행은 20분 외부 타임아웃을 적용하고 대부분의 반복 검증은 30회 이내로 한다. 플랫폼별 실행은 Testbed 안내와 배포 도구를 사용한다. [저장소 지침](.github/copilot-instructions.md) · [타임아웃 도구](Doroti/eng/run-with-timeout.py) · [배포 도구](helpers/deploy-helper/README.md)
- 각 항목의 완료는 체크박스와 함께 검증한 커밋·빌드, 엔진 또는 provider 버전, 입력 절차, 관측 결과를 기록한다. 성능에는 측정 환경과 기준선을 남기고, 실행이 남은 항목에는 대상과 이유를 명시한다.

### 빌드와 기능 검증

| 대상 | 빌드와 엔진 | 실행 및 관측 |
| --- | --- | --- |
| 공통 | `Doroti.Scroll.Tests`, Debug | 전체 스위트와 `--webview`를 각각 실행했다. 완료 이벤트가 명령 응답에 앞선 탐색, 대체·실패·중단·취소·시간 초과·해제, 동일 문서 세대, 형식 지정 결과, 브리지의 출처·세대·요청 귀속을 확인했다. |
| Windows App SDK · MAUI | .NET SDK `10.0.403`, Debug x64, WebView2 `158.0.4370.45`, 192 DPI | 두 runner에서 초기 HTML 제목, 앱 HTML의 비동기 설정·오류, 앵커·뒤로·앞으로의 문서 식별자 유지, 탐색에 따른 페이지 호출 종료를 확인했다. 전용 테스트 컨트롤러에서 GPU 종료는 화면과 JS를 유지했다. 렌더러 종료에 `Recover WebView`를 사용해 새로고침했고 브라우저 프로세스 종료 뒤에는 앱 콘텐츠를 재개하고 제목·입력·포커스를 확인했다. |
| Chromium | 빌드 `817e0e3b27ad47d4adad0cc1d7b0f935`, SDK `10.0.403`, Mono `10.0.15`, Emscripten `3.1.56`, Debug non-AOT, Chromium `158.0.8127.18` | `browser-features.mjs --webview-only`를 `threaded`·`compatible`로 실행했다. 로컬 HTML·동일 출처·교차 출처 허용·차단·로컬 복귀, 주소·툴바, 포커스·숨김 후 상태 유지, 허용된 교차 출처 메시지, JS 결과와 Promise, 준비 응답·페이지 오류·이전 호출 종료를 확인했다. |
| Android API 33 | .NET SDK `10.0.403`, Debug x64, Pixel 5, provider `109.0.5414.123`, `SharedPersistent`, APK SHA-256 `176d76a9d9fc93e9d1038e67e70475c70146050371002c5e8ed7ddba6c43a05a` | 설치 APK의 해시가 빌드 산출물과 일치했다. Testbed Vulkan은 NVIDIA RTX 4060 Laptop GPU와 API 상한 1.1을 기록했다. `goldfish_vulkan`에서 `Import AHardwareBuffer`가 관측됐다. 초기 HTML에서 앱 페이지를 열어 설정 수신, 페이지 오류, 새 HTML에서 이전 페이지 호출 종료를 확인했다. 이 provider는 AndroidX 탐색 리스너를 제공하지 않아 기존 콜백 경로를 실행했다. |
| Android API 36·37 | .NET SDK `10.0.403`, Debug x64, provider `133.0.6943.137`·`145.0.7632.218`, `Ephemeral`, API 37 설치 APK SHA-256 `90276ca9d28571886dd22109f6a59319fba7296fd56b8d6620049e6bad4d2033` | 두 provider에서 임시 프로필과 앱 페이지의 설정 응답을 확인했다. API 36은 로컬 HTTP를 `ERR_CLEARTEXT_NOT_PERMITTED`로 거부했다. API 37 Testbed의 Goldfish GFXStream Vulkan에서 로컬 서버의 A→B, 302, 같은 URL 새로고침과 문서 식별자를 관측했다. 두 provider 모두 `navigationListener=False`를 보고했다. |
| Android API 37.2 | Google APIs 이미지 r7 x64, 16KiB 페이지, WebView `149.0.7827.5`, AndroidX WebKit `1.17.1`, SDK `10.0.403`, Debug `Ephemeral`, APK SHA-256 `28e1d92a466284dbb55d054f9d8b634e1255bb013df8eca1f6a8f607a34c323a` | 설치 해시가 빌드 산출물과 일치했다. Testbed가 `navigationListener=True`와 Goldfish GFXStream Vulkan의 NVIDIA RTX 4060 Laptop GPU를 보고했다. 앱 콘텐츠의 설정 응답과 네이티브 탐색별 종료 결과를 확인했다. |
| Qt/Linux | .NET SDK `10.0.400`, Debug x64, Qt `6.10.2`, QtWebEngine Chromium `134`, WSL Ubuntu Xvfb xcb, Graphite Vulkan API 1.2 | Linux Testbed와 Qt 네이티브 호스트를 빌드했다. 로컬 HTML 표시에 이어 툴바로 manifest에 등록된 앱 콘텐츠를 열었다. Qt의 페이지 발신 메시지는 manifest 콘텐츠에서 지원하며 C# 페이지 함수 호출과 Promise 대기는 기능 조회에서 미지원으로 보고한다. |

Windows의 분류 함수에 WebView2 `ProcessFailedKind` 열거값 10개를 직접 넣었다. 브라우저는 `Recreate`, 메인 렌더러 종료는 `Reload`, 메인 렌더러 무응답은 `Retry`, 하위 프레임·GPU·유틸리티 등의 종료는 `None`을 반환했다. App SDK의 첫 실제 재생성 시도에서는 닫힌 WebView2 합성 컨트롤러가 `0x8007139F`를 반환했다. 복구 중 해당 컨트롤러의 배치·입력을 막고 재실행해 통과했다. [Windows 공유 세션](packages/platforms/shared/Windows/WindowsWebViewSession.cs) · [App SDK 합성 컨트롤러](packages/platforms/windowsappsdk/Doroti.Host.WindowsAppSdk/WindowsWebViewComposition.cs)

두 Windows runner의 로컬 HTTP fixture에서 A의 연결을 3초 뒤 닫도록 하고 A 직후 B를 열었다. B의 제목과 문서 식별자가 A 종료 뒤에도 유지됐다. `/r`의 302가 `/b`에서 완료됐고, 같은 주소를 새로고침하면 문서 식별자가 바뀌었다. 응답이 지연 중인 `/slow`를 툴바에서 중단하고 B를 다시 열어 제목을 읽었다. 네트워크 페이지 시작은 격리한 테스트 WebView2의 DevTools로 보내고, 새로고침·중단·제목 읽기는 Testbed 툴바에서 실행했다. 이 검증 중 주소의 편집 상태와 화면 해제 중 콜백이 겹치는 경로를 찾아 수정했다. [Testbed WebView](samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs)

Android의 로컬 fixture에는 ADB reverse를 사용했다. API 37의 기존 콜백 경로에서 A가 취소된 뒤 B의 제목과 문서 식별자가 유지됐고, 단독 연결 실패 후에도 B로 복귀했다. `/slow`가 응답을 스트리밍하는 동안 툴바에서 중단해 서버가 1.25초에 연결 종료를 관측했고 즉시 B로 돌아왔다. 완료를 확인하는 JS와 활성 문서 초기화가 같은 식별자를 쓰도록 정리했다. [Android 공유 세션](packages/platforms/maui/Doroti.Host.Maui/AndroidWebViewSession.cs)

API 37.2에서는 테스트 빌드에 `DOROTI_ANDROID_WEBVIEW_EVIDENCE=1`을 넣고 같은 로컬 fixture를 실행했다. 탐색 12–21의 네이티브 식별자를 시작·완료에 대조해 각각 종료 이벤트 한 건을 확인했다. DevTools에서 A→B를 실행하면 A의 실패가 먼저 도착했고 B는 정상 완료됐다. 302가 `/b`로 이어졌고 툴바의 같은 URL 새로고침은 요청 ID `3`으로 완료됐다. 스트리밍 중 중단은 `NavigationStopped` 한 건과 서버 연결 종료를 약 1.15초에 남겼다. 단독 네트워크 오류 뒤 페이지 B가 다시 로드됐다. 별도 A를 **Open app page**로 대체했을 때 A는 `NavigationChanged` 한 건으로 종료됐고, 그 뒤에 온 A의 네이티브 완료는 무시됐다. 앱 콘텐츠는 요청 ID `4`로 완료돼 새 문서 식별자를 유지했다. 오류 상세는 `NAVIGATION_GET_WEB_RESOURCE_ERROR`를 지원할 때 조회한다. [AndroidX Navigation API](https://developer.android.com/reference/androidx/webkit/Navigation#getWebResourceError())

### Apple 실행이 남은 범위

| 대상 | 확인한 범위 | 남은 실행 |
| --- | --- | --- |
| macOS AppKit | Microsoft.macOS .NET 10 `27.2` 참조로 공유 세션 컴파일, 경고·오류 0 | 실제 WKWebView에서 앵커·`pushState`·BFCache·커밋 전 실패, 프로필 삭제와 복구 |
| Mac Catalyst | Microsoft.MacCatalyst .NET 10 `27.2` 참조로 공유 세션 컴파일, 경고·오류 0 | UIKit Graphite Metal에서 같은 탐색·삭제·복구와 JS·브리지 |
| iOS Simulator | Microsoft.iOS .NET 10 `27.2` 참조로 공유 세션 컴파일, 경고·오류 0 | 시뮬레이터의 UIKit Graphite Metal 및 WKWebView 실행 |
| iPhone | iOS 공유 소스에 같은 참조 컴파일 적용 | 물리 iPhone의 UIKit Graphite Metal, Promise, 프로필 삭제·탐색·복구 |

현재 Windows 작업 환경에서 Xcode나 실행할 Apple 기기에 접근할 수 없어 위 런타임 체크는 열어 둔다. 활성 문서를 교체할 때 진행 중인 문서 확인 상태를 초기화했다. 이후 Apple 공유 세션과 리소스 연결 소스의 macOS·Catalyst·iOS 참조 컴파일을 다시 통과했다. 재검증은 로컬 앱 페이지에서 대기 중인 호출이 있는 상태로 뒤로·앞으로와 커밋 전 실패를 일으킨 뒤 문서 식별자·이전 페이지 응답을 확인하고, 전용 프로필에서 삭제와 탐색을 겹친 다음 콘텐츠 프로세스를 종료해 `Recover WebView`로 복구한다. [Apple 공유 세션](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [Testbed 실행 안내](samples/DorotiTestbedApp/README.ko.md)

Testbed의 설정은 `BridgeReady` 이후에 전달하므로 조건부 후속 항목인 문서 시작 스크립트 등록을 사용하지 않는다. [앱 콘텐츠](samples/DorotiTestbedApp/assets/webview/index.html)
