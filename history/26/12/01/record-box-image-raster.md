# Record Box의 화면 크기별 이미지 래스터 처리

갤럭시에서 홈의 Record Box 미리보기와 상세 스크롤을 비교했다. 두 화면 모두 같은 15장 중 최대 9장의 앨범 표지를 겹쳐 그린다. 원본 JPEG의 폭은 800 또는 801px, 높이는 모두 800px다. 표지가 움직일 때마다 달라지는 값은 위치·기울기·명암이다. 디코딩할 크기는 레이아웃, 화면 배율과 최대 원근 확대율로 미리 정해진다. [미리보기와 원근 효과](../../../../samples/DorotiCarouselApp/src/Views/Components/CarouselArtwork.cs) · [디코딩 크기와 사전 로드](../../../../samples/DorotiCarouselApp/src/Views/Components/CarouselImages.cs)

## Flutter 소스에서 확인한 기법

| 단계 | Flutter가 하는 일 | Doroti에서의 판단 |
| --- | --- | --- |
| 디코딩 | `ResizeImage`는 요청한 크기를 캐시 키에 포함하고 원본 크기를 읽은 뒤 목표 크기를 코덱에 전달한다. Impeller는 압축 이미지에 코덱이 지원하는 축소 크기를 먼저 요청한다. | Carousel은 이미 논리 크기, DPR, 미리보기의 `FittedBox` 배율을 사용한다. 64px 단위 요청과 원본 상한을 유지한다. 표지가 기울 때마다 디코딩 크기를 바꾸면 이미지 캐시에 다른 항목이 생긴다. [ResizeImage](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/packages/flutter/lib/src/painting/image_provider.dart#L1384-L1488) · [Impeller 디코더](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/engine/src/flutter/lib/ui/painting/image_decoder_impeller.cc#L347-L461) |
| 축소 샘플링 | Flutter의 Skia 경로는 중간 필터 품질을 선형 필터와 선형 밉맵으로 매핑한다. | Doroti도 같은 샘플링을 요청한다. 이번에는 표지 화질과 샘플링 설정을 유지했다. [Flutter의 Skia 매핑](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/engine/src/flutter/display_list/skia/dl_sk_conversions.h#L64-L75) |
| 래스터 캐시 | Flutter의 Skia 래스터 캐시는 논리적 그리기 범위에 현재 변환을 적용하고 기기 픽셀로 올림해 표면을 만든다. | Doroti도 표면 할당에 물리 크기를 썼지만, 짧은 picture를 캐시에 넣을지 판단할 때 원본 픽셀과 논리 크기를 비교했다. 이 판정도 변환된 두 변의 물리 길이를 사용하게 했다. 예를 들어 300px 이미지를 100dp, DPR 3으로 그리면 화면에서 폭은 300px다. [Flutter 래스터 캐시](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/engine/src/flutter/flow/raster_cache.cc#L80-L116) |
| 그룹 색 필터 | Flutter의 `ColorFilterLayer`는 자식의 paint bounds를 구해 필터에 전달한다. 래스터 캐시가 활성화된 경로에서는 자식의 캐시 결과에 필터를 적용할 수도 있다. | Doroti는 표지에 쓰는 `srcATop` 틴트에서 자식이 그릴 수 있는 영역을 구하고 화면에 투영해 중간 표면을 줄인다. 이미지와 테두리는 한 그룹으로 합성하므로 겹침과 둥근 모서리의 색이 보존된다. [Flutter 색 필터 레이어](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/engine/src/flutter/flow/layers/color_filter_layer.cc#L39-L104) |

Flutter 원본 Carousel 예제는 홈 카드마다 PNG 한 장을 쓰고 상세에서 `AssetImage`로 표지 9장을 펼친다. 홈에만 정적 이미지를 배포하는 방법은 디코드와 합성 수를 함께 줄이지만, 다른 앱의 실시간 미리보기에는 적용되지 않는다. 이번 변경은 Doroti의 공용 Skia 렌더러에 적용했고 원래 Carousel 소스와 에셋으로 비교했다. [원본 홈](https://github.com/gskinnerTeam/flutter_custom_carousel/blob/daebf7f3603f821640f93d0ffea2db85ff2822e7/example/lib/views/home_view.dart#L73-L91) · [원본 상세](https://github.com/gskinnerTeam/flutter_custom_carousel/blob/daebf7f3603f821640f93d0ffea2db85ff2822e7/example/lib/views/record_box_view.dart#L27-L72)

## 엔진에서 적용한 범위

- `srcATop`은 투명한 픽셀의 알파를 보존한다. 자식 이미지의 목적 사각형과 채움 도형의 경계를 기기 좌표로 투영하고 화면 클립과 교차시킨다. 가장자리 안티앨리어싱을 위해 물리 픽셀 2개를 더한다. 레이아웃의 추정 범위는 실제 픽셀을 자르는 근거로 쓰지 않는다. [색 필터 경계 계산](../../../../Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.TintBounds.cs)
- 그림자나 블러, 무한 채우기, 지원하지 않는 그림 명령, 투영면을 가로지르는 원근처럼 범위를 보장할 수 없는 경우에는 기존 그룹 합성을 사용한다. 매 프레임 변하는 투영 결과와 별도로, 그림 자체의 경계는 기존 네이티브 picture 캐시의 항목과 함께 보관하고 해제한다. [캐시 수명](../../../../Doroti/src/Doroti.Skia.Rendering/SkiaPictureCommandCache.cs)
- 일반 이미지의 캐시 후보 판정은 소스의 실제 샘플 영역과 화면에서의 축별 길이를 비교한다. 회전·반전·비균일 확대와 그림 내부 변환을 처리한다. 원근 애니메이션에서는 기존 직접 그리기 경로가 밉맵 샘플링을 담당한다. [Skia 재생 경로](../../../../Doroti/src/Doroti.Skia.Rendering/SkiaSceneRenderer.cs)

## 추가로 검토한 방법

홈의 표지들은 서로 움직이지 않아 전체 미리보기의 자식 픽셀을 한 번 저장하는 후보가 된다. 상세에서는 표지마다 기울기와 명암이 바뀌므로 표지 한 장의 이미지·테두리까지만 저장하고 틴트는 그릴 때 적용하는 편이 맞다. Flutter의 `ColorFilterLayer`도 캐시할 때 필터 적용 전의 자식과 적용 후의 레이어를 구분한다. Doroti에 이 방식을 추가하려면 이미지 로드 완료, 자식 그림 교체, 화면 배율과 GPU 컨텍스트 변경 시 캐시를 갱신해야 한다. 표지 9장의 중간 텍스처가 기존 이미지 캐시와 함께 상주하는 메모리 비용도 비교 대상이다. [Flutter 레이어 캐시](https://github.com/flutter/flutter/blob/ab2912035e160d9cad6306df307576da6128ebdb/engine/src/flutter/flow/layers/color_filter_layer.cc#L66-L104)

## 갤럭시 실측

2026-12-01, SM-S931N, 1080×2340, 480dpi(DPR 3), Graphite Vulkan / Adreno 830, ARM64 Release Mono profiled AOT. 전후 APK를 기기에서 각각 SHA-256으로 확인했다. 기존 APK는 `2e0832ed378a7aafe10d2a762c8a83814d4e460cb48b54edf889c779a18a53d3`, 변경 APK는 `9ce912cb54907c9618be587b07fbf25e51dc7bc34ec3123f4525fabf0b90425b`다.

빌드마다 앱 프로세스를 두 번 새로 시작했다. 홈에서 ADB로 800ms 동안 Cover Slider에서 Record Box로 드래그하고 되돌아왔다. 각 실행의 두 번째·세 번째 Record Box 전환을 집계했다. 상세에 들어간 뒤에는 650ms 위·아래 드래그를 세 쌍씩 실행했다. 앱 SurfaceView의 BLAST 레이어에 대해 SurfaceFlinger가 반환한 실제 표시 시각 중 입력 명령 시작·종료 사이의 값만 사용했다. 제스처 사이의 대기 시간과 손을 뗀 뒤의 정지 애니메이션은 제외했다.

| 구간 | 전 → 후 표시 간격 수 | 중앙값 전 → 후 | p95 전 → 후 | 33.5ms 초과 비율 전 → 후 |
| --- | ---: | ---: | ---: | ---: |
| 홈 Record Box 재진입 | 237 → 316 | 8.33 → 8.33ms | 58.31 → 16.67ms | 8.4% → 0.6% |
| 상세 위·아래 드래그 | 476 → 564 | 8.33 → 8.33ms | 41.65 → 33.32ms | 5.3% → 2.3% |

홈은 긴 표시 간격이 줄었다. 상세에서는 변경 후에도 최장 49.99ms가 관측됐다. 첫 홈 진입의 기존 빌드에서 얻은 유효 간격은 두 실행을 합쳐 7개여서 첫 진입의 p95 개선치는 산출하지 않았다. 이 수치는 자동 드래그 중 표시 간격을 나타낸다. 물리 터치 지연, GPU 시간, 메모리 절감량은 별도 측정이 필요하다.

정지 화면도 같은 기기에서 비교했다. 홈 표지 영역과 상세 초기 표지 영역을 비교한 결과, 홈은 RGB 채널당 최대 1/255 차이였고 상세는 픽셀이 모두 일치했다. 공용 Skia 회귀 검사에서는 투명 이미지와 테두리의 그룹 합성, 클립, 회전·반전·원근의 출력 픽셀이 기존 경로와 일치했다. 투영면을 가로지르는 도형, 무한 채우기와 투명 픽셀까지 채우는 색 필터도 검사했다. [회귀 검사](../../../../Doroti/tests/Doroti.Skia.Rendering.Tests/ImageRasterRegression.cs)

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet run --project Doroti/tests/Doroti.Skia.Rendering.Tests -c Release
```

## 홈 미리보기 첫 등장 후속 작업

실사용에서 상세 스크롤은 나아졌지만 홈에 나타날 때의 끊김은 남았다. 홈에서는 아홉 표지의 배치·명암이 고정되고 바깥 캐러셀만 이동·회전·페이드한다. 이 구도를 1120×1440 투명 WebP(158,342바이트)로 만들어 앱에 포함했다. 상세 화면과 생성 도구는 같은 앨범 목록과 원근 계산을 사용한다. 또한 홈의 선택·정착 상태 알림은 배경과 하단 조작부에서 구독한다. 미리보기 목록은 뷰포트가 바뀔 때 다시 배치된다. [홈](../../../../samples/DorotiCarouselApp/src/Views/HomeCarouselView.cs) · [미리보기 생성 도구](../../../../samples/DorotiCarouselApp/tools/RecordPreview/Program.cs)

홈은 기존 420×360 구도 안에 래스터를 280×360 크기로 배치한다. 필요한 폭은 논리 폭에 `FittedBox` 배율과 DPR을 곱하고 20% 여유를 더해 64px 단위로 올림한다. 최대 폭은 원본의 1120px이다. `ResizeImage`는 이 폭으로 종횡비를 유지해 디코딩하고 `gaplessPlayback`은 새 해상도가 준비될 때까지 같은 미리보기의 이전 이미지를 표시한다. 스크롤 중의 위치·투명도는 캐시 키에 들어가지 않는다. [표시 위젯](../../../../samples/DorotiCarouselApp/src/Views/Components/CarouselArtwork.cs) · [크기 계산](../../../../samples/DorotiCarouselApp/src/Views/Components/CarouselImages.cs)

미리보기 위젯으로 크기와 키를 확인했다. DPR 3에서 배율 0.840과 0.841은 같은 896×1152 이미지를 요청했고 0.780에서는 832×1070으로 바뀌었다. 배율 0.840에서 DPR을 2로 바꾸면 576×741, 큰 배율에서는 1120×1440이 상한이었다. 원래 크기로 돌아가면 처음과 같은 키를 얻었다.

### 같은 갤럭시에서의 앱 변경 전후 비교

SM-S931N에서 각 경로를 새 프로세스로 세 번씩 실행했다. Cover Slider에서는 뒤쪽으로 한 번 드래그해 Record Box로 들어갔다. 다른 경로에서는 Circular Menu, Card Deck, Digital Wallet을 차례로 지나 다음 드래그에서 Record Box가 처음 나타나게 했다. 같은 출발 카드로 돌아갔다가 다시 진입하는 동작도 각 실행에서 한 번씩 확인했다. 이번 집계 구간은 800ms ADB 드래그 명령 시작부터 종료 후 400ms까지다. SurfaceFlinger가 앱의 BLAST 레이어에 보고한 표시 시각을 사용했고, 각 행의 p95는 세 구간 안의 표시 간격을 모아 nearest-rank 방식으로 계산했다.

| Record Box로 들어가는 경로 | 표시 간격 수 전 → 후 | p95 전 → 후 | 최장 전 → 후 |
| --- | ---: | ---: | ---: |
| Cover Slider에서 첫 진입 | 323 → 373 | 25.0 → 8.3ms | 75.0 → 74.9ms |
| Cover Slider에서 재진입 | 383 → 414 | 16.7 → 8.3ms | 75.0 → 75.0ms |
| Digital Wallet에서 첫 진입 | 270 → 427 | 41.7 → 8.3ms | 116.6 → 33.3ms |
| Digital Wallet에서 재진입 | 325 → 442 | 33.3 → 8.3ms | 83.3 → 8.3ms |

Cover Slider에서 첫 진입할 때 가장 긴 간격은 세 번 모두 드래그 명령 시작 후 약 106~111ms에 시작했다. 이 경로에는 여전히 단발성 끊김이 남는다. 표지 영역의 정지 화면은 배치와 겹침 순서가 같았고, WebP 합성과 샘플링에 따른 RGB 채널 평균 절대 차이는 1.8/255였다. 상세 초기 표지 영역은 전후 픽셀이 모두 일치했다. 상세 열기·넘기기·홈 복귀와 홈의 세로→가로→세로 회전도 확인했다.

변경 전 기기에 설치되어 있던 APK의 SHA-256은 `1335a8ec4d93e367b8ea9a94544ff63dc9769bc008d5841d07e382dcefb67f03`으로 보관된 로컬 빌드와 일치했다. 이번 후속 작업은 샘플 앱에 적용했다. .NET 10 ARM64 Release Mono profiled AOT로 빌드한 최종 APK와 기기 설치본의 SHA-256은 `573b4a5b4e1c01b443a452c3606eabaac25c0a39afde7d09de3d64516dbca6ab`이다.
