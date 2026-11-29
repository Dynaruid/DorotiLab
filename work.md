# Doroti WebView 개선 계획

상태 `PLANNED` · 작성일 2026-11-30 · 소스 검토 기준 `5a0e59e9`

Testbed의 **Material → WebView**에서 사용하는 `WebViewController`와 플랫폼별 어댑터를 대상으로 한다. 구현과 실행 검증은 대기 중이다. [Testbed 실행 안내](samples/DorotiTestbedApp/README.ko.md) · [공통 WebView 계약](Doroti/src/Doroti.Ui/WebViewContracts.cs)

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

공유 세션의 `Navigate`는 호출 직후 `DocumentGeneration`을 올리고 `_loading`을 설정한다. `CompleteNavigation`은 일치하는 네이티브 탐색 ID의 완료로 로딩을 해제한다. 동일 문서의 앵커 이동은 `NavigationStarting` 없이 URL이 바뀔 수 있어, 현재 코드에서 로딩이 남거나 실행 중인 JS가 불필요하게 취소될 수 있다. 이 수정은 Windows App SDK와 Windows MAUI에 공통으로 적용한다. [공유 세션](packages/platforms/shared/Windows/WindowsWebViewSession.cs#L213) · [WebView2 탐색 이벤트](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/navigation-events)

- [ ] `SourceChanged`의 `IsNewDocument`와 `HistoryChanged`를 연결한다. 동일 문서 이동에서는 주소와 이력을 갱신하고, 기존 문서 세대와 JS 요청을 유지한다.
- [ ] 탐색 명령 접수부터 실제 문서 교체까지 로딩과 요청 귀속을 관리한다. 새 문서로 확정된 탐색의 이전 JS는 `NavigationChanged`로 끝내고, 중첩 탐색에서 오래된 완료나 거부 콜백이 최신 로딩 상태를 바꾸지 않도록 한다. 핸들러 해제도 세션 종료 경로에 연결한다.
- [ ] 두 Windows runner에서 앵커 이동, 같은 문서의 뒤로·앞으로, 새 문서 이동, 리다이렉트, 중단, 연속 탐색을 검증한다. 주소와 이력, `IsLoading`, 문서 세대, 대기 중인 JS의 완료 결과를 확인한다.

## WV-02 Windows 프로세스 복구

현재 `ProcessFailed`는 모든 `ProcessFailedKind`에서 `_processFailed`를 설정하고 이후 명령을 거부한다. WebView2는 GPU·유틸리티 프로세스 종료를 자동 복구할 수 있으며, 메인 렌더러 종료와 브라우저 프로세스 종료에는 서로 다른 조치가 필요하다. [오류 처리 코드](packages/platforms/shared/Windows/WindowsWebViewSession.cs#L371) · [WebView2 프로세스 복구](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-related-events)

- [ ] 자동 복구되는 GPU·유틸리티 종료와 하위 프레임 장애는 진단으로 남기고 세션을 계속 사용할 수 있게 한다. 메인 렌더러의 응답 지연은 재시도 여부를 판단할 수 있게 표시한다.
- [ ] 메인 렌더러 종료에서는 새로고침 복구를 제공하고, 브라우저 프로세스 종료 또는 새로고침 복구 실패에서는 기존 컨트롤러를 해제한 뒤 새 컨트롤러를 연결한다. Testbed WebView 화면에서 복구 동작을 제공하고 기존 `PlatformViewCoordinator`로 종료·재생성 순서를 관리한다.
- [ ] 실패 시 대기 명령을 한 번만 끝내고, 이전 컨트롤러에서 늦게 도착한 콜백이 복구된 화면에 반영되지 않게 한다. 자동 복구 후 `State`·JS가 동작하는지, 재생성 후 탐색·입력·포커스가 돌아오는지 두 runner에서 확인한다. 프로세스 유형별 분기는 제어된 입력으로 검증하고 실제 런타임 복구 결과도 기록한다.

## WV-03 Android 탐색 콜백

`OnReceivedError`는 메인 프레임 여부만 확인한 뒤 현재 `_loading`을 끄고 `Failed`를 보낸다. `OnPageFinished`는 `_expectedUrl`과 일치하면 이미 종료된 탐색에도 `Completed`를 보낼 수 있다. 이전 요청의 늦은 실패나 같은 URL 재탐색에서 상태 귀속이 잘못될 가능성이 있다. [Android 세션](packages/platforms/maui/Doroti.Host.Maui/AndroidWebViewSession.cs#L595) · [Android WebViewClient 계약](https://developer.android.com/reference/android/webkit/WebViewClient)

- [ ] 명령 요청, 메인 프레임 시작, 리다이렉트, 표시 가능 시점, 종료를 한 흐름으로 관리한다. 요청 세대와 관측한 콜백 상태를 사용하고, 같은 URL의 연속 요청에서는 URL 비교 외에 콜백 순서와 요청 시작 여부를 확인한다.
- [ ] 실패·중단·완료를 한 번만 반영한다. 이전 요청의 늦은 완료·오류와 하위 리소스 오류가 현재 탐색의 결과를 바꾸지 않게 한다. TLS 오류 시 인증서 거부를 유지하며 브리지 설치는 유효한 문서의 완료에 연동한다.
- [ ] 제어된 페이지로 A→B 연속 탐색, 같은 URL 재로딩, 리다이렉트, 네트워크 실패 후 늦은 완료, 중단 후 즉시 재탐색을 확인한다. Testbed의 Vulkan 경로에서 provider 버전과 ABI를 기록하고, URL·`IsLoading`·종료 이벤트·이전 문서 JS 무효화 결과를 확인한다. [Android Testbed manifest](samples/DorotiTestbedApp/android/application-manifest.json) · [Android 합성 호스트](packages/platforms/maui/Doroti.Host.Maui/AndroidPlatformViewHost.cs#L1429)

## WV-04 Web iframe 상태와 툴바

iframe의 `load`는 페이지 표시가 차단된 경우에도 도착할 수 있다. 현재 `#loaded`는 `Committed`와 `Completed`를 발행하고, Testbed는 초기 HTML에서 읽은 `Features`를 이후에도 사용한다. 교차 출처 이동 후에도 JS 또는 새로고침 버튼이 활성화될 수 있다. [iframe 어댑터](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts#L64) · [Testbed 툴바](samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs#L370) · [iframe 로딩 동작](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe#error_and_load_event_behavior)

- [ ] iframe 이벤트 수신, 확인된 문서 준비, 결과 확인 불가를 앱에 전달할 수 있게 한다. `NavigationStateKnown` 등 기존 상태 필드를 활용하고, 교차 출처의 표시 여부와 최종 URL은 관측 가능한 범위에서만 보고한다. 공통 DTO를 확장할 경우 기존 생성자·열거값과 직렬화 호환성을 확인한다.
- [ ] 현재 문서의 동일 출처 여부와 로딩 상태에 따라 JS·새로고침 가능 여부를 갱신한다. Testbed는 최신 상태를 사용하고, 앞선 문서의 늦은 상태 응답이 버튼이나 주소를 되돌리지 않게 한다. 동일 출처 HTML로 돌아오면 지원 동작이 다시 활성화되어야 한다.
- [ ] 로컬 HTML, 동일 출처 페이지, 표시를 허용한 교차 출처 페이지, iframe 포함이 차단된 페이지, 로컬 복귀를 기존 브라우저 검증 흐름에서 확인한다. 상태 문구와 버튼, 입력 포커스, 숨겼다 표시할 때 문서가 유지되는지를 확인한다. [브라우저 기능 검증](packages/platforms/web/tests/browser-features.mjs)

## WV-09 Apple 탐색 콜백과 문서 세대

macOS AppKit·iOS·Mac Catalyst는 `AppleWebViewSession`을 공유한다. WebKit은 일부 뒤로·앞으로 캐시 탐색에서 `DidCommit`이나 커밋 전 실패 콜백에 `nil`을 넘길 수 있다. 현재 `Notify`는 `navigation.Handle`을 바로 읽는다. 또한 탐색을 시작하면서 문서 세대를 올리고, 브리지는 커밋에서만 새 세대를 받는다. 커밋 전 실패로 기존 페이지가 남으면 그 페이지의 메시지가 이전 세대로 거절될 수 있다. [Apple 탐색 상태](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L255) · [브리지의 문서 세대 검사](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L372) · [WebKit 콜백 구현](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/Cocoa/NavigationState.mm#L882-L926)

- [ ] `WKNavigation`이 없는 콜백을 받아도 핸들을 역참조하지 않도록 한다. 현재 탐색과의 관계를 확인할 수 있는 경우에만 진행·종료 상태를 반영하고, 늦거나 귀속이 불명확한 콜백이 다른 요청의 성공으로 처리되는 경로를 막는다.
- [ ] 요청을 식별하는 `NavigationId`와 실제 활성 문서의 `DocumentGeneration`을 각각 추적한다. 새 문서 커밋과 캐시에서 돌아온 문서의 재활성화에서 세대와 브리지를 갱신한다. 커밋 전 실패·중단으로 기존 문서가 남으면 기존 세대로 통신을 이어간다.
- [ ] `WKWebView`의 공개 속성 관찰로 앵커 이동과 `pushState` 이후 주소·뒤로·앞으로 상태를 갱신한다. 동일 문서 이동에서는 문서 세대를 유지하고, 세션을 닫을 때 관찰을 해제한다. [WKWebView 속성 관찰 계약](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/API/Cocoa/WKWebView.h#L161-L219)
- [ ] 콜백에 탐색 객체가 없는 경우와 연속 탐색 중 늦은 콜백을 확인한다. Testbed에서 앵커 이동, `pushState`, 캐시를 통한 뒤로·앞으로, 커밋 전 실패·중단 후 기존 페이지의 JS와 메시지를 검증한다.

## WV-10 Apple 프로필 삭제와 프로세스 복구

`ClearData`는 프로필을 대상으로 하지만 현재 JS 평가와 같은 대기 목록을 사용한다. 탐색 시 호출은 `NavigationChanged`로 끝날 수 있고, 이미 요청한 삭제의 완료 콜백은 그 뒤에 도착할 수 있다. 또 콘텐츠 프로세스가 종료되면 `_failed` 검사에서 `Reload`도 거절한다. [탐색 시 대기 종료](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L278) · [프로필 삭제](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L662) · [프로세스 종료](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L83) · [WebKit 삭제 완료 계약](https://github.com/WebKit/WebKit/blob/main/Source/WebKit/UIProcess/API/Cocoa/WKWebsiteDataStore.h#L63-L74)

- [ ] 프로필 삭제 요청을 문서별 JS 대기에서 분리한다. 탐색과 중첩돼도 WebKit의 완료 콜백으로 삭제 결과를 한 번만 반영한다. 호출자 취소는 결과를 기다리는 동작에 적용하고, 이미 진행 중인 프로필 삭제의 실제 완료는 콜백까지 추적한다.
- [ ] 콘텐츠 프로세스 종료 시 이전 문서의 대기와 브리지 상태를 정리한다. WKWebView의 복구용 새로고침을 제공하고, 새로고침으로 복구할 수 없는 경우에는 컨트롤러를 재생성한다. Testbed의 재시도 동작은 WV-02와 같은 화면 흐름을 사용한다.
- [ ] 검증용 프로필의 삭제 중 탐색·취소·해제를 확인한다. 진행 중인 프로필 삭제는 실제 완료 신호와 대조한다. 콘텐츠 프로세스 종료 후 대기 요청이 한 번 종료되고, 복구 후 탐색과 JS·브리지가 동작하며 이전 콜백이 새 문서에 반영되지 않는지 확인한다.

## WV-06 컨트롤러 문서 준비 대기

`Ready`는 플랫폼 뷰 핸들이 생성되면 완료된다. Windows는 첫 HTML 로드를 뷰가 표시될 때 시작한다. 현재 앱은 `ExecuteAsync`와 `Changed` 이벤트, `State` 조회를 조합해 어느 문서에 JS를 실행할지 판단한다. [WebViewController](Doroti/src/Doroti.Framework.Services/WebViewController.cs#L13) · [Windows App SDK 초기 로드](packages/platforms/windowsappsdk/Doroti.Host.WindowsAppSdk/WindowsWebViewComposition.cs#L933) · [Windows MAUI 초기 로드](packages/platforms/maui/Doroti.Host.Maui/WindowsMauiPlatformViewFactory.cs#L224)

- [ ] `NavigateAndWaitAsync()`와 `WaitForDocumentAsync()`를 추가한다. 탐색 완료 후 `NavigationId`와 `DocumentGeneration`이 담긴 문서 정보를 반환한다. 현재 문서가 이미 준비됐다면 상태를 즉시 반환하고, 교차 출처 iframe의 상태를 확인할 수 없으면 WV-04의 상태 계약을 적용한다.
- [ ] 탐색을 요청할 때부터 결과를 추적해 빠른 완료 이벤트도 놓치지 않게 한다. 탐색 실패, 대체 탐색, 취소, 시간 초과, 컨트롤러 해제 시 대기를 종료한다. 새로 준비된 다른 문서를 이전 탐색의 결과로 반환하는 경로를 막는다.
- [ ] `EvaluateJavaScriptAsync()`에서 대상 문서의 세대를 받도록 한다. Testbed에서 초기 HTML과 URL을 연 직후 제목 읽기, A→B 연속 탐색, 앵커 이동, 실패·취소·해제를 확인한다. JS가 목표 문서에 적용되고 완료된 대기가 남지 않는지를 함께 확인한다. [명령의 문서 세대](Doroti/src/Doroti.Ui/WebViewContracts.cs#L70) · [Testbed 제목 읽기](samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs#L439)

## WV-07 JS 실행 결과와 오류

현재 Web은 `Promise`의 결과를 기다리고 Windows·Android·Apple·Qt의 평가 코드는 `Promise` 반환을 거부한다. 문서가 로딩 중일 때도 Web은 `Unsupported`를, Windows와 Android는 `NotReady`를 반환한다. `WebViewFeatures.JavaScript`는 이 차이를 표현하지 못한다. [Web JS 평가](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts#L134) · [Windows JS 평가](packages/platforms/shared/Windows/WindowsWebViewSession.cs#L541) · [Android JS 평가](packages/platforms/maui/Doroti.Host.Maui/AndroidWebViewSession.cs#L432) · [Apple JS 평가](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L588) · [Qt JS 평가](packages/platforms/qt/native/src/doroti_webview_qt.cpp#L212)

- [ ] `EvaluateJavaScriptAsync()`의 결과에서 JSON 값과 `undefined`를 구분한다. `EvaluateJavaScriptAsync<T>()`에서 형식을 지정해 읽을 수 있게 하고, AOT 경로에서는 호출자가 제공하는 `JsonTypeInfo<T>`로 역직렬화한다. 명시적인 JSON `null`을 보존한다. [현재 결과 형식](Doroti/src/Doroti.Ui/WebViewContracts.cs#L101)
- [ ] 즉시 반환값 평가와 Promise 결과 대기의 지원 범위를 기능 조회로 제공한다. 준비 대기, 미지원, JS 예외, 직렬화 실패, 시간 초과, 문서 교체, 호출자 취소가 호출 코드에서 구분되게 한다. 호출자 대기와 엔진 실행의 종료 시점이 다를 수 있으므로 실제 실행이 끝날 때까지 요청 한도를 관리한다.
- [ ] Apple의 Promise 결과 대기는 WebKit 공개 `callAsyncJavaScript`에 연결한다. 현재 `AwaitResult`는 호출자 대기가 취소되거나 시간 초과되면 요청을 대기 목록에서 제거한다. 호출 완료와 네이티브 실행 종료를 추적해, 지연된 콜백이 결과를 덮거나 엔진의 대기 한도가 조기에 풀리지 않도록 한다. [Apple 대기 정리](packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs#L680) · [WebKit 비동기 JS API](https://developer.apple.com/documentation/webkit/wkwebview/callasyncjavascript%28_%3Aarguments%3Ain%3Ain%3Acompletionhandler%3A%29)
- [ ] 같은 스크립트로 원시값, 배열·객체, `null`, `undefined`, 예외, 직렬화할 수 없는 값, Promise 성공·거부를 검증한다. 결과 대기 중 탐색·취소·해제를 각각 확인하고, 늦은 응답이 최신 문서의 상태를 바꾸지 않는지 검사한다.

## WV-08 앱 페이지와 양방향 호출

현재 페이지는 `postMessage`로 앱에 이벤트를 보낼 수 있다. Windows에서는 `Completed` 발행과 브리지 설치 완료 사이에 간격이 생길 수 있다. Web의 iframe도 초기화 메시지를 보내며 페이지 쪽 응답이 준비되었는지를 별도 상태로 전달할 필요가 있다. [공개 명령·이벤트](Doroti/src/Doroti.Ui/WebViewContracts.cs#L34) · [Windows 브리지 설치](packages/platforms/shared/Windows/WindowsWebViewSession.cs#L241) · [Web 브리지 초기화](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.webview.ts#L75)

- [ ] 앱이 관리하는 페이지에서 브리지 초기화 응답을 받은 뒤 문서별 `BridgeReady`를 전달한다. 문서 교체와 프로세스 종료·해제 시 상태를 갱신한다. Apple은 WV-09의 활성 문서 세대를 사용하고, 커밋 전 실패로 같은 페이지가 남으면 기존 브리지 상태를 유지한다. 기존 `MessageOrigins`와 메인 프레임 정책을 사용하고, 호스트가 확인한 출처, 문서 세대, 요청 ID로 응답을 대조한다.
- [ ] `CallPageAsync()`로 페이지에서 등록한 함수를 호출하고 JSON 인자와 결과를 주고받는다. 비동기 결과, 오류, 시간 초과, 호출자 취소, 문서 교체를 처리하고, 대체되거나 해제된 문서에서 온 늦은 응답을 폐기한다.
- [ ] Testbed의 제목 읽기에 **C#에서 설정 전달 → 페이지에서 비동기 응답 → 대기 중 탐색 시 이전 호출 종료** 시나리오를 추가한다. 네이티브에서는 manifest에 등록된 앱 콘텐츠를, Web에서는 동일 출처에 배포한 페이지를 사용한다. 정상 응답, 페이지 오류, 브리지 준비 전 호출, 허용 출처 밖의 메시지와 이전 문서 응답을 확인한다. [앱 콘텐츠 열기](Doroti/src/Doroti.Framework.Services/WebViewController.cs#L107) · [Qt 메시지 지원 범위](packages/platforms/qt/Doroti.Host.Qt/QtWebViewSession.cs#L143)

페이지의 첫 스크립트부터 테마나 초기 설정이 필요하면 **문서 시작 스크립트 등록**을 후속으로 추가한다. 등록 완료 후 탐색을 시작하고, 적용할 출처와 메인 프레임, 호스트별 지원 여부, 해제 시점을 명시한다. 검증에서는 페이지 첫 스크립트보다 먼저 실행되고 등록을 해제한 뒤 다음 문서에는 적용되지 않는지 확인한다. [WebView2 문서 시작 API](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.addscripttoexecuteondocumentcreatedasync) · [AndroidX 문서 시작 API](https://developer.android.com/reference/androidx/webkit/WebViewCompat)

## WV-05 Web 혼합 합성 성능

Web 혼합 장면은 캐시를 재사용할 수 없는 일반 래스터 조각을 `SKBitmap`으로 그리고 RGBA 배열로 변환해 DOM 캔버스로 전달한다. 외부 텍스처가 들어간 조각에는 기존 `ImageBitmap` 경로가 있다. 비용을 확인한 뒤, GPU로 렌더링하는 일반 조각에도 이 경로를 적용할 수 있는지 비교한다. [캐시와 래스터 전송](packages/platforms/web/Doroti.Host.Web/BrowserPlatformViewHost.cs#L441) · [텍스처 조각 캡처](packages/platforms/web/Doroti.Host.Web/DorotiWebWorkerSurface.Textures.cs#L15) · [DOM 합성](packages/platforms/web/Doroti.Host.Web/Web/doroti.web.composition.ts#L74)

- [ ] WebView 0·1·4개에서 유휴, 스크롤, 창 크기 변경, 패널 이동의 기준선을 남긴다. 변경 전후에 브라우저·렌더러·실행 모드·화면 배율·입력·장면을 맞추고, 캐시 재사용과 새로 그리는 조각을 확인한다.
- [ ] CPU 조각 그리기·RGBA 변환, 프레임당 전송 바이트, DOM 반영 시간과 프레임 간격 p95를 계측한다. `ImageBitmap` 후보에서는 GPU 조각 캡처 비용과 자원 해제까지 포함한다. Android 비교 시 Testbed Vulkan에서 HardwareBuffer 공유와 readback 중 실제 경로를 기록한다. [Android 전송 선택](packages/platforms/maui/Doroti.Host.Maui/AndroidPlatformViewHost.cs#L1443)
- [ ] 동일한 투명도·클립·레이어 순서·입력 동작을 확인하고, 측정 편차를 넘는 이득이 있는 경로를 적용한다. 기존 래스터 캐시, 프레임 자원 한도 및 대체 경로도 회귀 검증한다. 측정 환경과 전후 지표를 남겨 채택 판단을 재현할 수 있게 한다.

## 공통 검증과 인계

- 콜백과 상태 전이, 자원 소유권을 코드에서 먼저 분석하고 수정안을 적용한 뒤 실행으로 확인한다. 관련 변경을 묶어 해당 플랫폼을 검증하고, 공통 계약이 바뀌면 Apple·Qt 소비 경로도 빌드와 기본 동작을 확인한다.
- Apple 검증은 macOS AppKit, Mac Catalyst, iOS Simulator, iPhone에서 각각 실행한 범위를 기록한다. iOS·Catalyst의 WebView는 UIKit Graphite Metal 경로에서 확인한다. 2026-10-05의 iPhone HTML·JS·메시지 결과는 당시 실행 기록이다. 이번 계획의 캐시 탐색, 삭제 중 탐색, Promise 결과, 프로세스 복구는 변경한 빌드에서 검증한다. [UIKit 호스트 연결](packages/platforms/maui/Doroti.Host.Maui/DorotiMauiSurface.cs#L233) · [이전 iPhone 검증](history/26/10/05/work3-summary.md#L45)
- 테스트 실행은 20분 외부 타임아웃을 적용하고 대부분의 반복 검증은 30회 이내로 한다. 플랫폼별 실행은 Testbed 안내와 배포 도구를 사용한다. [저장소 지침](.github/copilot-instructions.md) · [타임아웃 도구](Doroti/eng/run-with-timeout.py) · [배포 도구](helpers/deploy-helper/README.md)
- 각 항목의 완료는 체크박스와 함께 검증한 커밋·빌드, 엔진 또는 provider 버전, 입력 절차, 관측 결과를 기록한다. 성능에는 측정 환경과 기준선을 남기고, 실행이 남은 항목에는 대상과 이유를 명시한다.
