# VRC Octahedral Impostor

Unity 2022.3 Built-in Render Pipeline 및 VRChat 월드를 위한 **Octahedral Impostor** 베이커·LOD 프리팹 빌더·청크 병합기·셰이더 UPM 패키지입니다. 수종마다 **가로 8 스트립**(기본) 또는 **방사형 16 팬** 실루엣 방식을 선택할 수 있습니다.

- **Package ID**: `com.lunar1008.octahedral-impostor`
- **Display Name**: `Octahedral Impostor`
- **지원 환경**: Unity 2022.3 (Built-in Render Pipeline, VRChat Worlds SDK 기준 `2022.3.22f1`)
- **셰이더**: `Octahedral Impostor/8-Slice`

---

## 목차

1. [사전 요구사항 및 선행 패키지 설치](#사전-요구사항-및-선행-패키지-설치)
2. [패키지 설치 (UPM Git URL)](#패키지-설치-upm-git-url)
3. [안전한 업그레이드 안내](#안전한-업그레이드-안내)
4. [로컬 패키지로 개발하기](#로컬-패키지로-개발하기)
5. [선택 샘플: Udon Controllers 임포트](#선택-샘플-udon-controllers-임포트)
6. [기본 워크플로우 (8-Slice Impostor Studio)](#기본-워크플로우-8-slice-impostor-studio)
   - [1. 베이크](#1-베이크)
   - [2. LOD 프리팹](#2-lod-프리팹)
   - [3. 청크 병합](#3-청크-병합)
   - [베이스 메시 및 출력 경로 요약](#베이스-메시-및-출력-경로-요약)
7. [눈 덮인 나무 베이크 (Snow Foliage)](#눈-덮인-나무-베이크-snow-foliage)
8. [셰이더 주요 옵션](#셰이더-주요-옵션)
9. [라이선스](#라이선스)

---

## 사전 요구사항 및 선행 패키지 설치

Unity 2022.3 Built-in 프로젝트에서 아래 필수 패키지를 먼저 설치하세요.

| 패키지 | 설치 방법 | 출처 |
| --- | --- | --- |
| Tri-Inspector 1.15.1 (필수) | [현재 사용 버전의 Git URL](https://github.com/codewriter-packages/Tri-Inspector.git#d75c4dac2e449bc19b5313ce741bd496fca7c123)을 **링크 주소 복사**한 뒤 Package Manager의 `+ > Add package from git URL...`에 붙여넣습니다. | [CodeWriter](https://github.com/codewriter-packages/Tri-Inspector) |
| VRC Light Volumes (필수) | VCC에서 `VRC Light Volumes`를 설치합니다. 이 프로젝트에서 사용한 버전은 `2.1.3`입니다. | [RED_SIM](https://github.com/REDSIM/VRCLightVolumes) |

`Udon Controllers` 샘플을 사용할 때만 VRChat Worlds SDK(UdonSharp 포함)와 Unity UI가 추가로 필요합니다.

---

## 패키지 설치 (UPM Git URL)

### 비공개 저장소 접근 및 인증 설정

본 저장소는 **비공개(Private) GitHub 저장소**입니다. Unity Package Manager(UPM)로 설치하려면 먼저 다음 조건을 충족해야 합니다.

- **GitHub 읽기 권한(Read Access)**: 저장소에 접근 가능한 GitHub 계정에 읽기 권한이 부여되어 있어야 합니다.
- **Git 설치**: 시스템에 Git이 설치되어 `PATH`에서 실행 가능해야 합니다.
- **HTTPS 사용 시**: **Git Credential Manager (GCM)** 또는 OS 자격 증명 관리자를 통해 GitHub 계정 인증이 사전에 완료되어 있어야 합니다. (터미널에서 `git ls-remote https://github.com/Lunar1008/VRC_OctahedralImpostor.git`가 정상 응답하는지 확인하세요.)
- **SSH 사용 시**: GitHub 계정에 SSH 키를 등록하고 로컬 `ssh-agent`에 키가 로드된 상태라면 HTTPS 대신 `ssh://git@github.com/...` 형식의 전체 SSH URL을 사용하세요.

> **보안 주의**
> `Packages/manifest.json`이나 UPM Git URL에 Personal Access Token(PAT) 등 인증 토큰을 **절대 직접 포함하지 마세요** (`https://<token>@github.com/...` 형식 사용 금지). 프로젝트 파일이 커밋되거나 공유될 때 자격 증명이 유출될 수 있습니다.

### 방법 1: Unity Package Manager UI로 설치

1. Unity에서 `Window > Package Manager`를 엽니다.
2. 좌측 상단 **`+`** 버튼을 클릭하고 **`Add package from git URL...`**을 선택합니다.
3. 용도에 맞는 URL을 입력하고 **Add**를 클릭합니다.

- **권장 — 수정 사항 포함 (`#main`)**: GUID 기반 출력 분리, 재베이크·재빌드·청크 소유권 보호, 캡처/셰이더 수정 사항이 모두 포함된 최신 `main` 브랜치입니다.
  - HTTPS:
    ```text
    https://github.com/Lunar1008/VRC_OctahedralImpostor.git#main
    ```
  - SSH (전체 `ssh://` URL 권장):
    ```text
    ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git#main
    ```
- **기존 고정 태그 (`#v1.0.0`, 변경되지 않음)**: 최초 릴리스 시점 그대로 유지되는 불변 태그입니다. 위 수정 사항은 `v1.0.0`에 반영되지 않았으며 태그가 재지정되지 않습니다.
  - HTTPS:
    ```text
    https://github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0
    ```
  - SSH (전체 `ssh://` URL 권장):
    ```text
    ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0
    ```

### 방법 2: `Packages/manifest.json`에 직접 추가

프로젝트의 `Packages/manifest.json` 파일 내 `"dependencies"`에 `com.lunar1008.octahedral-impostor` 항목을 추가합니다. (수정 사항 포함 `#main` 예시)

```json
{
  "dependencies": {
    "com.codewriter.triinspector": "https://github.com/codewriter-packages/Tri-Inspector.git#d75c4dac2e449bc19b5313ce741bd496fca7c123",
    "com.lunar1008.octahedral-impostor": "https://github.com/Lunar1008/VRC_OctahedralImpostor.git#main"
  }
}
```

- 수정 전 초기 릴리스로 고정하려면 `#main` 대신 `#v1.0.0`을 사용합니다.
- SSH 인증 환경에서는 값에 `ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git#main` (또는 기존 릴리스 고정 시 `#v1.0.0`)을 입력합니다.

---

## 선택 샘플: Udon Controllers 임포트

런타임 품질 프리셋 전환과 시간대별 태양 색조 동기화를 위한 UdonSharp 스크립트는 **Package Manager 샘플**로 선택 제공됩니다. 임포트 전 **VRChat Worlds SDK(UdonSharp 포함)**와 **Unity UI(`com.unity.ugui`)**가 설치되어 있어야 합니다.

1. `Window > Package Manager`에서 **`Octahedral Impostor`** (`com.lunar1008.octahedral-impostor`)를 선택합니다.
2. 우측 상세 패널의 **Samples** 탭에서 **`Udon Controllers`** 옆의 **Import** 버튼을 클릭합니다.
3. 프로젝트의 `Assets/Samples/Octahedral Impostor/<버전>/Udon Controllers/` 경로로 임포트된 스크립트를 씬 오브젝트에 부착해 사용합니다.

### 포함된 UdonSharp 스크립트

두 컴포넌트 모두 `Update()`를 사용하지 않고 `Start()` 및 UI/외부 이벤트 호출 시점에만 `VRCShader.SetGlobal*`로 전역 셰이더 값을 갱신합니다.

#### 1. `ImpostorQualityController`

월드 내 모든 `Octahedral Impostor/8-Slice` 머티리얼의 슬라이스 상한, 최소 슬라이스 픽셀 높이, 그림자 오프셋, SSS, PDO를 전역으로 제어합니다.

- **자동 초기 프리셋**: 입장 시 PC는 `High`, Android/iOS(Quest)는 `Low` 프리셋이 자동 적용됩니다.
- **기본 프리셋 값**:

| 프리셋 | Max Slices | Min Slice Px | Shadow Offset | SSS Scale | PDO Scale |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **High (PC 기본)** | 8 | 8 | 0.6 | 1.0 | 1.0 |
| **Medium** | 4 | 10 | 0.5 | 0.8 | 0.0 |
| **Low / Quest 기본** | 2 | 14 | 0.3 | 0.4 | 0.0 |
| **Single Quad** | 1 | 999 | 0.3 (Low 기준) | 0.4 (Low 기준) | 0.0 |

- **공개 메서드 (UI 버튼 연결용)**: `SetQualityHigh()`, `SetQualityMedium()`, `SetQualityLow()`, `SetQualitySingleQuad()`, `ToggleSss()`, `TogglePdo()`, `ResetToMaterialDefaults()`
- **선택적 UI 슬라이더**: `minSlicePxSlider` → `OnMinSlicePxSliderChanged()`, `sssSlider` → `OnSssSliderChanged()`

#### 2. `ImpostorEnvironmentSync`

시간대(낮 / 노을 / 밤)에 따라 태양 색조(`_UdonImpostorSunTint`)와 환경 독립 SSS 배율(`_UdonImpostorEnvSssScale`)을 전역 적용합니다. 이 SSS 배율은 `ImpostorQualityController`의 SSS 배율과 독립적으로 곱해집니다.

- **자동 동기화**: `sunLight`(방향광 `Light`)를 연결하고 `applyOnStart`를 켜면 `Start()` 시 태양 고도(`-sunLight.transform.forward.y`)를 읽어 낮(`≥ 0.6`) · 노을(보간 구간) · 밤(`≤ -0.1`) 색조와 SSS 배율을 자동 적용합니다. `sunLight`가 비어 있으면 낮 프리셋이 적용됩니다.
- **공개 메서드**: `ApplyDayPreset()`, `ApplySunsetPreset()`, `ApplyNightPreset()`, `SyncFromSunLight()`, `ResetSunTint()`

---

## 기본 워크플로우 (8-Slice Impostor Studio)

Unity 상단 메뉴에서 에디터 창을 엽니다.

```text
Tools > Octahedral Impostor > 8-Slice Impostor Studio
```

창 상단의 **대상 에셋** 영역에서 작업 대상을 지정한 뒤, **`1. 베이크` → `2. LOD 프리팹` → `3. 청크 병합`** 탭 순서로 진행합니다.

- **원본 프리팹**: 베이크 및 LOD 프리팹 빌드에 사용할 프로젝트 프리팹 또는 모델 메인 에셋.
- **임포스터 머티리얼**: LOD 빌드 및 청크 병합에 사용할 `Octahedral Impostor/8-Slice` 프로젝트 머티리얼(`_AlbedoAlphaAtlas`, `_NormalDepthAOAtlas`, `_SliceBoundsLUT`가 모두 연결되어 있어야 함). 베이크에 성공하면 결과 머티리얼이 자동으로 연결됩니다.

> UPM 패키지는 읽기 전용이므로, 에디터가 생성하는 모든 텍스처·메시·머티리얼·프리팹 출력물은 프로젝트의 `Assets/` 하위 폴더(기본 `Assets/ImpostorSystem/...`)에 저장됩니다.

---

### 1. 베이크

원본 프리팹의 활성 `MeshRenderer`를 오프라인으로 다중 시점 캡처하여 옥타헤드럴 아틀라스, 슬라이스 바운즈 LUT, 임포스터 머티리얼을 생성합니다.

1. 상단 **대상 에셋**에 **원본 프리팹**을 지정합니다.
2. **품질 프리셋**을 선택하거나 **세부 베이크 설정**을 조정합니다.

| 프리셋 | 시점 격자 (G×G) | 데스크톱 아틀라스 | Quest 아틀라스 상한 |
| :--- | :---: | :---: | :---: |
| **원거리 숲** | 8 × 8 (64뷰) | 1024 px | 512 px |
| **표준 나무 (기본)** | 12 × 12 (144뷰) | 2048 px | 1024 px |
| **근접 고품질** | 16 × 16 (256뷰) | 4096 px | 2048 px |

   - *참고*: 뷰당 타일 크기가 2의 거듭제곱인 격자(`8×8`, `16×16`)는 높은 밉 레벨과 Quest 다운스케일링에서 타일 경계 번짐을 줄이는 데 유리합니다.
3. 필요 시 **하부 시점 (아래에서 보기)**에서 `하부 시점 포함`을 켜고 `하부 캡처 각도 (°)`(`5°~80°`, 기본 `35°`)를 설정합니다.
4. **세부 베이크 설정** 주요 항목:
   - `Quest 오버라이드 사용` (기본 켜짐): Android 임포터에 `ASTC 6x6` 압축과 Quest 아틀라스 상한을 자동 적용합니다.
   - `알파 컷` (기본 `0.5`): 캡처 폴백, 텍스처 임포터 `Alpha Test Reference Value`, 머티리얼 `_Cutoff`에 함께 반영됩니다.
   - `바운즈 패딩 (px)` (기본 `3`): 슬라이스 바운즈 LUT에 더하는 여유 픽셀(0~16px)입니다.
   - `구형 노멀 블렌드` (기본 `0.35`): 메시 노멀과 중심 방사형 노멀의 혼합 비율입니다.
   - `마스크 아틀라스 베이크` (기본 꺼짐): `R=스무스니스 배율`, `G=역광(SSS)` 마스크 아틀라스를 추가로 생성하고 머티리얼에 자동 연결합니다.
   - `출력 폴더` (기본 `Assets/ImpostorSystem/Baked`): 결과물이 저장될 `Assets/` 내부 상위 경로입니다. 실제 파일은 `<출력 폴더>/<원본 GUID>/` 아래에 기록됩니다.
5. 실행 버튼을 클릭합니다.
   - **`원클릭 베이크 + LOD 생성`**: 아틀라스 베이크 후 결과 머티리얼을 자동 연결하고 `2. LOD 프리팹` 탭의 설정으로 LOD 프리팹까지 한 번에 생성합니다.
   - **`아틀라스만 베이크`**: 텍스처, LUT, 머티리얼만 생성합니다.

#### 실루엣 방식 선택 (가로 8 스트립 / 방사형 16 팬)

**종별 슬라이스 토폴로지** 목록에서 원본 프리팹(수종)마다 방식을 고릅니다. 방식은 베이크 결과에 고정되며, 방식 정보가 없는 기존 머티리얼은 `가로 8 스트립`으로 동작합니다.

| 방식 | 메시 | LOD 단계 |
| :--- | :--- | :--- |
| **가로 8 스트립** (기본) | 가로 띠 8개 (32정점·16삼각형) | 8 → 4 → 2 → 1-Slice |
| **방사형 16 팬** | 중심 1 + 외곽 16정점 (17정점·16삼각형) | 16 → 8 → 4-Fan → 1-Slice |

- 방사형 외곽은 이웃한 두 쐐기 영역을 모두 덮도록 보수적으로 잡으므로, 전체 쿼드 대비 실루엣이 잘리지 않습니다. 대신 수종에 따라 그려지는 면적이 8 스트립보다 넓을 수 있으니 **와이어프레임 미리보기**로 두 방식을 비교한 뒤 선택하세요. 이전 버전에서 베이크한 머티리얼은 베이크 패딩 기록이 없어 8 스트립으로 한 번 다시 베이크해야 비교가 표시됩니다.
- 방식을 바꾸면 `재베이크 필요`가 표시되며, 재베이크 전까지 기존 결과·LOD·청크가 그대로 유지됩니다.
- 재베이크 후에는 LOD 프리팹과 씬 청크가 이전 방식의 메시를 쓰므로 각각 `재빌드 필요`로 표시됩니다. `2. LOD 프리팹`에서 다시 빌드하고 `3. 청크 병합`에서 다시 병합하세요. `원클릭 베이크 + LOD 생성`은 LOD까지만 갱신하며 청크는 따로 재병합해야 합니다.
- 공용 베이스 메시(`Impostor_{8,4,2}Slice.asset`)에 방사형 머티리얼을 쓰면 기존 가로 스트립 실루엣으로 그려집니다. 방사형 메시는 LOD 프리팹 빌드와 청크 병합이 생성합니다.

#### 베이크 출력물 (`<출력 폴더>/<원본 GUID>/`)

파일명은 프리팹 이름과 무관하게 고정되어, 프리팹 이름을 바꾼 뒤 재베이크해도 같은 에셋(같은 GUID)을 갱신합니다.

- `AlbedoAlpha.png` — RGB 알베도 + A 알파 마스크 (sRGB, Mip Maps Preserve Coverage 활성, Desktop BC7 / Android ASTC 6x6)
- `NormalDepthAO.png` — RG 옥타 노멀 + B 시점 뎁스(PDO·그림자) + A 방사형 AO (Linear)
- `Mask.png` — R 스무스니스 배율 + G 역광(SSS) 마스크 (Linear, `마스크 아틀라스 베이크` 활성화 시에만 생성)
- `SliceBoundsLUT.png` — 8/4/2/1-Slice 바운즈를 담은 15행 LUT (Linear, RGBA32 Uncompressed, Mipmap 꺼짐, Point 필터; Standalone·Android 플랫폼 오버라이드 포함 및 임포트 검증 수행). 두 방식 모두 생성됩니다.
- `RadialOutline.png` — 방사형 16/8/4-Fan 외곽 반경 데이터 (`방사형 16 팬`으로 베이크할 때만 생성; LUT와 같은 임포트 설정·검증·롤백 적용)
- `Impostor.mat` — `Octahedral Impostor/8-Slice` 머티리얼 (GPU Instancing 및 VRC Light Volumes 기본 활성, 베이크한 실루엣 방식 기록)

#### 베이크 보호 및 재베이크 동작

- **GUID 폴더 분리**: 출력이 원본 에셋의 `<원본 GUID>` 폴더로 분리되므로, 다른 경로에 이름이 같은 프리팹이 있어도 출력물이 충돌하지 않습니다.
- **재베이크 시 참조·튜닝 유지**: 같은 원본 프리팹을 재베이크하면(이름을 바꾼 뒤에도) 기존 PNG와 `Impostor.mat`를 제자리에서 갱신하여 머티리얼 GUID 참조와 사용자 조정 속성(예: 별도로 수정한 `_Cutoff` 등)을 유지하고 베이크 파생 속성만 갱신합니다.
- **사전 점검**: 기존 출력 파일(또는 `.meta`)이 읽기 전용이거나 다른 프로세스가 잠그고 있으면, 또는 `Impostor.mat` 경로를 머티리얼이 아닌 에셋이 차지하고 있으면 아무 출력도 바꾸지 않고 실패합니다(차지한 에셋은 교체하지 않습니다).
- **LUT 사전 검증**: 새 LUT를 출력 폴더 안 임시 폴더에 같은 파일명으로 먼저 임포트해 검증하므로, 프로젝트 임포트 규칙(AssetPostprocessor 등)이 LUT를 망가뜨리면 기존 결과물을 다시 임포트하기 전에 실패합니다.
- **실패 시 자동 롤백**: 파일 쓰기·임포트·LUT 검증·머티리얼 저장(디스크 내용을 다시 읽어 확인) 도중 실패하면 이전 PNG·`.meta`·머티리얼(메모리상 상태 포함)로 복원합니다. 복원한 LUT가 다시 유효하게 임포트되지 않으면(예: 출력 경로 자체를 겨냥한 임포트 규칙) 실패 메시지에 `<경로> could not be restored`로 명시합니다.

베이크 완료 후 **베이크 결과 및 미리보기** 섹션에서 각 텍스처 프리뷰와 함께 전체 쿼드·1-Slice·8-Slice 오버드로 배율 및 절감률을 확인할 수 있습니다. (1-Slice 대비 8-Slice 증분 절감률이 **15% 이상**이면 `8-Slice 권장`, 미만이면 `1-Slice 권장`으로 표시됩니다.) 방사형 베이크에서는 스트립 전용 통계와 LUT 프리뷰 대신 방사형 외곽선 프리뷰가 표시됩니다. 통계는 현재 창에서 실행한 베이크에만 표시됩니다.

---

### 2. LOD 프리팹

원본 3D 메시와 `8 / 4 / 2 / 1-Slice`(방사형은 `16 / 8 / 4-Fan / 1-Slice`) 임포스터를 `CrossFade` `LODGroup`(`animateCrossFading = true`)으로 결합한 프리팹을 생성합니다. 단계 구성은 임포스터 머티리얼에 베이크된 방식을 따릅니다. 빌드는 프리뷰 씬에서 수행되어 현재 열린 씬을 변경하지 않습니다.

1. 상단 **대상 에셋**에 **원본 프리팹**과 유효한 **임포스터 머티리얼**이 지정되어 있는지 확인합니다.
2. **출력 경로**를 확인합니다(기본 제안: `Assets/ImpostorSystem/Prefabs/<원본 GUID>/<프리팹명>_Impostor.prefab`).
3. **LOD 전환 임계값 (화면 비율)**을 필요에 맞게 조정합니다. 모든 값은 위에서 아래로 엄격히 감소해야 합니다.

| 단계 | 기본 화면 비율 | 설명 |
| :--- | :---: | :--- |
| **3D → 8-Slice** | `0.50` | 원본 LOD0 전환 지점 |
| **원본 LOD1 → 8-Slice** | `0.35` | `원본 LOD1 유지`(기본 켜짐) 시 적용 |
| **8-Slice → 4-Slice** | `0.25` | 8-Slice → 4-Slice 전환 |
| **4-Slice → 2-Slice** | `0.12` | 4-Slice → 2-Slice 전환 |
| **2-Slice → 1-Slice** | `0.06` | 2-Slice → 1-Slice 단일 쿼드 전환 |
| **1-Slice → 컬링** | `0.03` | 1-Slice 유지 하한 |
| **LODGroup 컬링** | `0.005` | 완전 컬링 지점 |

방사형 머티리얼에서는 단계 이름이 `16-Fan → 8-Fan`, `8-Fan → 4-Fan`, `4-Fan → 1-Slice`로 표시되며, 기본값과 순서 규칙은 같습니다.

4. **`LOD 프리팹 빌드`**를 클릭합니다.

#### LOD 프리팹 및 출력·보호 동작

- 생성된 프리팹 루트 아래에 `Impostor_8Slice`, `Impostor_4Slice`, `Impostor_2Slice`, `Impostor_1Slice`(방사형은 `Impostor_16Fan`, `Impostor_8Fan`, `Impostor_4Fan`, `Impostor_1Slice`) 자식 오브젝트가 `OccludeeStatic` 플래그로 배치됩니다.
- **전용 메시·머티리얼 출력 (`<출력프리팹경로>_Generated/`)**:
  - 출력 프리팹과 같은 위치의 `<출력프리팹경로(확장자 제외)>_Generated/` 폴더에 바운즈가 맞춰진 단계별 메시(`<출력프리팹명>_Impostor{8,4,2,1}Slice.asset`)와 고정 슬라이스 머티리얼(`<출력프리팹명>_Impostor{8,4,2,1}Slice.mat`, `_FixedSliceLevel = 8/4/2/1`, `_ChunkMode = 0`, GPU Instancing 활성)이 생성되며, 재빌드 시 제자리에서 갱신됩니다. 방사형도 같은 파일명(단계 순서 기준)을 사용하므로 방식을 바꿔 재빌드해도 생성 에셋의 GUID가 유지됩니다.
- **충돌 및 덮어쓰기 보호**:
  - 출력 경로가 원본 프리팹과 같거나, 원본 프리팹에 이미 임포스터 셰이더나 예약 이름(`Impostor_{8,4,2,1}Slice`) 자식이 있거나, 베이스 머티리얼로 이 출력의 생성된 LOD 머티리얼을 지정한 경우 빌드를 차단합니다.
  - 출력 경로가 이미 사용 중이면 이 빌더의 해당 출력으로 확인된 프리팹과 생성 에셋만 갱신합니다. 메시나 머티리얼 타입이 같아도 다른 소유자의 파일이나 입력이 참조하는 파일은 덮어쓰지 않습니다.

---

### 3. 청크 병합

씬이나 Terrain에 대량 배치된 동일 수종의 원거리 나무들을 공간 격자 단위 청크 메시로 병합하여 임포스터 드로우콜을 크게 줄입니다. (나무 1그루당 가로 8 스트립은 32정점·16삼각형, 방사형 16 팬은 17정점·16삼각형이며, 청크 정점 수가 65,535를 초과하면 자동으로 `UInt32` 인덱스 포맷을 사용합니다.)

> **사전 조건**: 병합 대상 부모 Transform 또는 Terrain은 **에셋으로 저장된 씬**에 속해 있어야 합니다. 또한 청크 임포스터는 **Y축 회전**과 **양수 균일 스케일**만 지원합니다.

1. 상단 **대상 에셋**에서 유효한 **임포스터 머티리얼**(베이크 결과 `Impostor.mat`)을 지정합니다. 이 출력의 생성된 `_Chunk.mat`는 베이스 머티리얼로 사용할 수 없습니다.
2. **병합 대상 소스**에서 **트리 소스**를 선택합니다.
   - **부모 Transform**: 씬에서 나무들이 배치된 부모 오브젝트를 지정합니다(하위에 이미 병합된 청크가 있으면 차단됨). X/Z 회전, 비균일·음수·0 스케일(부모 트랜스폼 누적 포함)이 있는 나무가 발견되면 병합을 중단하고 콘솔에 대상 경로를 출력합니다. `원본 나무 비활성화`를 켜면 병합 후 원본을 비활성화하며, 이 도구가 비활성화한 나무는 매니페스트에 기록되어 재병합 시에도 계속 포함되고 옵션을 끄고 재병합하면 다시 활성화됩니다.
   - **Terrain 프로토타입**: 씬의 `Terrain`과 병합할 `트리 프로토타입`을 한 종씩 선택합니다. `widthScale`과 `heightScale`이 다르거나 0 이하인 인스턴스가 있으면 병합이 중단되므로 `Lock Width to Height`를 켠 상태로 칠해야 합니다. Terrain 모드에서는 원본 나무가 자동 비활성화되지 않으므로, 중복 렌더링을 피하려면 Terrain의 **Tree Distance**를 조정하세요.
3. **청크 병합 설정**:
   - `청크 크기 (m)` (기본 `64`): 공간 분할 단위입니다. 밀집된 숲은 `32~48m`로 줄이면 컬링 효율이 높아지고, 넓힐수록 드로우콜 수가 줄어듭니다.
   - `출력 폴더` (기본 `Assets/ImpostorSystem/Chunks`): 청크 메시, 청크 머티리얼, 매니페스트가 저장됩니다(재병합 시 덮어써 GUID 유지).
   - `색상 변화 시드` (기본 `1337`): 나무 위치 기반의 일관된 미세 색상 변화(`_ColorVariation`) 시드입니다.
4. **`청크 메시 병합`**을 클릭하면 씬에 `<루트명>_MergedImpostors` 오브젝트와 `Chunk_<X>_<Z>` 자식(`OccludeeStatic`)이 생성(단일 Undo 그룹)되며, 병합 결과 통계(트리 수, 청크/드로우콜 수, 총 삼각형·정점 수, 추정 VRAM)가 표시됩니다.

#### 청크 병합 출력물 및 소유권 보호 (`<출력 폴더>/`)

- `<루트명>_Chunk_<X>_<Z>.asset` — 청크별 병합 메시
- `<루트명>_Chunk.mat` — `_ChunkMode = 1`, `_FixedSliceLevel = 0`(화면 크기 기반 슬라이스 자동 전환), GPU Instancing 활성 머티리얼
- `<루트명>_Chunks.asset` — 소스·씬 루트·생성 메시·비활성화 원본 나무를 기록하는 매니페스트(`ImpostorChunkManifest`)

매니페스트가 다른 씬이나 다른 소스에 속해 있거나, 씬에 직접 만든 동명의 `<루트명>_MergedImpostors` 루트가 있거나, 병합 루트에 사용자가 추가한 컴포넌트·자식이 있으면 덮어쓰지 않고 오류를 보고합니다.

---

### 베이스 메시 및 출력 경로 요약

| 항목 | 기본 경로 | 설명 |
| :--- | :--- | :--- |
| 베이크 결과물 | `Assets/ImpostorSystem/Baked/<원본 GUID>/` | `AlbedoAlpha` / `NormalDepthAO` / `Mask`(선택) / `SliceBoundsLUT` / `RadialOutline`(방사형만) PNG 및 `Impostor.mat` (고정 파일명) |
| LOD 프리팹 | `Assets/ImpostorSystem/Prefabs/<원본 GUID>/<프리팹명>_Impostor.prefab` | 3D LOD + 8/4/2/1-Slice(방사형 16/8/4-Fan/1-Slice) CrossFade `LODGroup` 프리팹 |
| LOD 전용 메시·머티리얼 | `<출력프리팹경로>_Generated/` | `<출력프리팹명>_Impostor{8,4,2,1}Slice.asset` 및 `.mat` (프리팹별 전용) |
| 청크 병합 에셋 | `Assets/ImpostorSystem/Chunks/` | `<루트명>_Chunk_<X>_<Z>.asset`, `_Chunk.mat`, `_Chunks.asset`(매니페스트) |
| 공용 베이스 메시 (선택) | `Assets/ImpostorSystem/Meshes/Impostor_{8,4,2,1}Slice.asset` | `1. 베이크 > 세부 베이크 설정 > 베이스 메시 재생성`으로 생성·갱신하는 공용 빌보드 메시 |

---

## 눈 덮인 나무 베이크 (Snow Foliage)

가지 윗면에 쌓인 눈을 근거리 3D 나무와 임포스터에 똑같이 넣으려면 원본 프리팹의 잎·줄기 머티리얼을 `Octahedral Impostor/Snow Foliage` 셰이더로 바꾼 뒤 베이크합니다.

- `Snow Foliage`는 Built-in Standard 라이팅을 쓰는 알파 테스트 셰이더입니다. `_MainTex`, `_Color`, `_Cutoff`, `_BumpMap`, `_MetallicGlossMap`(R 메탈릭, A 스무스니스), `_OcclusionMap`을 Standard와 같은 뜻으로 받고 GPU Instancing과 LOD 크로스페이드 디더를 지원합니다.
- 눈은 노멀맵을 적용한 표면 노멀의 위쪽 성분으로 정합니다. 마스크는 `saturate((normal.y - (1 - _SnowAmount)) * _SnowSharpness)`이며 이 비율로 알베도를 `_SnowColor`와 섞습니다.
  - `_SnowAmount`(기본 `0`)가 0이면 눈이 없고 1이면 수평보다 위를 향한 면 전체에 눈이 생깁니다.
  - `_SnowSharpness`(기본 `6`)가 클수록 눈 경계가 또렷해집니다.
  - `_SnowColor`(기본 `(0.92, 0.95, 1.0)`)는 눈 색입니다.
- 원본 머티리얼이 `Snow Foliage`이면 캡처 셰이더가 같은 식으로 눈을 알베도 아틀라스에 굽습니다. 캡처는 프리팹 루트의 위쪽 축을 쓰므로, 씬에는 Y축 회전과 양수 균일 스케일로만 배치해야 근거리와 원거리의 눈 위치가 일치합니다.
- 다른 셰이더를 쓰는 머티리얼은 이전과 같은 결과로 베이크됩니다. 눈 값을 바꾼 수종은 다시 베이크하세요.

---

## 셰이더 주요 옵션

`Octahedral Impostor/8-Slice` 머티리얼 인스펙터는 전용 커스텀 GUI(`OctahedralImpostor8SliceShaderGUI`)를 제공합니다. 셰이더 하나가 두 실루엣 방식을 모두 처리합니다.

- **실루엣 방식**: 베이크된 방식을 읽기 전용으로 표시합니다. 방사형 머티리얼에서는 슬라이스 LUT 대신 방사형 외곽선이 사용됩니다.
- **Surface**: `Color`, `Alpha Cutoff`, `Alpha To Coverage (MSAA)`, `Smoothness`, `Metallic`, `AO Strength`, `Chunk Color Variation`
- **Translucency**: 역광 산란 강도(`Translucency`), 색상, Power, Distortion
- **Depth**: `Shadow Depth Offset`, 선택적 `Pixel Depth Offset` (`_ENABLE_PDO`) 및 강도
- **Slices**: `Fixed Slice Level` (`0`이면 화면 높이 기반 자동 스냅, `1`/`2`/`4`/`8` 고정 가능), `Min Slice Height (px)`, `Max Slices`, `Chunk Mode`
- **Lighting**: `VRC Light Volumes` (`_USE_LIGHT_VOLUMES`, 기본 켜짐)
- **Chunk Fade**: `Near Fade Start / End (m)`, `Far Fade Start / End (m)`
- **Debug View**: `Off`, `Slice Count`, `Slice Bands`, `Frame Weights`, `Mip Level`
- **배칭 참고**: 셰이더는 `DisableBatching = True`를 사용하므로 Static Batching 대신 **GPU Instancing** 또는 **청크 병합(Chunk Mode)**을 사용하세요.
- **VR 스테레오 참고**: Single-Pass / Single-Pass Instanced / Multiview 스테레오(`USING_STEREO_MATRICES`)와 VRChat 미러(`_VRChatMirrorMode` / `_VRChatMirrorCameraPos`)에서는 양안 중앙 카메라 위치를 사용해 프레임·슬라이스·빌보드 방향을 일치시킵니다. VRChat 미러 외의 일반 Unity Multi-Pass 스테레오는 공유 양안 위치가 없어 슬라이스 전환 임계값 부근에서 좌우 눈 결과가 달라질 수 있습니다.
- **렌더링 검증 범위**: 셰이더 렌더링 검증은 PC(D3D11) 환경 기준으로 수행되었으며, Quest 헤드셋 실기 검증은 포함되지 않았습니다.

---

## 라이선스

본 프로젝트는 MIT 라이선스를 따릅니다. 자세한 내용은 [LICENSE](LICENSE) 파일을 참조하세요.
