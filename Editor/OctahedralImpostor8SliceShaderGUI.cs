using System;
using System.Linq;
using TriInspector;
using TriInspector.Utilities;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public class OctahedralImpostor8SliceShaderGUI : ShaderGUI
    {
        private const string MaskAtlasKeyword = "_USE_MASK_ATLAS";
        private const string AlphaToCoverageKeyword = "_ALPHA_TO_COVERAGE";
        private const string PdoKeyword = "_ENABLE_PDO";
        private const string LightVolumesKeyword = "_USE_LIGHT_VOLUMES";
        private const string ChunkModeKeyword = "_CHUNK_MODE";
        private const string DebugViewKeyword = "_IMPOSTOR_DEBUG_VIEW";

        private const float BarHeight = 22f;
        private const float TabHeight = 22f;
        private const float SectionSpacing = 4f;
        private const float HeaderHorizontalInset = 6f;
        private const float HeaderVerticalInset = 2f;

        private static readonly GUIContent[] TabContents =
        {
            new GUIContent(
                "아틀라스·표면",
                "베이크 아틀라스·격자·바운즈와 색상·PBR 설정입니다. 아틀라스와 바운즈는 베이크 값을 유지하세요."),
            new GUIContent(
                "라이팅·역광·깊이",
                "역광(SSS), 그림자·PDO 깊이, 간접광 설정입니다. 모바일·Quest에서는 PDO와 역광을 먼저 줄이세요."),
            new GUIContent(
                "분할·청크·페이드",
                "슬라이스 분할, 청크 모드, 거리 디더 페이드 설정입니다. 슬라이스를 줄이면 회전이 거칠어지는 대신 비용이 감소합니다."),
        };

        private static GUIStyle _cardStyle;
        private static GUIStyle _cardBodyStyle;

        private static GUIStyle CardStyle
        {
            get { return _cardStyle ?? (_cardStyle = CreateCardStyle(TriEditorStyles.Box)); }
        }

        private static GUIStyle CardBodyStyle
        {
            get { return _cardBodyStyle ?? (_cardBodyStyle = CreateCardStyle(TriEditorStyles.ContentBox)); }
        }

        private static GUIStyle CreateCardStyle(GUIStyle source)
        {
            return new GUIStyle(source)
            {
                padding = new RectOffset(8, 8, 6, 8),
            };
        }

        private MaterialProperty albedoAlphaAtlas;
        private MaterialProperty normalDepthAoAtlas;
        private MaterialProperty useMaskAtlas;
        private MaterialProperty maskAtlas;
        private MaterialProperty sliceBoundsLut;
        private MaterialProperty radialOutline;
        private MaterialProperty gridSize;
        private MaterialProperty lowerHemisphereAngle;
        private MaterialProperty impostorRadius;
        private MaterialProperty boundsCenter;

        private MaterialProperty impostorBoundsCenter;
        private MaterialProperty bakeAlphaCutoff;
        private MaterialProperty bakeSphericalNormalBlend;

        private MaterialProperty color;
        private MaterialProperty cutoff;
        private MaterialProperty alphaToCoverage;
        private MaterialProperty smoothness;
        private MaterialProperty metallic;
        private MaterialProperty aoStrength;
        private MaterialProperty colorVariation;

        private MaterialProperty translucency;
        private MaterialProperty translucencyColor;
        private MaterialProperty translucencyPower;
        private MaterialProperty translucencyDistortion;

        private MaterialProperty shadowDepthOffset;
        private MaterialProperty enablePdo;
        private MaterialProperty pdoStrength;

        private MaterialProperty fixedSliceLevel;
        private MaterialProperty sliceMinPx;
        private MaterialProperty maxSlices;

        private MaterialProperty useLightVolumes;

        private MaterialProperty chunkMode;
        private MaterialProperty fadeStartDist;
        private MaterialProperty fadeEndDist;
        private MaterialProperty farFadeStartDist;
        private MaterialProperty farFadeEndDist;
        private MaterialProperty debugView;

        private int activeTab;
        private bool showBakeInfo;
        private bool showRenderState = true;

        private static readonly GUIContent HeaderLabel = new GUIContent(
            "Octahedral 8-Slice Impostor",
            "정팔면체 임포스터 아틀라스를 빌보드에 재구성합니다. 격자·바운즈는 베이크 값과 짝이므로 임의로 바꾸지 마세요.");

        private static readonly GUIContent AtlasSectionLabel = new GUIContent(
            "아틀라스 및 LUT",
            "베이크 산출물과 시점 격자·바운즈입니다. 알베도는 sRGB, 노멀·마스크·LUT는 Linear 임포트를 유지하세요.");

        private static readonly GUIContent AlbedoAlphaAtlasLabel = new GUIContent(
            "Albedo (RGB) Alpha (A) Atlas",
            "RGB=알베도 색, A=알파 컷 마스크 아틀라스입니다. sRGB 임포트와 Alpha Cutoff를 맞춰야 LOD0 실루엣과 일치합니다.");

        private static readonly GUIContent NormalDepthAoAtlasLabel = new GUIContent(
            "Oct Normal (RG) Depth (B) AO (A) Atlas",
            "RG=정팔면체 노멀, B=뎁스(PDO·그림자), A=방사형 AO입니다. 반드시 Linear로 임포트하세요.");

        private static readonly GUIContent UseMaskAtlasLabel = new GUIContent(
            "Use Mask Atlas",
            "마스크 아틀라스(R=스무스니스, G=역광) 샘플링 여부입니다. 끄면 텍스처 샘플링을 1회 줄입니다.");

        private static readonly GUIContent MaskAtlasLabel = new GUIContent(
            "Mask Atlas (R Smoothness, G Translucency)",
            "R=스무스니스 배율, G=역광(SSS) 마스크인 Linear 아틀라스입니다. Use Mask Atlas가 켜져야 적용됩니다.");

        private static readonly GUIContent SliceBoundsLutLabel = new GUIContent(
            "Slice Bounds LUT",
            "슬라이스별 좌우·상하 바운즈 15행 LUT로 빈 영역 오버드로를 제거합니다. Linear·비압축·밉맵 끔·Point/Clamp가 필수입니다.");

        private static readonly GUIContent GridSizeLabel = new GUIContent(
            "Grid Size",
            "베이크 시점 격자 크기(G)입니다. 베이크 값과 다르면 시점이 어긋나므로 유지하세요.");

        private static readonly GUIContent LowerHemisphereAngleLabel = new GUIContent(
            "Lower Hemisphere Angle (deg)",
            "수평선 아래로 캡처한 최대 각도(°)입니다. 베이크 값과 다르면 시점이 어긋나므로 유지하세요.");

        private static readonly GUIContent ImpostorRadiusLabel = new GUIContent(
            "Impostor Radius",
            "캡처 바운즈 반경입니다. 빌보드 크기·PDO·컬링 기준이므로 베이크 값과 다르면 크기와 뎁스가 어긋납니다.");

        private static readonly GUIContent BoundsCenterLabel = new GUIContent(
            "Bounds Center",
            "캡처 바운즈 중심입니다. 빌보드·노멀·뎁스 기준점이므로 베이크 값과 다르면 위치와 지면 접지가 어긋납니다.");

        private static readonly GUIContent ImpostorBoundsCenterLabel = new GUIContent(
            "Bake Bounds Center",
            "베이크 바운즈 중심의 참고용 기록입니다. 실제 렌더에는 Bounds Center만 사용됩니다.");

        private static readonly GUIContent BakeAlphaCutoffLabel = new GUIContent(
            "Bake Alpha Cutoff",
            "베이크 알파 컷 기록 사본입니다. 실제 컷은 Alpha Cutoff가 적용하며 둘이 다르면 LOD0 전환 시 실루엣이 튑니다.");

        private static readonly GUIContent BakeSphericalNormalBlendLabel = new GUIContent(
            "Bake Spherical Normal Blend",
            "베이크 시 혼합한 구형 노멀 비율의 참고 기록입니다. 음영을 바꾸려면 값을 조정해 다시 구워야 합니다.");

        private static readonly GUIContent SurfaceSectionLabel = new GUIContent(
            "기본 색상/표면",
            "알베도 색조, 알파 컷, PBR 표면 파라미터입니다. 같은 아틀라스를 재사용할 때는 Color와 Chunk Color Variation만 바꾸세요.");

        private static readonly GUIContent ColorLabel = new GUIContent(
            "Color",
            "알베도에 곱해지는 색조입니다. 알파도 컷 판정에 곱해져 1 미만이면 실루엣 가장자리가 얇아집니다.");

        private static readonly GUIContent CutoffLabel = new GUIContent(
            "Alpha Cutoff",
            "LOD0와 맞출 알파 컷 임계값입니다. 높이면 오버드로는 줄지만 구멍이 생기고, 낮추면 Early-Z 이득이 줄어듭니다.");

        private static readonly GUIContent AlphaToCoverageLabel = new GUIContent(
            "Alpha To Coverage",
            "MSAA 4x 이상 환경에서 알파 컷 가장자리를 부드럽게 안티앨리어싱합니다. MSAA 미사용 시 일반 알파 컷과 동일합니다.");

        private static readonly GUIContent SmoothnessLabel = new GUIContent(
            "Smoothness",
            "스펙큘러 광택(0~1)입니다. 마스크 사용 시 R이 곱해지며, 나무는 0.1~0.3이 자연스럽고 높으면 하이라이트가 번집니다.");

        private static readonly GUIContent MetallicLabel = new GUIContent(
            "Metallic",
            "금속도(0~1)로 나무·잎은 0을 유지하세요. 높이면 디퓨즈가 줄고 저해상도 환경 반사가 과해져 이질감이 커집니다.");

        private static readonly GUIContent AoStrengthLabel = new GUIContent(
            "AO Strength",
            "아틀라스 A 채널(방사형 AO)의 간접광 감쇠 강도(0~1)입니다. 직사광은 유지되며, 낮 장면 기준 0.7~1.0을 권장합니다.");

        private static readonly GUIContent ColorVariationLabel = new GUIContent(
            "Chunk Color Variation",
            "청크 병합 시 나무별 색 변화 강도(0~1)입니다. 0.15 전후가 자연스러우며 일반 배치에서는 효과가 없습니다.");

        private static readonly GUIContent TranslucencySectionLabel = new GUIContent(
            "역광(SSS)",
            "뷰-광원 각도와 노멀 왜곡으로 잎 투과광을 근사합니다. ForwardAdd 점광원에도 적용되며 과장 시 평면감이 드러납니다.");

        private static readonly GUIContent TranslucencyLabel = new GUIContent(
            "Translucency",
            "역광 세기입니다. 마스크 G 채널과 Udon 전역 배율이 곱해지며, 나무 기준 0.4~0.6이 자연스럽습니다.");

        private static readonly GUIContent TranslucencyColorLabel = new GUIContent(
            "Translucency Color",
            "역광 투과 색입니다. 노랑·연두 계열이 잎에 자연스럽고, 역광 세기가 클수록 색 영향도 함께 커집니다.");

        private static readonly GUIContent TranslucencyPowerLabel = new GUIContent(
            "Translucency Power",
            "역광 감쇠 지수(1~32)입니다. 클수록 태양 정반대에 집중돼 두꺼운 잎 느낌, 작을수록 넓게 퍼집니다(권장 3~6).");

        private static readonly GUIContent TranslucencyDistortionLabel = new GUIContent(
            "Translucency Distortion",
            "역광 노멀 왜곡 강도(0~1)입니다. 0.3~0.5면 빛이 자연스럽게 퍼지고, 1에 가까우면 노멀이 뭉개집니다.");

        private static readonly GUIContent DepthSectionLabel = new GUIContent(
            "그림자 및 깊이(PDO)",
            "빌보드에 입체 뎁스를 부여해 그림자·교차 정렬을 개선합니다. 뎁스 직접 출력으로 픽셀 비용과 Early-Z에 영향을 줍니다.");

        private static readonly GUIContent ShadowDepthOffsetLabel = new GUIContent(
            "Shadow Depth Offset",
            "그림자 패스 뎁스 오프셋 배율(0~2)입니다. 클수록 자기 그림자가 깊어지며 라이트 그림자 맵에만 적용됩니다(Udon 대체 가능).");

        private static readonly GUIContent EnablePdoLabel = new GUIContent(
            "Pixel Depth Offset",
            "B 채널 뎁스로 입체 정렬을 개선합니다. 모바일·Quest는 Early-Z가 꺼지므로 비활성화를 권장합니다.");

        private static readonly GUIContent PdoStrengthLabel = new GUIContent(
            "Pixel Depth Offset Strength",
            "PDO 뎁스 이동 배율(0~2)입니다. 1이 실제 뎁스이며 Udon 전역 배율과 곱해집니다.");

        private static readonly GUIContent SlicesSectionLabel = new GUIContent(
            "8-Slice 분할 및 청크/LOD",
            "화면 크기별 슬라이스 분할과 청크 배칭 설정입니다. 슬라이스를 줄이면 비용이 감소하는 대신 시점 회전이 거칠어집니다.");

        private static readonly GUIContent FixedSliceLevelLabel = new GUIContent(
            "Fixed Slice Level (0 = Screen Size, 1, 2, 4, 8)",
            "슬라이스 수 강제 고정(0=화면 크기 자동, 1/2/4/8)입니다. 메시 슬라이스 수가 상한이며 보통 0을 권장합니다.");

        private static readonly GUIContent SliceMinPxLabel = new GUIContent(
            "Min Slice Height (px)",
            "자동 슬라이스 선택 최소 높이(px)입니다. 클수록 원거리에서 빨리 단순화돼 비용이 줄어듭니다(기본 8).");

        private static readonly GUIContent MaxSlicesLabel = new GUIContent(
            "Max Slices (1, 2, 4, 8)",
            "허용 최대 슬라이스 수(1/2/4/8)입니다. 메시 상한과 작은 값이 적용되며 Udon 전역으로 런타임 하향할 수 있습니다.");

        private static readonly GUIContent ChunkModeLabel = new GUIContent(
            "Chunk Mode",
            "인스턴스 데이터를 정점에 담아 청크 단위로 렌더링합니다. 청크 병합 메시에만 켜세요.");

        private static readonly GUIContent LightingSectionLabel = new GUIContent(
            "라이팅",
            "간접광 평가 방식입니다. VRC Light Volumes로 공간 간접광을 쓰거나 일반 라이트맵·SH9로 폴백합니다.");

        private static readonly GUIContent FadeSectionLabel = new GUIContent(
            "거리 페이드",
            "카메라 거리 기반 디더 페이드입니다. LODGroup CrossFade와 동시에 쓰면 이중으로 흐려질 수 있습니다.");

        private static readonly GUIContent UseLightVolumesLabel = new GUIContent(
            "VRC Light Volumes",
            "VRC Light Volumes(L1 SH)로 간접광을 평가합니다. 미사용 월드는 끄면 SH9로 폴백합니다.");

        private static readonly GUIContent FadeStartDistLabel = new GUIContent(
            "Near Fade Start (m)",
            "근거리 디더 페이드 시작 거리(m)입니다. End > Start일 때만 동작하며 LODGroup 사용 시 0을 유지하세요.");

        private static readonly GUIContent FadeEndDistLabel = new GUIContent(
            "Near Fade End (m)",
            "페이드가 끝나 완전 불투명해지는 거리(m)입니다. Start 이하이면 비활성화되며 VR은 0.5m 이내 구간을 권장합니다.");

        private static readonly GUIContent FarFadeStartDistLabel = new GUIContent(
            "Far Fade Start (m)",
            "Mode B 원거리 디더 페이드 아웃 시작 거리(m)입니다. End > Start일 때 활성화되며 0이면 꺼집니다.");

        private static readonly GUIContent FarFadeEndDistLabel = new GUIContent(
            "Far Fade End (m)",
            "Mode B 원거리 페이드 완료 거리(m)입니다. End > Start일 때 활성화되며 초과 시 정점 단계에서 컬링됩니다.");

        private static readonly GUIContent DebugSectionLabel = new GUIContent(
            "디버그 시각화",
            "슬라이스 수·밴드·프레임 가중치·밉맵 레벨을 색상으로 확인합니다. 배포 전 '꺼짐 (일반 렌더)'으로 되돌리세요.");

        private static readonly GUIContent DebugViewLabel = new GUIContent(
            "디버그 뷰 모드",
            "임포스터 내부 동작을 시각화하는 디버그 출력 모드입니다.");

        private static readonly GUIContent[] DebugViewOptions =
        {
            new GUIContent("꺼짐 (일반 렌더)"),
            new GUIContent("활성 슬라이스 수 (8/4/2/1)"),
            new GUIContent("슬라이스 밴드·경계"),
            new GUIContent("3-프레임 가중치 (RGB)"),
            new GUIContent("밉맵 레벨"),
        };

        private static readonly GUIContent BakeInfoSectionLabel = new GUIContent(
            "베이크 정보",
            "베이크 시 기록된 참고용 사본입니다. 실제 렌더에는 쓰이지 않으므로 위 속성 수정이나 재베이크가 필요합니다.");

        private static readonly GUIContent RenderSectionLabel = new GUIContent(
            "렌더 상태",
            "GPU Instancing과 Render Queue(AlphaTest) 설정입니다. 인스턴싱 시 같은 머티리얼 임포스터를 일괄 드로우합니다.");

        private static readonly GUIContent BatchingNoteLabel = new GUIContent(
            "GPU Instancing과 Static Batching은 배타적입니다. VRChat ShadowCaster 제약에는 청크 병합 + Chunk Mode를 권장합니다.");

        private static readonly GUIContent RadialHeaderLabel = new GUIContent(
            "Octahedral Radial 16-Fan Impostor",
            "정팔면체 임포스터 아틀라스를 방사형 팬에 재구성합니다. 격자·바운즈는 베이크 값과 짝이므로 임의로 바꾸지 마세요.");

        private static readonly GUIContent TopologyLabel = new GUIContent(
            "실루엣 방식",
            "베이크에 기록된 방식입니다. 바꾸려면 Impostor Studio에서 다시 베이크하세요.");

        private static readonly GUIContent RadialOutlineLabel = new GUIContent(
            "Radial Outline",
            "시점별 팬 외곽 범위 데이터입니다. 베이크 결과이므로 수정하지 마세요.");

        private static readonly GUIContent FanSlicesSectionLabel = new GUIContent(
            "방사형 팬 분할 및 청크/LOD",
            "화면 크기별 팬 단계와 청크 배칭 설정입니다. 단계를 줄이면 비용이 줄고 외곽이 거칠어집니다.");

        private static readonly GUIContent FixedFanLevelLabel = new GUIContent(
            "Fixed Fan Level (0 = Screen Size, 1, 2, 4, 8)",
            "팬 단계 고정값입니다. 8=16팬, 4=8팬, 2=4팬, 1=단일 쿼드이며 보통 0을 권장합니다.");

        private static readonly GUIContent FanMinPxLabel = new GUIContent(
            "Min Fan Step Height (px)",
            "자동 단계 선택 기준 높이(px)입니다. 클수록 원거리에서 빨리 단순화됩니다(기본 8).");

        private static readonly GUIContent MaxFanLevelLabel = new GUIContent(
            "Max Fan Level (1, 2, 4, 8)",
            "허용 최대 단계입니다. 8=16팬, 4=8팬, 2=4팬, 1=단일 쿼드입니다.");

        private static readonly GUIContent[] FanDebugViewOptions =
        {
            DebugViewOptions[0],
            new GUIContent("활성 단계 (16/8/4팬·쿼드)"),
            new GUIContent("슬라이스 밴드 (스트립 전용)"),
            DebugViewOptions[3],
            DebugViewOptions[4],
        };

        private bool radialTopology;
        private string topologyText;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            FindProperties(properties);
            ReadTopology(materialEditor);

            EditorGUILayout.LabelField(radialTopology ? RadialHeaderLabel : HeaderLabel, EditorStyles.boldLabel);
            EditorGUILayout.Space(SectionSpacing);

            DrawTabBar();

            GUILayout.BeginVertical(CardStyle);
            switch (activeTab)
            {
                case 0:
                    DrawAtlasSection(materialEditor);
                    DrawSurfaceSection(materialEditor);
                    break;
                case 1:
                    DrawTranslucencySection(materialEditor);
                    DrawDepthSection(materialEditor);
                    DrawLightingSection(materialEditor);
                    break;
                default:
                    DrawSlicesSection(materialEditor);
                    DrawFadeSection(materialEditor);
                    DrawDebugSection(materialEditor);
                    break;
            }
            GUILayout.EndVertical();

            EditorGUILayout.Space(SectionSpacing);

            showBakeInfo = DrawCollapsibleBox(showBakeInfo, BakeInfoSectionLabel,
                () => DrawBakeInfoContent(materialEditor));

            EditorGUILayout.Space(SectionSpacing);

            showRenderState = DrawCollapsibleBox(showRenderState, RenderSectionLabel,
                () => DrawRenderStateContent(materialEditor));
        }

        private void ReadTopology(MaterialEditor materialEditor)
        {
            var topologies = materialEditor.targets
                .OfType<Material>()
                .Select(ImpostorMaterialContract.GetBakedTopology)
                .Distinct()
                .ToArray();
            radialTopology = topologies.Length == 1 && topologies[0] == SilhouetteTopology.Radial16Fan;
            topologyText = topologies.Length == 1 ? StudioText.Name(topologies[0]) : "혼합";
        }

        private void DrawTabBar()
        {
            Rect tabRect = EditorGUILayout.GetControlRect(false, TabHeight);
            tabRect.width /= TabContents.Length;

            for (int i = 0; i < TabContents.Length; i++)
            {
                GUIStyle style = i == 0
                    ? TriEditorStyles.TabFirst
                    : i == TabContents.Length - 1
                        ? TriEditorStyles.TabLast
                        : TriEditorStyles.TabMiddle;

                if (GUI.Toggle(tabRect, activeTab == i, TabContents[i], style))
                {
                    activeTab = i;
                }

                tabRect.x += tabRect.width;
            }
        }

        private static bool DrawCollapsibleBox(bool expanded, GUIContent header, Action drawContent)
        {
            Rect headerRect = EditorGUILayout.GetControlRect(false, BarHeight);
            TriEditorGUI.DrawBox(headerRect, TriEditorStyles.TabOnlyOne);

            var labelRect = new Rect(headerRect)
            {
                xMin = headerRect.xMin + HeaderHorizontalInset,
                xMax = headerRect.xMax - HeaderHorizontalInset,
                yMin = headerRect.yMin + HeaderVerticalInset,
                yMax = headerRect.yMax - HeaderVerticalInset,
            };

            expanded = EditorGUI.Foldout(labelRect, expanded, header, true);

            if (!expanded)
            {
                return false;
            }

            GUILayout.BeginVertical(CardBodyStyle);
            drawContent();
            GUILayout.EndVertical();

            return true;
        }

        private void FindProperties(MaterialProperty[] properties)
        {
            albedoAlphaAtlas = FindProperty("_AlbedoAlphaAtlas", properties, false);
            normalDepthAoAtlas = FindProperty("_NormalDepthAOAtlas", properties, false);
            useMaskAtlas = FindProperty("_UseMaskAtlas", properties, false);
            maskAtlas = FindProperty("_MaskAtlas", properties, false);
            sliceBoundsLut = FindProperty("_SliceBoundsLUT", properties, false);
            radialOutline = FindProperty("_RadialOutline", properties, false);
            gridSize = FindProperty("_GridSize", properties, false);
            lowerHemisphereAngle = FindProperty("_LowerHemisphereAngle", properties, false);
            impostorRadius = FindProperty("_ImpostorRadius", properties, false);
            boundsCenter = FindProperty("_BoundsCenter", properties, false);

            impostorBoundsCenter = FindProperty("_ImpostorBoundsCenter", properties, false);
            bakeAlphaCutoff = FindProperty("_AlphaCutoff", properties, false);
            bakeSphericalNormalBlend = FindProperty("_SphericalNormalBlend", properties, false);

            color = FindProperty("_Color", properties, false);
            cutoff = FindProperty("_Cutoff", properties, false);
            alphaToCoverage = FindProperty("_AlphaToCoverage", properties, false);
            smoothness = FindProperty("_Smoothness", properties, false);
            metallic = FindProperty("_Metallic", properties, false);
            aoStrength = FindProperty("_AOStrength", properties, false);
            colorVariation = FindProperty("_ColorVariation", properties, false);

            translucency = FindProperty("_Translucency", properties, false);
            translucencyColor = FindProperty("_TranslucencyColor", properties, false);
            translucencyPower = FindProperty("_TranslucencyPower", properties, false);
            translucencyDistortion = FindProperty("_TranslucencyDistortion", properties, false);

            shadowDepthOffset = FindProperty("_ShadowDepthOffset", properties, false);
            enablePdo = FindProperty("_EnablePdo", properties, false);
            pdoStrength = FindProperty("_PdoStrength", properties, false);

            fixedSliceLevel = FindProperty("_FixedSliceLevel", properties, false);
            sliceMinPx = FindProperty("_SliceMinPx", properties, false);
            maxSlices = FindProperty("_MaxSlices", properties, false);

            useLightVolumes = FindProperty("_UseLightVolumes", properties, false);

            chunkMode = FindProperty("_ChunkMode", properties, false);
            fadeStartDist = FindProperty("_FadeStartDist", properties, false);
            fadeEndDist = FindProperty("_FadeEndDist", properties, false);
            farFadeStartDist = FindProperty("_FarFadeStartDist", properties, false);
            farFadeEndDist = FindProperty("_FarFadeEndDist", properties, false);
            debugView = FindProperty("_DebugView", properties, false);
        }

        private void DrawAtlasSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(AtlasSectionLabel, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(TopologyLabel, new GUIContent(topologyText));
            DrawTexture(materialEditor, albedoAlphaAtlas, AlbedoAlphaAtlasLabel);
            DrawTexture(materialEditor, normalDepthAoAtlas, NormalDepthAoAtlasLabel);
            DrawKeywordToggle(materialEditor, useMaskAtlas, UseMaskAtlasLabel, MaskAtlasKeyword);
            using (new EditorGUI.DisabledScope(!IsToggleOn(useMaskAtlas)))
            {
                DrawTexture(materialEditor, maskAtlas, MaskAtlasLabel);
            }

            if (radialTopology)
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    DrawTexture(materialEditor, radialOutline, RadialOutlineLabel);
                }
            }
            else
            {
                DrawTexture(materialEditor, sliceBoundsLut, SliceBoundsLutLabel);
            }

            DrawProp(materialEditor, gridSize, GridSizeLabel);
            DrawProp(materialEditor, lowerHemisphereAngle, LowerHemisphereAngleLabel);
            DrawProp(materialEditor, impostorRadius, ImpostorRadiusLabel);
            DrawProp(materialEditor, boundsCenter, BoundsCenterLabel);
        }

        private void DrawSurfaceSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(SurfaceSectionLabel, EditorStyles.boldLabel);
            DrawProp(materialEditor, color, ColorLabel);
            DrawProp(materialEditor, cutoff, CutoffLabel);
            DrawKeywordToggle(materialEditor, alphaToCoverage, AlphaToCoverageLabel, AlphaToCoverageKeyword);
            DrawProp(materialEditor, smoothness, SmoothnessLabel);
            DrawProp(materialEditor, metallic, MetallicLabel);
            DrawProp(materialEditor, aoStrength, AoStrengthLabel);
            DrawProp(materialEditor, colorVariation, ColorVariationLabel);
        }

        private void DrawTranslucencySection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(TranslucencySectionLabel, EditorStyles.boldLabel);
            DrawProp(materialEditor, translucency, TranslucencyLabel);
            DrawProp(materialEditor, translucencyColor, TranslucencyColorLabel);
            DrawProp(materialEditor, translucencyPower, TranslucencyPowerLabel);
            DrawProp(materialEditor, translucencyDistortion, TranslucencyDistortionLabel);
        }

        private void DrawDepthSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(DepthSectionLabel, EditorStyles.boldLabel);
            DrawProp(materialEditor, shadowDepthOffset, ShadowDepthOffsetLabel);
            DrawKeywordToggle(materialEditor, enablePdo, EnablePdoLabel, PdoKeyword);
            using (new EditorGUI.DisabledScope(!IsToggleOn(enablePdo)))
            {
                DrawProp(materialEditor, pdoStrength, PdoStrengthLabel);
            }
        }

        private void DrawSlicesSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(radialTopology ? FanSlicesSectionLabel : SlicesSectionLabel, EditorStyles.boldLabel);
            DrawProp(materialEditor, fixedSliceLevel, radialTopology ? FixedFanLevelLabel : FixedSliceLevelLabel);
            DrawProp(materialEditor, sliceMinPx, radialTopology ? FanMinPxLabel : SliceMinPxLabel);
            DrawProp(materialEditor, maxSlices, radialTopology ? MaxFanLevelLabel : MaxSlicesLabel);
            DrawKeywordToggle(materialEditor, chunkMode, ChunkModeLabel, ChunkModeKeyword);
        }

        private void DrawLightingSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(LightingSectionLabel, EditorStyles.boldLabel);
            DrawKeywordToggle(materialEditor, useLightVolumes, UseLightVolumesLabel, LightVolumesKeyword);
        }

        private void DrawFadeSection(MaterialEditor materialEditor)
        {
            EditorGUILayout.LabelField(FadeSectionLabel, EditorStyles.boldLabel);
            DrawProp(materialEditor, fadeStartDist, FadeStartDistLabel);
            DrawProp(materialEditor, fadeEndDist, FadeEndDistLabel);
            DrawProp(materialEditor, farFadeStartDist, FarFadeStartDistLabel);
            DrawProp(materialEditor, farFadeEndDist, FarFadeEndDistLabel);
        }

        private void DrawDebugSection(MaterialEditor materialEditor)
        {
            if (debugView == null)
                return;

            EditorGUILayout.LabelField(DebugSectionLabel, EditorStyles.boldLabel);
            DrawDebugViewPopup(materialEditor, debugView, DebugViewLabel,
                radialTopology ? FanDebugViewOptions : DebugViewOptions, DebugViewKeyword);
        }

        private void DrawBakeInfoContent(MaterialEditor materialEditor)
        {
            DrawProp(materialEditor, impostorBoundsCenter, ImpostorBoundsCenterLabel);
            DrawProp(materialEditor, bakeAlphaCutoff, BakeAlphaCutoffLabel);
            DrawProp(materialEditor, bakeSphericalNormalBlend, BakeSphericalNormalBlendLabel);
        }

        private void DrawRenderStateContent(MaterialEditor materialEditor)
        {
            materialEditor.EnableInstancingField();
            materialEditor.RenderQueueField();
            EditorGUILayout.HelpBox(BatchingNoteLabel.text + "\n" + BatchingNoteLabel.tooltip, MessageType.None);
        }

        private static void DrawProp(MaterialEditor materialEditor, MaterialProperty property, GUIContent label)
        {
            if (property == null)
                return;

            EditorGUI.showMixedValue = property.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            switch (property.type)
            {
                case MaterialProperty.PropType.Range:
                {
                    float v = EditorGUILayout.Slider(label, property.floatValue, property.rangeLimits.x, property.rangeLimits.y);
                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo(label.text);
                        property.floatValue = v;
                    }
                    break;
                }
                case MaterialProperty.PropType.Float:
                {
                    float v = EditorGUILayout.FloatField(label, property.floatValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo(label.text);
                        property.floatValue = v;
                    }
                    break;
                }
                case MaterialProperty.PropType.Color:
                {
                    bool hdr = (property.flags & MaterialProperty.PropFlags.HDR) != 0;
                    Color c = EditorGUILayout.ColorField(label, property.colorValue, true, true, hdr);
                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo(label.text);
                        property.colorValue = c;
                    }
                    break;
                }
                case MaterialProperty.PropType.Vector:
                {
                    Vector4 v = EditorGUILayout.Vector4Field(label, property.vectorValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo(label.text);
                        property.vectorValue = v;
                    }
                    break;
                }
                default:
                    EditorGUI.EndChangeCheck();
                    materialEditor.ShaderProperty(property, label);
                    break;
            }
            EditorGUI.showMixedValue = false;
        }

        private static void DrawTexture(MaterialEditor materialEditor, MaterialProperty property, GUIContent label)
        {
            if (property == null)
                return;

            materialEditor.TexturePropertySingleLine(label, property);
        }

        // A missing or mixed toggle keeps the dependent control editable instead of hiding or locking it.
        private static bool IsToggleOn(MaterialProperty property)
        {
            return property == null || property.hasMixedValue || property.floatValue > 0.5f;
        }

        private static void DrawKeywordToggle(MaterialEditor materialEditor, MaterialProperty property, GUIContent label, string keyword)
        {
            if (property == null)
                return;

            EditorGUI.showMixedValue = property.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.Toggle(label, property.floatValue > 0.5f);
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = false;
            if (!changed)
                return;

            materialEditor.RegisterPropertyChangeUndo(label.text);
            property.floatValue = enabled ? 1f : 0f;
            UnityEngine.Object[] targets = property.targets;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!(targets[i] is Material material))
                    continue;

                if (enabled)
                    material.EnableKeyword(keyword);
                else
                    material.DisableKeyword(keyword);
            }
        }

        private static void DrawDebugViewPopup(
            MaterialEditor materialEditor,
            MaterialProperty property,
            GUIContent label,
            GUIContent[] options,
            string keyword)
        {
            if (property == null)
                return;

            int currentIndex = Mathf.Clamp(Mathf.RoundToInt(property.floatValue), 0, options.Length - 1);
            EditorGUI.showMixedValue = property.hasMixedValue;
            EditorGUI.BeginChangeCheck();
            int nextIndex = EditorGUILayout.Popup(label, currentIndex, options);
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = false;
            if (!changed)
                return;

            materialEditor.RegisterPropertyChangeUndo(label.text);
            property.floatValue = nextIndex;
            bool enabled = nextIndex > 0;
            UnityEngine.Object[] targets = property.targets;
            for (int i = 0; i < targets.Length; i++)
            {
                if (!(targets[i] is Material material))
                    continue;

                if (enabled)
                    material.EnableKeyword(keyword);
                else
                    material.DisableKeyword(keyword);
            }
        }
    }
}
