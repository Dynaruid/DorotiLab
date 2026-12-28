> 이전 구현 기획 보관본 (2026-12-12). 현재 제안은 [Lapidary 요약](../14/lapidary-gem.md), 시제품 기록은 [thin-ice.md](thin-ice.md)에 있다.

# 얼음 오버레이 데모 앱 작업 기획

작성일 **2026-12-12 KST** · 저장소 기준 **`93a2cc96`** · 상태 **기획 확정 — 구현 전** (§7 결정 2026-12-12)

**동작하는 일반 앱 페이지 위에 얼음판을 덮고, 그 아래 화면이 실시간으로 굴절되어 보이는 독립 샘플 `samples/DorotiIceApp`을 WGSL `GpuBackdropEffect`로 만드는 구성을 권한다.** 페이지는 얼음 아래에서 그대로 스크롤되고 버튼도 눌린다. 손이 닿은 자리는 녹아서 맑아졌다가 다시 얼고, 길게 누르면 금이 간다. 저장소에는 아직 `DorotiGpuEffect`를 선언한 샘플이 없으므로 이 앱이 WGSL 효과 경로의 첫 소비자가 된다.

## 1. 검토 결과

### 참고한 Urivf 샘플에서 가져올 것

[Shallow water](../../../../../UrivfLab/sample/urivf-shallow-water-app/README.ko.md)는 화면 전체가 하나의 장면이다. 가져올 가치가 있는 구성은 네 가지다.

| Shallow water의 구성 | 얼음 데모에서의 대응 |
| --- | --- |
| `.wgsl` + `.effect.json`을 빌드 입력으로 두고 백엔드별 variant를 생성 | Doroti도 같은 형식을 쓴다. `DorotiGpuEffect` 항목으로 선언하면 App SDK가 `CoreCompile` 전에 variant와 C# 파라미터 직렬화 코드를 만든다. [빌드 타깃](../../../../Doroti/src/Doroti.App.Sdk/Sdk/Doroti.GpuEffects.targets) · [컴파일러 안내](../../../../tools/Doroti.Wgsl/README.md) |
| CPU에서 33×33 수면 격자를 계산해 uniform 배열로 셰이더에 전달 | 녹은 정도를 담는 저해상도 격자를 같은 방식으로 전달한다. 입력 텍스처가 하나뿐인 Doroti ABI에서도 가능한 방법이다. |
| Water / Rendering / Actions 세 묶음의 설정과 Low·Medium·High 프리셋 | Ice / Rendering / Actions로 그대로 옮긴다. 모바일 첫 실행은 Low로 시작한다. |
| 동작 줄이기 설정에서 정지 상태로 시작, 키보드로 모든 조작 가능 | 같은 기준을 적용한다. |

장면 구성은 다르게 가져간다. 물 샘플은 UI가 장면 안에 놓이지만, 얼음 데모는 **평범한 Material 페이지가 먼저 있고 그 위에 효과가 덮인다.** 스크롤하면 얼음은 제자리에 있고 아래 내용만 움직이므로, 굴절되는 대상이 정지 이미지가 아니라 살아 있는 위젯이라는 점이 바로 보인다. 렌더러를 직접 소유한 UI 프레임워크라는 Doroti의 특징을 보여 주기에는 이 구성이 물 장면을 다시 만드는 것보다 낫다.

### Doroti에서 쓸 수 있는 경로

| 경로 | 확인한 것 | 이 데모에서의 판단 |
| --- | --- | --- |
| **A. WGSL `GpuBackdropEffect`** | 위젯·컨트롤러·레이어가 있고 Vulkan, Apple Metal, Web(WebGPU·WebGL2) 실행기가 호스트에 연결돼 있다. 09-26~27 기록에서 WindowsAppSdk와 MAUI Windows의 backdrop 표시·리사이즈·토글이 통과했고 다른 플랫폼은 `notVerified`였다. 관련 코드는 11-16까지 변경됐다. [위젯](../../../../Doroti/src/Doroti.Framework.Widgets/GpuEffect.cs) · [컨트롤러](../../../../Doroti/src/Doroti.Framework.Widgets/GpuEffectController.cs) · [09-26 기록](../../../../history/26/09/26/wgsl-gpu-effects-summary.md) | **권장.** 보여 주려는 기능 자체다. 스크롤·애니메이션 중 동작과 성능이 당시 미검증·미측정으로 남았는데 이 앱이 그 장면을 제공한다. |
| B. SkSL `BackdropFilter` + `ImageFilter(FragmentShader)` | Ganesh·Graphite 모든 백엔드가 지원 목록에 있고 `setImageSampler`로 마스크 이미지를 추가로 넘길 수 있다. [셰이더 필터 계약](../../../../Doroti/src/Doroti.Ui/PaintingTypes.cs) · [지원 백엔드](../../../../Doroti/src/Doroti.Skia.RuntimeEffects/DorotiSkiaRuntimeEffects.cs) | 1차 범위에서 제외. 지원 폭은 넓지만 WGSL 경로를 보여 주지 못하고 셰이더를 두 벌 유지하게 된다. §6의 선택 항목으로 둔다. |
| C. Testbed에 페이지로 추가 | Testbed는 09-27에 효과 fixture를 제거했고 현재 `DorotiGpuEffect`를 선언하지 않는다. [README](../../../../README.ko.md) | 제외. Testbed 빌드에 Rust 컴파일러 의존이 생긴다. 독립 샘플로 만든다. |

### 설계를 제약하는 사실

- **입력 텍스처는 하나다.** 엔진 바인딩은 입력 텍스처(0/0), 샘플러(0/1), 32바이트 프레임 uniform(0/2)이고 사용자 uniform은 1/0 하나다. 노멀맵이나 마스크 텍스처를 추가로 넘길 수 없으므로 얼음의 굴곡은 셰이더에서 절차적으로 만들고, 녹음·균열 상태는 uniform으로 보낸다. uniform에는 `f32`·`i32`·`u32` 스칼라·벡터·행렬·배열을 쓸 수 있다.
- **미지원 호스트는 조용히 대체되지 않는다.** 앱이 직접 지원 여부를 읽어 분기해야 한다. Testbed 설정 화면이 쓰는 `view.GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene)?.Features`에서 `Wgsl`과 `Reason`을 얻을 수 있다. 렌더러는 이 값을 그리는 시점에 채우므로 **첫 프레임 전에는 지원 호스트에서도 `Wgsl=false`로 읽힌다.** 앱은 첫 프레임이 끝난 뒤 다시 읽어 얼음을 켠다. [사용 예](../../../../samples/DorotiTestbedApp/src/MaterialSample/SettingsPage.cs) · [값을 채우는 위치](../../../../Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs)
- **해상도 배율은 API에 없다.** `GpuEffect`는 프로그램·파라미터·`enabled`·컨트롤러만 받는다. 물 샘플의 25~100% 해상도 설정은 프레임워크를 고치지 않으면 옮길 수 없다.
- **파라미터만 바뀌어도 입력을 다시 캡처한다.** 09-26 기록에 parameter-only 입력 재사용이 미완료로 남아 있다. 녹는 동안에는 매 프레임 배경 캡처와 효과 패스가 함께 실행된다고 보고 비용을 잰다.
- **컴파일러는 저장소 안에서만 쓴다.** 앱 빌드는 `tools/Doroti.Wgsl/target/debug/doroti-wgsl.exe`를 찾고 Cargo를 대신 실행하지 않는다. 이 PC에는 빌드된 실행 파일이 있다. NuGet·RID 배포는 아직 없으므로 샘플 README에 준비 절차를 적는다.
- **Windows App SDK의 기본 경로는 WGSL을 쓸 수 있다.** 기본 presenter가 Vulkan이고 Graphite는 `DOROTI_WINDOWS_GRAPHITE=0`일 때만 꺼진다. D3D12 presenter는 별도 진단 산출물이며 WGSL 실행기가 없다.

## 2. 앱 구성

### 화면

```
┌───────────────────────────────┬──────────────┐
│  페이지 (Material, 스크롤)       │  설정 패널     │
│   제목 · 카드 · 목록 · 스위치     │   Ice         │
│   진행 표시 · 움직이는 요소       │   Rendering   │
│  ───────────────────────────  │   Actions     │
│  얼음 오버레이 (뷰포트에 고정)    │   상태 줄      │
└───────────────────────────────┴──────────────┘
   좁은 화면: 설정 패널이 아래로 내려가고 스크롤된다
```

- **페이지**는 굴절이 잘 드러나는 내용으로 채운다. 큰 제목, 본문 문단, 색이 뚜렷한 카드 격자, 긴 목록, 스위치와 버튼, 계속 움직이는 진행 표시 하나를 둔다. 이미지 자산 없이 벡터와 그라디언트만 써서 라이선스 고지를 폰트 하나로 줄인다.
- **얼음**은 페이지 영역만 덮는다. 설정 패널은 얼음 밖에 두어 서리가 짙어도 조작할 수 있게 한다.
- **상태 줄**에는 활성 렌더러 이름과 WGSL 지원 여부를 표시한다. 미지원이면 얼음 없이 페이지만 보여 주고 `Reason`을 그대로 적는다.

### 위젯 구조

```
MaterialApp
└─ IceScreen                     넓이에 따라 Row / Column
   ├─ Stack
   │  ├─ DemoPage                일반 위젯. 얼음을 모른다
   │  └─ IceOverlay
   │     ├─ Listener             포인터를 관찰만 한다 (제스처 경쟁에 참여하지 않음)
   │     └─ GpuBackdropEffect    effect: Ice, controller: IceController
   └─ SettingsPanel
```

`Listener`는 원시 포인터 이벤트만 읽으므로 아래 페이지의 스크롤과 탭이 그대로 동작한다. 드래그하면 페이지가 스크롤되면서 손이 지나간 자리의 얼음이 녹는다. `GpuEffect`는 레이아웃·히트 테스트·시맨틱스를 바꾸지 않는 계약이므로 페이지의 접근성 노드도 유지된다.

배경 캡처가 스크롤 레이어까지 잡지 못하면 `GpuEffect(child: DemoPage)`로 바꾼다. 페이지 전체를 덮는 얼음에서는 결과가 같고, 이 방식은 backdrop보다 먼저 검증됐다. 어느 쪽을 쓸지는 S0에서 정한다.

### 상호작용

| 조작 | 반응 |
| --- | --- |
| 누르기·드래그 | 닿은 자리에 열이 쌓여 얼음이 얇아진다. 굴절과 서리가 줄어 아래 글자가 또렷해지고, 녹은 가장자리에는 물막의 반사가 생긴다. 손을 떼면 가장자리부터 다시 언다. |
| 길게 누르기 | 그 지점에서 균열이 퍼진다. 최대 8개까지 유지하고 가장 오래된 것부터 사라진다. |
| 마우스 이동 | 광원이 포인터를 따라가 굴곡의 하이라이트가 움직인다. 터치 기기에서는 광원을 고정한다. |
| **Thickness** 슬라이더 | 0%는 얼음 없음, 100%는 두꺼운 얼음. 굴절 세기와 굴곡 깊이가 함께 바뀐다. |
| **Frost** 슬라이더 | 표면 서리의 양. 높을수록 아래 화면이 흐려지고 희게 보인다. |
| **Refreeze** 슬라이더 | 다시 어는 속도. 0이면 녹은 자국이 남는다. |
| **Melt all / Refreeze all / Clear cracks** | 얼음 상태를 한 번에 바꾼다. 페이지 상태는 건드리지 않는다. |
| **Ice off / on** | `enabled=false`로 효과 패스 없이 페이지만 그린다. |

모든 조작은 Tab과 Enter·방향키로도 할 수 있게 한다. 균열은 패널의 **Crack center** 버튼으로도 만들 수 있어야 한다. 동작 줄이기 설정에서는 다시 어는 과정을 단계 없이 끝낸다.

### 프레임 정책

얼음은 가만히 있으면 변하지 않는다. `GpuEffectController`의 ticker는 **녹거나 어는 중, 균열이 퍼지는 중, 광원이 움직이는 중에만** 돌리고 변화가 끝나면 멈춘다. 정지 상태에서 프레임 요청이 0이 되는 것을 이 데모의 확인 항목으로 삼는다. 물 샘플은 파도가 계속 움직이지만 얼음은 정지가 기본이므로, 효과가 켜져 있어도 쉬는 동안 GPU를 쓰지 않는다는 점을 보여 줄 수 있다.

## 3. 셰이더와 상태

### 한 패스 안의 계산

1. **두께장** `h(p)` = 완만한 굴곡(저주파 노이즈) + 결정 무늬(고주파) + 균열 홈 − 녹은 양.
2. **법선**은 `h`의 기울기에서 얻는다. 먼저 `dpdx`·`dpdy`로 구하고, 계단이 보이면 중앙 차분으로 바꾼다.
3. **굴절**은 법선 방향으로 UV를 밀어 배경을 다시 샘플링한다. 밀리는 거리는 두께에 비례한다. High에서는 R·G·B를 조금씩 다르게 밀어 가장자리에 색 번짐을 넣는다.
4. **서리**는 주변 여러 점을 평균해 흐리게 만들고 푸른 흰색을 섞는다. 샘플 수는 프리셋이 정한다.
5. **빛**은 광원 위치에 대한 반사 하이라이트, 균열 모서리의 밝은 선, 녹은 자리 가장자리의 물막 반사다.
6. 출력 알파는 입력 알파를 유지하고 색은 premultiplied로 내보낸다. UV는 텍셀 반 칸 안쪽으로 clamp한다.

균열은 선분 목록을 픽셀마다 순회하지 않는다. 충격점마다 반경이 자라는 원을 두고 그 안에서만 Voronoi 셀 경계를 드러내는 방식으로 그리면, 픽셀당 비용이 충격점 수에만 비례한다.

### 사용자 uniform (초안)

```wgsl
struct Ice {
    view:    vec4f,                // 논리 크기 xy, 두께 0..1, 서리 0..1
    light:   vec4f,                // 광원 xy(논리 px), 세기, 색 번짐
    quality: vec4f,                // 서리 샘플 수, 균열 한도, 하이라이트 on/off, 예약
    grid:    vec4f,                // 녹음 격자 원점 xy, 칸 간격 xy
    impacts: array<vec4f, 8>,      // 충격점 xy, 현재 반경, 시드
    melt:    array<vec4f, 240>,    // 40×24 격자, vec4 하나에 4칸
}
```

약 4KB로 WebGL2가 보장하는 uniform 블록 최소 크기 16KB 안에 든다. 물 샘플처럼 `u32`에 8비트씩 묶으면 1KB까지 줄지만, WebGL2에서 비트 연산과 std140 매핑을 따로 확인해야 하므로 `vec4f`로 시작한다. 시간은 엔진 프레임 uniform에서 읽는다.

### CPU 쪽 상태

`IceField`가 40×24 녹음 격자와 충격점 8개를 갖는다. tick마다 포인터 위치에 열을 더하고, 이웃 칸으로 조금 퍼뜨리고, Refreeze 속도만큼 식힌다. 모든 칸이 임계값 아래로 내려가고 균열 성장이 끝나면 컨트롤러를 멈춘다. 격자 계산은 960칸이라 UI 스레드에서 해도 부담이 없다. 파라미터 스냅샷은 갱신마다 4KB 배열을 새로 만들므로 녹는 동안의 할당량을 S6에서 함께 잰다.

### 품질 프리셋

| 프리셋 | 서리 샘플 | 색 번짐 | 균열 한도 | 하이라이트 | 첫 실행 기본 |
| --- | --- | --- | --- | --- | --- |
| Low | 1 | 끔 | 2 | 단순 | Android · iOS |
| Medium | 5 | 끔 | 4 | 전체 | — |
| High | 9 | 켬 | 8 | 전체 | Windows · Web · Linux · macOS |

분기는 uniform 값으로 한다. `.wgsl` 파일 이름이 효과 식별자라서 같은 소스에 정의 파일을 여러 개 붙일 수 없다. 샘플 수는 S6 측정 뒤 조정한다.

## 4. 프로젝트 구성

```
samples/DorotiIceApp/
  DorotiIceApp.csproj         App SDK import, DorotiGpuEffect 항목
  Program.cs
  doroti-workspace.json
  README.md · README.ko.md
  assets/shaders/ice.wgsl
  assets/shaders/ice.effect.json
  assets/fonts/               Roboto + 라이선스
  src/App.cs                  MaterialApp
  src/IceScreen.cs            반응형 배치, 지원 여부 분기
  src/Page/DemoPage.cs        얼음 아래 페이지
  src/Ice/IceField.cs         녹음 격자 · 충격점
  src/Ice/IceController.cs    ticker 수명, 파라미터 스냅샷
  src/Ice/IceOverlay.cs       Listener + GpuBackdropEffect
  src/Ice/IceQuality.cs       프리셋
  src/Settings/SettingsPanel.cs
  windowsappsdk/ · web/ · android/      1차 runner
```

골격은 `doroti-app` 템플릿으로 만든 뒤 [DorotiCarouselApp](../../../../samples/DorotiCarouselApp/DorotiCarouselApp.csproj)처럼 저장소 프로젝트 참조로 바꾼다. 효과 선언은 한 줄이다.

```xml
<DorotiGpuEffect Include="assets/shaders/ice.wgsl" Definition="assets/shaders/ice.effect.json" />
```

`ice.effect.json`의 `requiredBackends`에는 `vulkan-fragment`, `webgpu-fragment`, `webgl2-fragment`, `metal-fragment`를 모두 넣는다. runner가 없는 플랫폼의 variant도 번역 오류를 빌드에서 먼저 잡기 위해서다.

## 5. 단계와 완료 조건

S0의 결과에 따라 S1 이후의 구조가 바뀔 수 있으므로 S0을 먼저 끝낸다. S2와 S3은 Windows에서만 진행하고, 화면이 완성된 뒤 S5에서 다른 플랫폼으로 넓힌다.

| 단계 | 할 일 | 완료 조건 |
| --- | --- | --- |
| **S0 · 사전 확인** | 임시 앱에서 UV를 조금 미는 최소 backdrop 효과를 스크롤 목록 위에 올린다. Windows App SDK에서 아래 여섯 가지를 확인한다. ① 스크롤되는 목록이 캡처되는가 ② `Listener` 아래로 스크롤·탭이 전달되는가 ③ 포인터 이동마다 파라미터를 갱신해도 끊기지 않는가 ④ 컨트롤러를 멈추면 프레임 요청이 0인가 ⑤ 첫 프레임 뒤에 `Features.Wgsl`이 참으로 바뀌고 앱이 그 시점을 잡을 수 있는가 ⑥ `array<vec4f, N>` 직렬화 코드의 모양과 UV 방향. | 여섯 항목 각각에 관찰 결과가 있다. backdrop과 child 중 쓸 방식이 정해졌다. 막히는 항목은 프레임워크 수정 범위와 함께 기록했다. |
| **S1 · 앱 골격** | 샘플 프로젝트와 Windows runner, 페이지, 반응형 배치, 설정 패널 틀, 상태 줄을 만든다. 얼음은 아직 통과 효과다. | Windows Release 빌드가 경고 없이 끝나고 창이 뜬다. 좁은 폭과 넓은 폭에서 배치가 바뀐다. WGSL을 끈 실행(`DOROTI_WINDOWS_GRAPHITE=0`)에서 얼음 없이 사유가 표시된다. |
| **S2 · 정적 얼음** | 굴곡·굴절·하이라이트·서리를 구현한다. Thickness·Frost 슬라이더, Ice off/on, 프리셋을 연결한다. | 스크롤하면 얼음은 고정되고 아래 내용만 움직인다. Thickness 0%에서 원본 페이지와 픽셀이 같다. 리사이즈와 DPI가 다른 모니터로 옮긴 뒤에도 굴곡 크기가 논리 픽셀 기준으로 유지된다. |
| **S3 · 상호작용** | `IceField`, 녹음과 재결빙, 균열, 포인터 광원, ticker 수명, 동작 줄이기를 구현한다. | 드래그한 자리가 맑아지고 손을 떼면 다시 언다. 변화가 끝난 뒤 2초 안에 프레임 요청이 멈춘다. 키보드만으로 모든 설정과 균열 생성을 할 수 있다. |
| **S4 · 마감** | 플랫폼별 기본 프리셋, 설정 저장, README 한·영, 화면 캡처를 넣는다. | 저장소를 처음 받은 사람이 README만 보고 컴파일러 준비부터 Windows 실행까지 할 수 있다. |
| **S5 · 플랫폼 확장** | Web runner를 추가해 WebGPU와 WebGL2를 각각 실행한다. 이어서 Android runner를 추가해 Galaxy S25에서 실행한다. Linux·macOS·iOS는 기기를 쓸 수 있을 때 진행한다. | 플랫폼마다 표시·스크롤·녹음·리사이즈(또는 회전)·백그라운드 복귀를 관찰하고 결과를 관찰/미검증으로 표에 남긴다. 실패한 칸은 증상과 원인을 적는다. |
| **S6 · 측정과 기록** | Windows와 Galaxy에서 정지, 스크롤, 녹는 중 세 장면의 표시 간격과 첫 사용 시 파이프라인 생성 시간, 녹는 동안의 관리 할당을 잰다. 결과를 `history/`에 남기고 루트 README의 WGSL 문장을 이 샘플을 가리키도록 고친다. | 장면별 수치와 측정 조건이 기록돼 있다. 프리셋 기본값을 수치에 맞게 조정했다. |

**성능 목표 (제안값, S6에서 확정).** Windows Release High에서 스크롤과 녹는 중의 표시 간격 p95가 주사율 한 프레임 이내. Galaxy S25 Low에서 같은 장면 p95 16.7ms 이내. 정지 상태 프레임 요청 0. 수치는 기존 계측 도구로 잰다. [Windows 계측](../../../../packages/platforms/windowsappsdk/Doroti.Host.WindowsAppSdk/WindowsFrameworkFrameTiming.cs) · [Android 계측](../../../../Doroti/eng/measure-android-scroll.py) · [Web 계측](../../../../packages/platforms/web/tests/measure-execution.mjs)

## 6. 위험과 선택 항목

| 위험 | 영향 | 대응 |
| --- | --- | --- |
| backdrop이 스크롤 레이어를 캡처하지 못함 | 얼음 아래가 비거나 일부만 보인다 | S0에서 확인. child 방식으로 전환한다. |
| 녹는 동안 매 프레임 입력 재캡처 | 모바일에서 프레임이 밀린다 | S6에서 비용을 재고, 필요하면 프레임워크의 입력 재사용을 별도 작업으로 올린다. |
| Web 제품 Worker 경로가 미검증 | Web에서 표시되지 않거나 컨텍스트 복구 뒤 깨진다 | S5에서 WebGPU와 WebGL2를 따로 기록한다. 실패해도 Windows 데모는 유지된다. |
| Metal은 첫 사용 때 소스를 컴파일 | Apple에서 첫 프레임이 늦다 | 시작 직후 효과를 한 번 그려 미리 컴파일한다. |
| 백엔드마다 UV·Y 방향이 다를 가능성 | 균열이나 녹은 자리가 뒤집혀 나온다 | S0에서 한쪽 모서리에만 표시가 있는 시험 패턴으로 확인한다. |
| 지원 여부를 첫 프레임 뒤에야 알 수 있음 | 시작할 때 얼음 없는 화면이 한 번 보인다 | 첫 프레임은 얼음 없이 그리고 지원이 확인되면 두께를 0에서 올리며 얼린다. 시작 연출로 쓴다. |
| 설정 저장 API | 저장소에서 범용 설정 저장 API를 찾지 못했다 | S4에서 다시 확인하고, 없으면 1차 범위에서 저장을 뺀다. |
| 컴파일러가 배포되지 않음 | 저장소 밖에서는 샘플을 빌드할 수 없다 | README에 명시한다. CI에는 컴파일러 빌드 단계가 생길 때 넣는다. |

**1차 범위 밖의 선택 항목**

- **SkSL 비교 모드.** 같은 얼음을 `BackdropFilter`로 구현해 WGSL을 쓸 수 없는 호스트에서도 보여 준다. 셰이더를 두 벌 유지해야 한다.
- **해상도 배율.** `GpuEffect`에 캡처 배율을 추가하는 프레임워크 작업이다. 모바일 성능이 목표에 못 미치면 우선순위를 올린다.
- **부분 얼음.** 카드 하나만 덮는 얼음 조각을 끌어 옮긴다. backdrop 방식일 때만 가능하다.
- **서리 성장 시뮬레이션.** compute·history 패스가 구현된 뒤에 검토한다.

## 7. 확정한 것

2026-12-12에 아래 네 항목을 제안대로 확정했다.

| 항목 | 결정 | 채택하지 않은 선택 |
| --- | --- | --- |
| 샘플 이름 | `DorotiIceApp`, 표시 이름 "Thin ice" | `DorotiFrostApp` |
| 균열 제스처 | 길게 누르기 + 패널의 **Crack center** 버튼 | 패널에서 망치 모드를 켠 뒤 탭 |
| 1차 플랫폼 | Windows → Web → Android 순서로 진행 | Windows만 먼저 공개 |
| SkSL 비교 모드 | 1차 범위에서 제외. §6의 선택 항목으로 남긴다 | S4 뒤에 추가 |

