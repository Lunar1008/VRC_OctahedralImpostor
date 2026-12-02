# VRC Octahedral Impostor

Unity 2022.3 Built-in Render Pipeline 및 VRChat 월드를 위한 **8-Slice Octahedral Impostor** 베이커·LOD 프리팹 빌더·청크 병합기·셰이더 UPM 패키지입니다.

- **Package ID**: `com.lunar1008.octahedral-impostor`
- **Display Name**: `Octahedral Impostor`
- **지원 환경**: Unity 2022.3 (Built-in Render Pipeline, VRChat Worlds SDK 기준 `2022.3.22f1`)
- **셰이더**: `Octahedral Impostor/8-Slice`

---

## 목차

1. [사전 요구사항 및 선행 패키지 설치](#사전-요구사항-및-선행-패키지-설치)
2. [패키지 설치 (UPM Git URL)](#패키지-설치-upm-git-url)
3. [기존 Assets 설치에서 마이그레이션](#기존-assets-설치에서-마이그레이션)
4. [선택 샘플: Udon Controllers 임포트](#선택-샘플-udon-controllers-임포트)
5. [기본 워크플로우 (8-Slice Impostor Studio)](#기본-워크플로우-8-slice-impostor-studio)
   - [1. 베이크](#1-베이크)
   - [2. LOD 프리팹](#2-lod-프리팹)
   - [3. 청크 병합](#3-청크-병합)
   - [베이스 메시 및 출력 경로 요약](#베이스-메시-및-출력-경로-요약)
6. [셰이더 주요 옵션](#셰이더-주요-옵션)
7. [라이선스](#라이선스)

---

## 사전 요구사항 및 선행 패키지 설치

> **서드파티 패키지 미포함 안내**
> 본 패키지는 **Tri-Inspector**, **VRC Light Volumes**, **VRChat Worlds SDK** 등 서드파티 패키지를 재배포하거나 동봉하지 않습니다. 본 패키지를 설치하기 전에 아래 필수 의존 패키지를 각 공식 배포 경로에서 먼저 설치해 주세요.

### 1. Unity 2022.3 Built-in Render Pipeline

- Unity **2022.3.x** Built-in Render Pipeline 프로젝트가 필요합니다(VRChat 월드 제작 표준 `2022.3.22f1` 권장).
- URP / HDRP는 지원하지 않습니다.

### 2. Tri-Inspector 1.x (필수 — 에디터 UI)

`8-Slice Impostor Studio` 에디터 창은 **Tri-Inspector 1.x**(`com.codewriter.triinspector`)를 사용합니다. (`2.x`가 아닌 **`1.x.x`** 브랜치를 설치해야 합니다.)

- **Unity Package Manager UI**: `Window > Package Manager > + > Add package from git URL...`
  ```text
  https://github.com/codewriter-packages/Tri-Inspector.git#1.x.x
  ```
- **참고 (Unity Localization 미사용 프로젝트)**: 프로젝트에 `com.unity.localization`이 없고 불필요한 설치를 피하려면 공식 스텁 패키지를 함께 추가할 수 있습니다.
  ```text
  https://github.com/codewriter-packages/Unity-Localization-Stub-for-Tri-Inspector.git
  ```

### 3. VRC Light Volumes (필수 — 셰이더)

`Octahedral Impostor/8-Slice` 셰이더는 `Packages/red.sim.lightvolumes/Shaders/LightVolumes.cginc`를 직접 참조하므로 **VRC Light Volumes**(`red.sim.lightvolumes`) 설치가 필수입니다.

- **방법 A — VRChat Creator Companion (VCC / VPM, 권장)**
  1. [VRC Light Volumes VPM Listing](https://redsim.github.io/vpmlisting/)에서 **Add to VCC**를 클릭하거나, VCC의 `Settings > Packages > Add Repository`에 아래 URL을 등록합니다.
     ```text
     https://redsim.github.io/vpmlisting/index.json
     ```
  2. 프로젝트의 **Manage Project**에서 **VRC Light Volumes**를 설치합니다.
- **방법 B — Unity Package Manager (UPM Git URL)**
  ```text
  https://github.com/REDSIM/VRCLightVolumes.git?path=/Packages/red.sim.lightvolumes
  ```

### 4. VRChat Worlds SDK, UdonSharp & Unity UI (선택)

- 기본 베이크·LOD 프리팹·청크 병합·셰이더 기능만 사용할 때는 필수 사항이 아닙니다.
- 선택 샘플인 **`Udon Controllers`**(`ImpostorQualityController`, `ImpostorEnvironmentSync`)를 임포트해 사용하려면 VRChat Worlds SDK(`com.vrchat.worlds`, UdonSharp 포함)와 Unity UI(`com.unity.ugui`)가 미리 설치되어 있어야 합니다.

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
3. 아래 URL 중 하나를 입력하고 **Add**를 클릭합니다.

- **권장 — 고정 버전 (`v1.0.0`)**
  - HTTPS:
    ```text
    https://github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0
    ```
  - SSH (전체 `ssh://` URL 권장):
    ```text
    ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0
    ```
- **기본 브랜치 (최신 커밋 추적)**
  - HTTPS:
    ```text
    https://github.com/Lunar1008/VRC_OctahedralImpostor.git
    ```
  - SSH (전체 `ssh://` URL 권장):
    ```text
    ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git
    ```

### 방법 2: `Packages/manifest.json`에 직접 추가

프로젝트의 `Packages/manifest.json` 파일 내 `"dependencies"`에 `com.lunar1008.octahedral-impostor` 항목을 추가합니다. (고정 버전 `v1.0.0` 예시)

```json
{
  "dependencies": {
    "com.codewriter.triinspector": "https://github.com/codewriter-packages/Tri-Inspector.git#1.x.x",
    "com.lunar1008.octahedral-impostor": "https://github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0"
  }
}
```

- 기본 브랜치를 사용하려면 `#v1.0.0` 태그를 생략합니다.
- SSH 인증 환경에서는 값에 `ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git#v1.0.0` (또는 태그 없는 `ssh://git@github.com/Lunar1008/VRC_OctahedralImpostor.git`)을 입력합니다.

---

## 기존 Assets 설치에서 마이그레이션

이전 방식처럼 소스 스크립트와 셰이더를 프로젝트의 `Assets/` 폴더에 직접 복사해 사용하던 프로젝트에서 UPM 패키지(`com.lunar1008.octahedral-impostor`)로 전환할 때는 아래 사항을 반드시 지켜 주세요.

1. **프로젝트 백업**: 마이그레이션 전 프로젝트 전체를 백업하거나 Git 커밋으로 현재 상태를 안전하게 저장합니다.
2. **중복 소스·GUID 공존 금지**: 기존 `Assets/`에 남아 있는 패키지 원본 스크립트·셰이더와 UPM 패키지를 **동시에 설치하지 마세요**. 동일한 GUID·클래스명·셰이더명이 중복되면 스크립트 컴파일 오류, GUID 충돌, 셰이더/머티리얼 참조 오류가 발생합니다.
   - 제거 대상 (패키지가 제공하는 소스 및 해당 `.meta`):
     - `Assets/ImpostorSystem/Editor/`
     - `Assets/ImpostorSystem/Shaders/`
     - 기존에 프로젝트로 복사해 둔 Udon 컨트롤러 소스(`ImpostorQualityController.cs`, `ImpostorEnvironmentSync.cs` 등)를 패키지 샘플로 전환하려는 경우 해당 기존 복사본
3. **생성된 에셋 보존**: 사용자가 베이크하거나 빌드한 결과물 폴더는 **삭제하지 말고 그대로 유지**하세요.
   - 보존 대상:
     - `Assets/ImpostorSystem/Baked/` (아틀라스 PNG, LUT, 기본 임포스터 머티리얼)
     - `Assets/ImpostorSystem/Meshes/` (공용 베이스 메시 및 `Generated/` 종별 메시)
     - `Assets/ImpostorSystem/Materials/` (`Generated/` 단계별 LOD 머티리얼)
     - `Assets/ImpostorSystem/Prefabs/` (생성된 LOD 프리팹)
     - `Assets/ImpostorSystem/Chunks/` (병합된 청크 메시 및 머티리얼)
4. **UPM 설치 및 확인**:
   - 위 중복 소스 제거 후(권장: Unity 종료 상태에서 정리하거나 UPM 추가 직전 정리) 본 패키지를 UPM으로 설치합니다.
   - Udon 컨트롤러가 필요하면 Package Manager에서 **`Octahedral Impostor`** 선택 후 **`Udon Controllers`** 샘플을 임포트하고, 씬/프리팹의 스크립트 참조를 확인합니다.
   - 기존 머티리얼의 `Octahedral Impostor/8-Slice` 셰이더 연결과 생성 에셋이 정상적으로 유지되는지 확인합니다.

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

- **원본 프리팹**: 베이크 및 LOD 프리팹 빌드에 사용할 프로젝트 프리팹 에셋.
- **임포스터 머티리얼**: LOD 빌드 및 청크 병합에 사용할 `Octahedral Impostor/8-Slice` 머티리얼. 베이크에 성공하면 결과 머티리얼이 자동으로 연결됩니다.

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
   - `출력 폴더` (기본 `Assets/ImpostorSystem/Baked`): PNG와 머티리얼이 저장될 `Assets/` 내부 경로입니다.
5. 실행 버튼을 클릭합니다.
   - **`원클릭 베이크 + LOD 생성`**: 아틀라스 베이크 후 결과 머티리얼을 자동 연결하고 `2. LOD 프리팹` 탭의 설정으로 LOD 프리팹까지 한 번에 생성합니다.
   - **`아틀라스만 베이크`**: 텍스처, LUT, 머티리얼만 생성합니다.

#### 베이크 출력물 (`<출력 폴더>/`)

- `<프리팹명>_AlbedoAlpha.png` — RGB 알베도 + A 알파 마스크 (sRGB, Mip Maps Preserve Coverage 활성, Desktop BC7 / Android ASTC 6x6)
- `<프리팹명>_NormalDepthAO.png` — RG 옥타 노멀 + B 시점 뎁스(PDO·그림자) + A 방사형 AO (Linear)
- `<프리팹명>_Mask.png` — R 스무스니스 배율 + G 역광(SSS) 마스크 (Linear, `마스크 아틀라스 베이크` 활성화 시에만 생성)
- `<프리팹명>_SliceBoundsLUT.png` — 8/4/2/1-Slice 바운즈를 담은 15행 LUT (Linear, Uncompressed, Mipmap 꺼짐, Point 필터)
- `<프리팹명>_Impostor.mat` — `Octahedral Impostor/8-Slice` 머티리얼 (GPU Instancing 및 VRC Light Volumes 기본 활성)

베이크 완료 후 **베이크 결과 및 미리보기** 섹션에서 각 텍스처 프리뷰와 함께 전체 쿼드·1-Slice·8-Slice 오버드로 배율 및 절감률을 확인할 수 있습니다. (1-Slice 대비 8-Slice 증분 절감률이 **15% 이상**이면 `8-Slice 권장`, 미만이면 `1-Slice 권장`으로 표시됩니다.)

---

### 2. LOD 프리팹

원본 3D 메시와 `8 / 4 / 2 / 1-Slice` 임포스터를 `CrossFade` `LODGroup`(`animateCrossFading = true`)으로 결합한 프리팹을 생성합니다.

1. 상단 **대상 에셋**에 **원본 프리팹**과 **임포스터 머티리얼**이 지정되어 있는지 확인합니다.
2. **출력 경로**를 확인합니다(기본값: `Assets/ImpostorSystem/Prefabs/<프리팹명>_Impostor.prefab`).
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

4. **`LOD 프리팹 빌드`**를 클릭합니다.

#### LOD 프리팹 및 메시 출력 동작

- 생성된 프리팹 루트 아래에 `Impostor_8Slice`, `Impostor_4Slice`, `Impostor_2Slice`, `Impostor_1Slice` 자식 오브젝트가 `OccludeeStatic` 플래그로 배치됩니다.
- **메시 출력**:
  - 공용 베이스 메시(`Assets/ImpostorSystem/Meshes/Impostor_{8,4,2,1}Slice.asset`)의 바운즈가 대상 프리팹의 임포스터 바운딩 스피어를 포함하면 공용 메시를 재사용합니다.
  - 바운즈가 더 큰 경우, 컬링이 잘리지 않도록 바운즈가 맞춰진 종별 메시를 `Assets/ImpostorSystem/Meshes/Generated/Impostor_{8,4,2,1}Slice_<출력프리팹명>.asset`에 자동 생성합니다.
- **단계별 머티리얼 출력**:
  - 각 슬라이스 단계에 맞춰 `_FixedSliceLevel`(`8`/`4`/`2`/`1`), `_ChunkMode = 0`, GPU Instancing이 설정된 머티리얼이 `Assets/ImpostorSystem/Materials/Generated/<출력프리팹명>_Impostor{8,4,2,1}Slice.mat`에 생성됩니다.

---

### 3. 청크 병합

씬이나 Terrain에 대량 배치된 동일 수종의 원거리 나무들을 공간 격자 단위 청크 메시로 병합하여 임포스터 드로우콜을 크게 줄입니다. (나무 1그루당 8-Slice 기준 32정점·16삼각형, 청크 정점 수가 65,535를 초과하면 자동으로 `UInt32` 인덱스 포맷을 사용합니다.)

1. 상단 **대상 에셋**에서 **임포스터 머티리얼**을 지정합니다.
2. **병합 대상 소스**에서 **트리 소스**를 선택합니다.
   - **부모 Transform**: 씬에서 나무들이 배치된 부모 오브젝트를 지정합니다(비활성 오브젝트 제외). `원본 나무 비활성화` 옵션으로 병합 후 원본을 자동 비활성화할 수 있습니다.
   - **Terrain 프로토타입**: 씬의 `Terrain`과 병합할 `트리 프로토타입`을 한 종씩 선택합니다. Terrain 모드에서는 원본 나무가 자동 비활성화되지 않으므로, 중복 렌더링을 피하려면 Terrain의 **Tree Distance**를 조정하세요.
3. **청크 병합 설정**:
   - `청크 크기 (m)` (기본 `64`): 공간 분할 단위입니다. 밀집된 숲은 `32~48m`로 줄이면 컬링 효율이 높아지고, 넓힐수록 드로우콜 수가 줄어듭니다.
   - `출력 폴더` (기본 `Assets/ImpostorSystem/Chunks`): 청크 메시와 청크 머티리얼이 저장됩니다(재병합 시 덮어써 GUID 유지).
   - `색상 변화 시드` (기본 `1337`): 나무 위치 기반의 일관된 미세 색상 변화(`_ColorVariation`) 시드입니다.
4. **`청크 메시 병합`**을 클릭하면 씬에 `<루트명>_MergedImpostors` 오브젝트와 `Chunk_<X>_<Z>` 자식(`OccludeeStatic`)이 생성되며, 병합 결과 통계(트리 수, 청크/드로우콜 수, 총 삼각형·정점 수, 추정 VRAM)가 표시됩니다.

#### 청크 병합 출력물 (`<출력 폴더>/`)

- `<루트명>_Chunk_<X>_<Z>.asset` — 청크별 병합 메시
- `<루트명>_Chunk.mat` — `_ChunkMode = 1`, `_FixedSliceLevel = 0`(화면 크기 기반 슬라이스 자동 전환), GPU Instancing 활성 머티리얼

---

### 베이스 메시 및 출력 경로 요약

| 항목 | 기본 경로 | 설명 |
| :--- | :--- | :--- |
| 공용 베이스 메시 | `Assets/ImpostorSystem/Meshes/Impostor_{8,4,2,1}Slice.asset` | `1. 베이크 > 세부 베이크 설정 > 베이스 메시 재생성` 또는 LOD 빌드 시 자동 생성 |
| 베이크 결과물 | `Assets/ImpostorSystem/Baked/` | AlbedoAlpha / NormalDepthAO / Mask(선택) / SliceBoundsLUT PNG 및 기본 `.mat` |
| LOD 프리팹 | `Assets/ImpostorSystem/Prefabs/<프리팹명>_Impostor.prefab` | 3D LOD + 8/4/2/1-Slice CrossFade `LODGroup` 프리팹 |
| 종별 바운즈 메시 | `Assets/ImpostorSystem/Meshes/Generated/` | 공용 메시 바운즈를 초과하는 종의 전용 메시 `.asset` |
| 단계별 LOD 머티리얼 | `Assets/ImpostorSystem/Materials/Generated/` | 8/4/2/1-Slice 고정 슬라이스 머티리얼 `.mat` |
| 청크 병합 에셋 | `Assets/ImpostorSystem/Chunks/` | 청크별 메시 `.asset` 및 `_Chunk.mat` |

---

## 셰이더 주요 옵션

`Octahedral Impostor/8-Slice` 머티리얼 인스펙터는 전용 커스텀 GUI(`OctahedralImpostor8SliceShaderGUI`)를 제공합니다.

- **Surface**: `Color`, `Alpha Cutoff`, `Alpha To Coverage (MSAA)`, `Smoothness`, `Metallic`, `AO Strength`, `Chunk Color Variation`
- **Translucency**: 역광 산란 강도(`Translucency`), 색상, Power, Distortion
- **Depth**: `Shadow Depth Offset`, 선택적 `Pixel Depth Offset` (`_ENABLE_PDO`) 및 강도
- **Slices**: `Fixed Slice Level` (`0`이면 화면 높이 기반 자동 스냅, `1`/`2`/`4`/`8` 고정 가능), `Min Slice Height (px)`, `Max Slices`, `Chunk Mode`
- **Lighting**: `VRC Light Volumes` (`_USE_LIGHT_VOLUMES`, 기본 켜짐)
- **Chunk Fade**: `Near Fade Start / End (m)`, `Far Fade Start / End (m)`
- **Debug View**: `Off`, `Slice Count`, `Slice Bands`, `Frame Weights`, `Mip Level`
- **배칭 참고**: 셰이더는 `DisableBatching = True`를 사용하므로 Static Batching 대신 **GPU Instancing** 또는 **청크 병합(Chunk Mode)**을 사용하세요.

---

## 라이선스

본 프로젝트는 MIT 라이선스를 따릅니다. 자세한 내용은 [LICENSE](LICENSE) 파일을 참조하세요.
