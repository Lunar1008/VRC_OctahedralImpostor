using System;
using TriInspector;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public enum SilhouetteTopology
    {
        [InspectorName("가로 8 스트립")] Horizontal8Slice,
        [InspectorName("방사형 16 팬")] Radial16Fan
    }

    [Serializable]
    [DeclareBoxGroup("grid", Title = "시점 격자")]
    [DeclareBoxGroup("atlas", Title = "아틀라스 해상도")]
    [DeclareBoxGroup("capture", Title = "캡처 디테일")]
    [DeclareHorizontalGroup("capture/threshold")]
    [DeclareBoxGroup("output", Title = "출력 설정")]
    public struct BakeSettings
    {
        public const int MinGridSize = 2;
        public const int MaxGridSize = 32;
        public const float MinLowerHemisphereAngle = 5f;
        public const float MaxLowerHemisphereAngle = 80f;
        public const float DefaultLowerHemisphereAngle = 35f;
        public const int MinAtlasResolution = 128;
        public const int MaxAtlasResolution = 8192;
        public const int MaxBoundsPaddingPixels = 32;
        public const string DefaultOutputFolder = "Assets/ImpostorSystem/Baked";

        [HideInInspector]
        public SilhouetteTopology topology;

        [Group("grid")]
        [PropertyOrder(0)]
        [Slider(MinGridSize, MaxGridSize)]
        [LabelText("시점 격자 (G x G)")]
        [PropertyTooltip("반구를 G x G 정팔면체 격자로 캡처합니다(2~32, 기본 12). 타일 해상도는 아틀라스 해상도 / G이며 머티리얼 Grid Size에 기록됩니다.")]
        public int gridSize;

        [Group("atlas")]
        [PropertyOrder(10)]
        [Dropdown(nameof(AtlasResolutionOptions))]
        [LabelText("데스크톱 아틀라스")]
        [PropertyTooltip("데스크톱 아틀라스 해상도(1024/2048/4096, 기본 2048)입니다. 뷰당 타일은 이 값 / 격자이며 4096은 VRAM이 4배 늘어납니다.")]
        public int atlasResolution;

        [Group("atlas")]
        [PropertyOrder(30)]
        [ShowIf(nameof(enableQuestOverride))]
        [Dropdown(nameof(QuestResolutionOptions))]
        [LabelText("Quest 아틀라스 상한")]
        [PropertyTooltip("Quest 아틀라스 상한(512/1024/2048, 기본 1024)입니다. Android 최대 텍스처 크기와 ASTC 6x6 압축으로 적용됩니다.")]
        public int questAtlasResolution;

        [Group("capture/threshold")]
        [PropertyOrder(40)]
        [Slider(0.01f, 0.99f)]
        [LabelText("알파 컷")]
        [PropertyTooltip("알파 컷 임계값(0.01~0.99, 기본 0.5)입니다. 캡처 폴백과 머티리얼·텍스처 임포터 컷오프에 함께 반영됩니다.")]
        public float alphaCutoff;

        [Group("capture")]
        [PropertyOrder(50)]
        [Slider(0, 16)]
        [LabelText("바운즈 패딩 (px)")]
        [PropertyTooltip("슬라이스 바운즈 LUT 좌우·상하에 더하는 여유 픽셀(0~16px, 기본 3)입니다. 0이면 필터링으로 실루엣 끝이 잘릴 수 있습니다.")]
        public int boundsPaddingPixels;

        [Group("capture")]
        [PropertyOrder(60)]
        [Slider(0f, 1f)]
        [LabelText("구형 노멀 블렌드")]
        [PropertyTooltip("메시 노멀과 중심 방사형 노멀의 혼합 비율(0~1, 기본 0.35)입니다. 높을수록 수관 음영이 둥글어지고 낮을수록 잎 디테일이 삽니다.")]
        public float sphericalNormalBlend;

        [Group("capture")]
        [PropertyOrder(70)]
        [LabelText("마스크 아틀라스 베이크")]
        [PropertyTooltip("R=스무스니스 배율, G=역광(SSS) 마스크 아틀라스를 함께 굽습니다. 켜면 결과 머티리얼의 마스크 슬롯과 사용 옵션이 자동 설정됩니다.")]
        public bool bakeMaskAtlas;

        [Group("output")]
        [PropertyOrder(80)]
        [ValidateInput(nameof(ValidateOutputFolder))]
        [LabelText("출력 폴더")]
        [PropertyTooltip("Assets 폴더입니다. 결과는 <출력 폴더>/<원본 GUID>/ 아래에 AlbedoAlpha.png, NormalDepthAO.png, Mask.png(선택), SliceBoundsLUT.png, Impostor.mat 고정 이름으로 저장됩니다. 재베이크(프리팹 이름 변경 후 포함) 시 같은 에셋을 갱신해 GUID 참조와 사용자 머티리얼 설정이 유지됩니다.")]
        public string outputFolder;

        [Group("atlas")]
        [PropertyOrder(20)]
        [LabelText("Quest 오버라이드 사용")]
        [PropertyTooltip("Android 임포터 오버라이드 사용 여부입니다(기본 켜짐). 켜면 ASTC 6x6 압축과 Quest 아틀라스 상한이 강제됩니다.")]
        public bool enableQuestOverride;

        [HideInInspector]
        public bool enableLowerHemisphere;

        [HideInInspector]
        public float lowerHemisphereAngle;

        public static BakeSettings Default => new BakeSettings
        {
            gridSize = 12,
            atlasResolution = 2048,
            questAtlasResolution = 1024,
            alphaCutoff = 0.5f,
            boundsPaddingPixels = 3,
            sphericalNormalBlend = 0.35f,
            bakeMaskAtlas = false,
            outputFolder = DefaultOutputFolder,
            enableQuestOverride = true,
            enableLowerHemisphere = false,
            lowerHemisphereAngle = DefaultLowerHemisphereAngle,
        };

        public float EffectiveLowerHemisphereAngle => enableLowerHemisphere
            ? Mathf.Clamp(lowerHemisphereAngle, MinLowerHemisphereAngle, MaxLowerHemisphereAngle)
            : 0f;

        public float LowerHemisphereMinY => ImpostorBakeMath.LowerAngleToMinY(EffectiveLowerHemisphereAngle);

        public int GridCount => Mathf.Clamp(gridSize, MinGridSize, MaxGridSize);

        public int ViewCount
        {
            get
            {
                int grid = GridCount;
                return grid * grid;
            }
        }

        public int TileResolution => Mathf.Max(1, Mathf.Clamp(atlasResolution, MinAtlasResolution, MaxAtlasResolution) / GridCount);

        public int AtlasSize => TileResolution * GridCount;

        public bool IsTilePowerOfTwo
        {
            get
            {
                int tile = TileResolution;
                int clampedAtlas = Mathf.Clamp(atlasResolution, MinAtlasResolution, MaxAtlasResolution);
                return tile > 0 && (tile & (tile - 1)) == 0 && clampedAtlas % GridCount == 0;
            }
        }

        public static string NormalizeOutputFolder(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            return path.Trim().Replace('\\', '/').TrimEnd('/');
        }

        public static bool IsValidOutputFolder(string path)
        {
            string normalized = NormalizeOutputFolder(path);
            if (string.IsNullOrEmpty(normalized))
                return false;

            if (!string.Equals(normalized, "Assets", StringComparison.Ordinal) &&
                !normalized.StartsWith("Assets/", StringComparison.Ordinal))
            {
                return false;
            }

            string[] segments = normalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "..")
                    return false;
            }

            return true;
        }

        public BakeSettings Clamped()
        {
            BakeSettings clamped = this;
            clamped.gridSize = GridCount;
            clamped.atlasResolution = Mathf.Clamp(atlasResolution, MinAtlasResolution, MaxAtlasResolution);
            clamped.questAtlasResolution = Mathf.Clamp(questAtlasResolution, MinAtlasResolution, MaxAtlasResolution);
            clamped.alphaCutoff = Mathf.Clamp01(alphaCutoff);
            clamped.boundsPaddingPixels = Mathf.Clamp(boundsPaddingPixels, 0, MaxBoundsPaddingPixels);
            clamped.sphericalNormalBlend = Mathf.Clamp01(sphericalNormalBlend);
            clamped.lowerHemisphereAngle = Mathf.Clamp(lowerHemisphereAngle, MinLowerHemisphereAngle, MaxLowerHemisphereAngle);
            clamped.outputFolder = IsValidOutputFolder(outputFolder)
                ? NormalizeOutputFolder(outputFolder)
                : DefaultOutputFolder;
            return clamped;
        }

        public void Clamp()
        {
            this = Clamped();
        }

        private static TriDropdownList<int> AtlasResolutionOptions()
        {
            return new TriDropdownList<int>
            {
                { "1024", 1024 },
                { "2048", 2048 },
                { "4096", 4096 },
            };
        }

        private static TriDropdownList<int> QuestResolutionOptions()
        {
            return new TriDropdownList<int>
            {
                { "512", 512 },
                { "1024", 1024 },
                { "2048", 2048 },
            };
        }

        public TriValidationResult ValidateOutputFolder()
        {
            if (string.IsNullOrWhiteSpace(outputFolder))
                return TriValidationResult.Error("출력 폴더를 지정해야 합니다. 예: " + DefaultOutputFolder);

            if (!IsValidOutputFolder(outputFolder))
                return TriValidationResult.Error("Assets 또는 Assets/ 하위 폴더만 사용할 수 있습니다. 상위 경로(..)는 허용되지 않습니다.");

            return TriValidationResult.Valid;
        }
    }

    [Serializable]
    public struct BakeStats
    {
        [ReadOnly]
        [LabelText("실제 불투명 픽셀")]
        [PropertyTooltip("전체 뷰에서 알파 임계값을 넘는 실제 불투명 픽셀 수입니다. 아래 오버드로 배율 계산의 기준 분모입니다.")]
        public float opaquePixels;

        [ReadOnly]
        [LabelText("전체 쿼드 면적")]
        [PropertyTooltip("잘라내기 없는 전체 쿼드 픽셀 면적(뷰 수 x 타일 면적)입니다. 아래 절감률 계산의 기준값입니다.")]
        public float fullQuadPixels;

        [ReadOnly]
        [LabelText("타이트 1-Slice 면적")]
        [PropertyTooltip("뷰마다 패딩을 포함한 1-Slice 좌우·상하 바운즈의 총 픽셀 면적입니다. 런타임 1-Slice 지오메트리와 1:1 대응합니다.")]
        public float tightSlicePixels;

        [ReadOnly]
        [LabelText("8-Slice 총 면적")]
        [PropertyTooltip("8개 슬라이스 각각의 패딩 포함 좌우·상하 바운즈 총 픽셀 면적입니다. 8-Slice 메시 효율을 판단하는 지표입니다.")]
        public float eightSlicePixels;

        [ReadOnly]
        [LabelText("전체 쿼드 오버드로 배율")]
        [PropertyTooltip("전체 쿼드 면적을 실제 불투명 픽셀 수로 나눈 프래그먼트 배율입니다(1.0에 가까울수록 효율적).")]
        public float fullQuadMultiplier;

        [ReadOnly]
        [LabelText("1-Slice 오버드로 배율")]
        [PropertyTooltip("타이트 1-Slice 면적을 실제 불투명 픽셀 수로 나눈 프래그먼트 배율입니다.")]
        public float tightSliceMultiplier;

        [ReadOnly]
        [LabelText("8-Slice 오버드로 배율")]
        [PropertyTooltip("8-Slice 총 면적을 실제 불투명 픽셀 수로 나눈 프래그먼트 배율입니다.")]
        public float eightSliceMultiplier;

        [ReadOnly]
        [LabelText("1-Slice 절감률")]
        [PropertyTooltip("전체 쿼드 대비 1-Slice 면적 절감률입니다. 높을수록 단일 빌보드 오버드로가 적습니다.")]
        public float tightSavings;

        [ReadOnly]
        [LabelText("8-Slice 절감률")]
        [PropertyTooltip("전체 쿼드 대비 8-Slice 면적 절감률입니다. 8-Slice 권장 여부는 아래 1-Slice 대비 증분 절감률(15% 이상) 기준으로 판단합니다.")]
        public float eightSliceSavings;

        [ReadOnly]
        [LabelText("1-Slice 대비 8-Slice 절감률")]
        [PropertyTooltip("타이트 1-Slice 면적 대비 8-Slice의 추가 절감률입니다. 15% 이상이면 8-Slice 사용을 권장합니다.")]
        public float eightOverTightSavings;

        [ReadOnly]
        [LabelText("권장 슬라이스 수")]
        [PropertyTooltip("1-Slice 대비 증분 절감률(15% 기준)에 따른 권장 슬라이스 수입니다(8: 8-Slice, 1: 단일 빌보드).")]
        public int recommendedSliceCount;

        [ReadOnly]
        [LabelText("권장 사항")]
        [PropertyTooltip("면적·오버드로 배율·증분 절감 통계를 바탕으로 생성된 권장 메시 한 줄 요약입니다.")]
        public string recommendation;
    }

    [Serializable]
    public struct BakeResult
    {
        [ReadOnly]
        [LabelText("성공 여부")]
        [PropertyTooltip("베이크 성공 여부입니다. 실패 시 아래 메시지에 원인이 기록되며 기존 결과 에셋은 변경되지 않습니다.")]
        public bool success;

        [ReadOnly]
        [LabelText("결과 메시지")]
        [PropertyTooltip("베이크 결과 요약 또는 실패 원인(렌더러·셰이더 누락, 바운즈 오류 등)입니다.")]
        public string message;

        [ReadOnly]
        [LabelText("프리팹 이름")]
        [PropertyTooltip("베이크 대상 프리팹 이름입니다. 결과 파일 위치는 이름이 아니라 원본 GUID 폴더와 고정 파일명으로 정해집니다.")]
        public string prefabName;

        [ReadOnly]
        [LabelText("원본 GUID")]
        [PropertyTooltip("베이크 대상 프리팹 에셋의 GUID입니다. 결과 하위 폴더 이름이자 재베이크 시 같은 결과를 찾는 식별자입니다.")]
        public string sourceGuid;

        [ReadOnly]
        [LabelText("알베도 아틀라스")]
        [PropertyTooltip("RGB=색, A=알파 마스크 sRGB 아틀라스 경로입니다. 임포터에 알파 테스트 기준값이 함께 기록됩니다.")]
        public string albedoAlphaPath;

        [ReadOnly]
        [LabelText("노멀 아틀라스")]
        [PropertyTooltip("RG=옥타 노멀, B=뎁스(PDO·그림자), A=방사형 AO 선형 아틀라스 경로입니다.")]
        public string normalDepthAoPath;

        [ReadOnly]
        [LabelText("마스크 아틀라스")]
        [PropertyTooltip("R=스무스니스 배율, G=역광(SSS) 선형 아틀라스 경로입니다. 비활성 시 비어 있습니다.")]
        public string maskPath;

        [ReadOnly]
        [LabelText("슬라이스 바운즈 LUT")]
        [PropertyTooltip("슬라이스 좌우·상하 바운즈 LUT(15행: 8/4/2/1-Slice, RGBA 4채널) 경로입니다. 비압축·밉맵 꺼짐·Point 필터로 임포트됩니다.")]
        public string sliceBoundsLutPath;

        [ReadOnly, LabelText("방사형 외곽선")]
        public string radialOutlinePath;

        [ReadOnly]
        [LabelText("결과 머티리얼")]
        [PropertyTooltip("아틀라스·LUT와 베이크 속성이 연결된 결과 머티리얼 경로입니다(GPU Instancing 활성).")]
        public string materialPath;

        [ReadOnly]
        [LabelText("시점 격자")]
        [PropertyTooltip("베이크에 사용된 격자 크기(G x G)입니다. 결과 머티리얼의 Grid Size에 동일하게 기록됩니다.")]
        public int gridSize;

        [ReadOnly]
        [LabelText("하부 캡처 각도 (°)")]
        [PropertyTooltip("수평선 아래로 캡처한 최대 각도(°)입니다. 0이면 상반구만 캡처한 상태입니다.")]
        public float lowerHemisphereAngle;

        [ReadOnly]
        [LabelText("아틀라스 해상도")]
        [PropertyTooltip("생성된 아틀라스의 전체 해상도(px)입니다. 정팔면체 격자로 타일이 배치됩니다.")]
        public int atlasSize;

        [ReadOnly]
        [LabelText("뷰당 타일")]
        [PropertyTooltip("뷰당 타일 한 변 크기(px)입니다. 128px 미만이면 디테일이 뭉개질 수 있습니다.")]
        public int tileSize;

        [ReadOnly]
        [LabelText("뷰 수")]
        [PropertyTooltip("캡처한 총 시점 수(격자 x 격자)입니다. 베이크 시간은 이 값에 비례합니다.")]
        public int viewCount;

        [ReadOnly]
        [LabelText("바운즈 중심")]
        [PropertyTooltip("캡처 바운딩 스피어 중심입니다. 결과 머티리얼의 바운즈 중심 속성에 그대로 기록됩니다.")]
        public Vector3 boundsCenter;

        [ReadOnly]
        [LabelText("바운즈 반경")]
        [PropertyTooltip("마진이 포함된 캡처 바운딩 스피어 반경입니다. 빌보드 크기·뎁스 오프셋·컬링 범위의 기준입니다.")]
        public float radius;

        [ReadOnly]
        [LabelText("빈 공간 절감 통계")]
        [PropertyTooltip("전체 쿼드·1-Slice·8-Slice 면적과 오버드로 배율 통계입니다. 1-Slice 대비 8-Slice 증분 절감률이 15% 이상이면 8-Slice 유지를 권장합니다.")]
        public BakeStats stats;

        [ReadOnly]
        [LabelText("소요 시간")]
        [PropertyTooltip("베이크 실측 소요 시간(초)입니다. 격자 크기의 제곱과 아틀라스 해상도에 비례합니다.")]
        public double durationSeconds;

        public static BakeResult Failure(string message) => new BakeResult
        {
            success = false,
            message = message,
        };
    }

    [Serializable]
    public struct CaptureBasis
    {
        public Vector3 forward;
        public Vector3 refUp;
        public Vector3 right;
        public Vector3 up;
        public Quaternion rotation;
    }

    public static class ImpostorBakeMath
    {
        public static float LowerAngleToMinY(float lowerAngleDegrees)
        {
            float clamped = Mathf.Clamp(lowerAngleDegrees, 0f, BakeSettings.MaxLowerHemisphereAngle);
            return clamped > 1e-4f ? -Mathf.Sin(clamped * Mathf.Deg2Rad) : 0f;
        }

        public static Vector3 DecodeHemiOct(Vector2 uv, float minY = 0f)
        {
            Vector2 oct = uv * 2f - Vector2.one;
            float px = 0.5f * (oct.x + oct.y);
            float pz = 0.5f * (oct.x - oct.y);
            float py = Mathf.Max(0f, 1f - Mathf.Abs(px) - Mathf.Abs(pz));
            Vector3 d0 = new Vector3(px, py, pz).normalized;

            if (minY >= -1e-6f)
                return d0;

            float y = Mathf.Lerp(minY, 1f, d0.y);
            float scale = Mathf.Sqrt(Mathf.Max(0f, (1f - minY) * (1f + y) / Mathf.Max(1f + d0.y, 1e-6f)));
            return new Vector3(d0.x * scale, y, d0.z * scale).normalized;
        }

        public static Vector2 GetViewUv(int viewIndex, int gridSize)
        {
            int grid = Mathf.Max(1, gridSize);
            int x = viewIndex % grid;
            int y = viewIndex / grid;
            return new Vector2((x + 0.5f) / grid, (y + 0.5f) / grid);
        }

        public static Vector3 GetViewDirection(int viewIndex, int gridSize, float minY = 0f) =>
            DecodeHemiOct(GetViewUv(viewIndex, gridSize), minY);

        public static CaptureBasis ComputeCaptureBasis(Vector3 direction)
        {
            Vector3 dir = direction.normalized;
            var basis = new CaptureBasis
            {
                forward = -dir,
                refUp = Mathf.Abs(dir.y) > 0.999f ? Vector3.forward : Vector3.up,
            };
            basis.right = Vector3.Cross(basis.refUp, basis.forward).normalized;
            basis.up = Vector3.Cross(basis.forward, basis.right);
            basis.rotation = Quaternion.LookRotation(basis.forward, basis.refUp);
            return basis;
        }
    }
}
