using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImpostorSystem.EditorTools;
using TriInspector;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    public enum StudioWorkflowTab
    {
        [InspectorName("1. 베이크")]
        Bake = 0,
        [InspectorName("2. LOD 프리팹")]
        LodPrefab = 1,
        [InspectorName("3. 청크 병합")]
        ChunkMerge = 2,
    }

    public enum BakeQualityPreset
    {
        [InspectorName("원거리 숲")]
        DistantForest = 0,
        [InspectorName("표준 나무")]
        StandardTree = 1,
        [InspectorName("근접 고품질")]
        CloseHighQuality = 2,
        [InspectorName("사용자 지정")]
        Custom = 3,
    }

    [DeclareBoxGroup("context", Title = "대상 에셋")]
    [DeclareBoxGroup("bakeSpecies", Title = "종별 슬라이스 토폴로지")]
    [DeclareBoxGroup("bakePreset", Title = "품질 프리셋")]
    [DeclareBoxGroup("bakeCoverage", Title = "하부 시점 (아래에서 보기)")]
    [DeclareBoxGroup("bakeActions", HideTitle = true)]
    [DeclareHorizontalGroup("bakeActions/row", Sizes = new[] { 0f, 150f })]
    [DeclareFoldoutGroup("bakeDetails", Title = "세부 베이크 설정", Expanded = false)]
    [DeclareHorizontalGroup("bakeDetails/tools")]
    [DeclareFoldoutGroup("bakeResults", Title = "베이크 결과 및 미리보기", Expanded = true)]
    [DeclareBoxGroup("bakeResults/rebuild", Title = "LOD·청크 재빌드")]
    [DeclareBoxGroup("lodOutput", Title = "출력 프리팹")]
    [DeclareHorizontalGroup("lodOutput/path", Sizes = new[] { 0f, 84f })]
    [DeclareBoxGroup("lodSettings", Title = "LOD 전환 임계값 (화면 비율)")]
    [DeclareBoxGroup("lodActions", HideTitle = true)]
    [DeclareHorizontalGroup("lodActions/row")]
    [DeclareBoxGroup("lodState", HideTitle = true)]
    [DeclareBoxGroup("lodResult", Title = "빌드 결과")]
    [DeclareBoxGroup("chunkSource", Title = "병합 대상 소스")]
    [DeclareBoxGroup("chunkSettings", Title = "청크 병합 설정")]
    [DeclareBoxGroup("chunkActions", HideTitle = true)]
    [DeclareHorizontalGroup("chunkActions/row")]
    [DeclareBoxGroup("chunkStats", Title = "병합 결과 통계")]
    public partial class ImpostorStudioWindow : ImpostorTriEditorWindow
    {
        private const string DefaultPrefabFolder = "Assets/ImpostorSystem/Prefabs";
        private const string DefaultOutputPrefabPath = DefaultPrefabFolder + "/Tree_Impostor.prefab";

        private struct InfoBoxAnchor
        {
        }

        [SerializeField]
        [Group("context")]
        [PropertyOrder(0)]
        [AssetsOnly]
        [LabelText("원본 프리팹")]
        [OnValueChanged(nameof(OnTargetPrefabChanged))]
        [PropertyTooltip("베이크와 LOD 빌드에 사용할 원본 프리팹 에셋입니다.")]
        private GameObject targetPrefab = null;

        [SerializeField]
        [Group("context")]
        [PropertyOrder(10)]
        [AssetsOnly]
        [LabelText("임포스터 머티리얼")]
        [PropertyTooltip("LOD 빌드와 청크 병합에 쓸 임포스터 머티리얼입니다. 베이크하면 자동 연결됩니다.")]
        [OnValueChanged(nameof(MarkStateDirty))]
        private Material impostorBaseMaterial;

        [ShowInInspector, InlineProperty, HideLabel]
        [Group("context")]
        [PropertyOrder(20)]
        [ShowIf(nameof(HasContextBanner))]
        [InfoBox("$" + nameof(ContextInfoMessage), TriMessageType.Info, nameof(HasContextInfo))]
        [InfoBox("$" + nameof(ContextErrorMessage), TriMessageType.Error, nameof(HasContextError))]
        private InfoBoxAnchor ContextStatusAnchor => default;

        [SerializeField]
        [PropertyOrder(50)]
        [EnumToggleButtons]
        [HideLabel]
        [OnValueChanged(nameof(OnActiveTabChanged))]
        [PropertyTooltip("작업 단계를 전환합니다. 베이크, LOD 프리팹 빌드, 청크 병합 순서로 진행할 수 있습니다.")]
        private StudioWorkflowTab activeTab = StudioWorkflowTab.Bake;

        // --- Tab 1: Bake ---

        [ShowInInspector, HideLabel]
        [Group("bakeSpecies")]
        [PropertyOrder(90)]
        [ShowIf(nameof(IsBakeTab))]
        private ImpostorGuiBlock SpeciesPanel
        {
            get => new ImpostorGuiBlock(LayoutSpeciesPanel);
            set { }
        }

        [SerializeField]
        [Group("bakePreset")]
        [PropertyOrder(100)]
        [ShowIf(nameof(IsBakeTab))]
        [EnumToggleButtons]
        [HideLabel]
        [OnValueChanged(nameof(OnQualityPresetChanged))]
        [PropertyTooltip("격자·해상도를 일괄 설정합니다(숲 8/1024, 나무 12/2048, 고품질 16/4096). 직접 수정 시 '사용자 지정'으로 전환됩니다.")]
        private BakeQualityPreset qualityPreset = BakeQualityPreset.StandardTree;

        [ShowInInspector, InlineProperty, HideLabel]
        [Group("bakePreset")]
        [PropertyOrder(101)]
        [ShowIf(nameof(ShowNonPowerOfTwoTileInfo))]
        [InfoBox("현재 타일 크기가 2의 거듭제곱이 아니므로 높은 밉 레벨이나 Quest 다운스케일링에서 타일 경계가 미세하게 번질 수 있습니다. 원거리 경계 선명도가 중요하면 8x8 또는 16x16 격자를 권장합니다.", TriMessageType.Info)]
        private InfoBoxAnchor NonPowerOfTwoTileInfo => default;

        [ShowInInspector]
        [Group("bakeCoverage")]
        [PropertyOrder(105)]
        [ShowIf(nameof(IsBakeTab))]
        [LabelText("하부 시점 포함")]
        [PropertyTooltip("수평선 아래에서 올려다보는 시점도 아틀라스에 포함합니다. 켜면 상반구 각도 밀도가 일부 분산됩니다.")]
        private bool EnableLowerHemisphere
        {
            get => bakeSettings.enableLowerHemisphere;
            set
            {
                if (bakeSettings.enableLowerHemisphere == value)
                    return;

                Undo.RecordObject(this, "Toggle Lower Hemisphere");
                bakeSettings.enableLowerHemisphere = value;
                if (value && bakeSettings.lowerHemisphereAngle < BakeSettings.MinLowerHemisphereAngle)
                    bakeSettings.lowerHemisphereAngle = BakeSettings.DefaultLowerHemisphereAngle;
                SyncSerializedState();
            }
        }

        [ShowInInspector]
        [Group("bakeCoverage")]
        [PropertyOrder(106)]
        [ShowIf(nameof(ShowLowerHemisphereAngle))]
        [Slider(BakeSettings.MinLowerHemisphereAngle, BakeSettings.MaxLowerHemisphereAngle)]
        [LabelText("하부 캡처 각도 (°)")]
        [PropertyTooltip("수평선 아래로 캡처할 최대 각도(5~80°, 기본 35°)입니다. 클수록 급경사·하부에 대응하지만 상반구 밀도가 줄어듭니다.")]
        private float LowerHemisphereAngle
        {
            get => bakeSettings.lowerHemisphereAngle;
            set
            {
                float clamped = Mathf.Clamp(value, BakeSettings.MinLowerHemisphereAngle, BakeSettings.MaxLowerHemisphereAngle);
                if (Mathf.Approximately(bakeSettings.lowerHemisphereAngle, clamped))
                    return;

                Undo.RecordObject(this, "Change Lower Hemisphere Angle");
                bakeSettings.lowerHemisphereAngle = clamped;
                SyncSerializedState();
            }
        }

        [SerializeField]
        [Group("bakeDetails")]
        [PropertyOrder(120)]
        [ShowIf(nameof(IsBakeTab))]
        [InlineProperty]
        [HideLabel]
        [OnValueChanged(nameof(OnBakeSettingsChanged))]
        private BakeSettings bakeSettings = BakeSettings.Default;

        [ShowInInspector, InlineProperty, HideLabel]
        [Group("bakeResults")]
        [PropertyOrder(140)]
        [ShowIf(nameof(ShowBakeEmptyHint))]
        [InfoBox("아직 베이크 결과가 없습니다. 상단에서 원본 프리팹을 지정하고 베이크를 실행하세요.", TriMessageType.Info)]
        private InfoBoxAnchor BakeEmptyHint => default;

        [SerializeField]
        [Group("bakeResults")]
        [PropertyOrder(157)]
        [ShowIf(nameof(ShowBakeResults))]
        [PreviewObject(Height = 120)]
        [ReadOnly]
        [LabelText("알베도 아틀라스")]
        [PropertyTooltip("RGB 색상과 알파 컷 마스크가 담긴 아틀라스입니다.")]
        private Texture2D albedoPreview;

        [SerializeField]
        [Group("bakeResults")]
        [PropertyOrder(158)]
        [ShowIf(nameof(ShowBakeResults))]
        [PreviewObject(Height = 120)]
        [ReadOnly]
        [LabelText("노멀 / 뎁스 / AO 아틀라스")]
        [PropertyTooltip("옥타 노멀(RG), 시점 뎁스(B), 방사형 AO(A)를 담은 선형 아틀라스입니다.")]
        private Texture2D normalPreview;

        [SerializeField]
        [Group("bakeResults")]
        [PropertyOrder(159)]
        [ShowIf(nameof(ShowMaskPreview))]
        [PreviewObject(Height = 120)]
        [ReadOnly]
        [LabelText("마스크 아틀라스")]
        [PropertyTooltip("스무스니스(R)와 역광(G) 마스크 아틀라스입니다. 마스크 베이크가 켜진 경우에만 표시됩니다.")]
        private Texture2D maskPreview;

        [SerializeField]
        [Group("bakeResults")]
        [PropertyOrder(160)]
        [ShowIf(nameof(ShowLutPreview))]
        [PreviewObject(Height = 120)]
        [ReadOnly]
        [LabelText("슬라이스 바운즈 LUT")]
        [PropertyTooltip("슬라이스별 좌우·상하 유효 영역을 기록한 15행 LUT 텍스처입니다.")]
        private Texture2D lutPreview;

        [SerializeField]
        [Group("bakeResults")]
        [PropertyOrder(161)]
        [ShowIf(nameof(ShowOutlinePreview))]
        [PreviewObject(Height = 120)]
        [ReadOnly]
        [LabelText("방사형 외곽선")]
        [PropertyTooltip("시점별 팬 외곽 범위를 기록한 데이터입니다.")]
        private Texture2D outlinePreview;

        [ShowInInspector, HideLabel]
        [Group("bakeResults/rebuild")]
        [PropertyOrder(170)]
        [ShowIf(nameof(ShowBakeResults))]
        private ImpostorGuiBlock RebuildPanel
        {
            get => new ImpostorGuiBlock(LayoutRebuildPanel);
            set { }
        }

        // --- Tab 2: LOD Prefab ---

        [SerializeField]
        [Group("lodOutput/path")]
        [PropertyOrder(200)]
        [ShowIf(nameof(IsLodTab))]
        [LabelText("출력 경로")]
        [LabelWidth(60f)]
        [ValidateInput(nameof(ValidateOutputPrefabPath))]
        [OnValueChanged(nameof(OnOutputPrefabPathChanged))]
        [PropertyTooltip("생성할 LOD 프리팹의 Assets 내부 .prefab 경로입니다. 원본 프리팹 변경 시 자동 제안됩니다.")]
        private string outputPrefabPath = DefaultOutputPrefabPath;

        [SerializeField]
        [Group("lodSettings")]
        [PropertyOrder(210)]
        [ShowIf(nameof(IsLodTab))]
        [InfoBox("$" + nameof(LodMissingContextMessage), TriMessageType.Warning, nameof(ShowLodMissingContext))]
        [InlineProperty]
        [HideLabel]
        private LODBuildSettings lodSettings = LODBuildSettings.Default;

        [ShowInInspector, HideLabel]
        [Group("lodSettings")]
        [PropertyOrder(212)]
        [ShowIf(nameof(IsLodTab))]
        private ImpostorGuiBlock LodBandPanel
        {
            get => new ImpostorGuiBlock(LayoutLodBand);
            set { }
        }

        [ShowInInspector, HideLabel]
        [Group("lodState")]
        [PropertyOrder(225)]
        [ShowIf(nameof(IsLodTab))]
        private ImpostorGuiBlock LodStatePanel
        {
            get => new ImpostorGuiBlock(LayoutLodState);
            set { }
        }

        // --- Tab 3: Chunk Merge ---

        [SerializeField]
        [Group("chunkSource")]
        [PropertyOrder(300)]
        [ShowIf(nameof(IsChunkTab))]
        [EnumToggleButtons]
        [LabelText("트리 소스")]
        [OnValueChanged(nameof(OnChunkSourceChanged))]
        [PropertyTooltip("병합할 나무 인스턴스의 출처를 선택합니다. 씬 부모 Transform 또는 Terrain 프로토타입을 지원합니다.")]
        private ChunkMergeSource chunkSource = ChunkMergeSource.ParentTransform;

        [SerializeField]
        [Group("chunkSource")]
        [PropertyOrder(301)]
        [ShowIf(nameof(ShowChunkParentSource))]
        [SceneObjectsOnly]
        [Required(Message = "부모 Transform을 지정해야 합니다.")]
        [LabelText("부모 Transform")]
        [PropertyTooltip("병합할 나무들이 배치된 씬의 부모 Transform입니다. 비활성 오브젝트는 제외됩니다.")]
        private Transform parentTransform = null;

        [SerializeField]
        [Group("chunkSource")]
        [PropertyOrder(302)]
        [ShowIf(nameof(ShowChunkTerrainSource))]
        [SceneObjectsOnly]
        [Required(Message = "Terrain을 지정해야 합니다.")]
        [LabelText("Terrain")]
        [OnValueChanged(nameof(OnTerrainChanged))]
        [PropertyTooltip("나무 인스턴스를 읽어올 씬의 Terrain입니다.")]
        private Terrain terrain = null;

        [SerializeField]
        [Group("chunkSource")]
        [PropertyOrder(303)]
        [ShowIf(nameof(ShowChunkTerrainSource))]
        [Dropdown(nameof(GetTerrainPrototypes))]
        [LabelText("트리 프로토타입")]
        [PropertyTooltip("병합할 Terrain 트리 프로토타입을 선택합니다. 한 번에 한 종씩 병합하세요.")]
        private int prototypeIndex;

        [SerializeField]
        [Group("chunkSettings")]
        [PropertyOrder(310)]
        [ShowIf(nameof(IsChunkTab))]
        [InfoBox("상단 '대상 에셋'에서 임포스터 머티리얼을 지정하거나 '1. 베이크' 탭에서 먼저 베이크하세요.", TriMessageType.Warning, nameof(ShowChunkMissingMaterial))]
        [InfoBox("Terrain 모드에서는 원본 나무가 자동으로 비활성화되지 않습니다. 중복 렌더링을 피하려면 Terrain의 Tree Distance를 조정하세요.", TriMessageType.Warning, nameof(ShowChunkTerrainWarning))]
        [InlineProperty]
        [HideLabel]
        private ChunkMergeSettings chunkSettings = ChunkMergeSettings.Default;

        [ShowInInspector, HideLabel]
        [Group("chunkSettings")]
        [PropertyOrder(316)]
        [ShowIf(nameof(IsChunkTab))]
        private ImpostorGuiBlock ChunkStatePanel
        {
            get => new ImpostorGuiBlock(LayoutChunkState);
            set { }
        }

        // --- Hidden persisted state ---

        [SerializeField, HideInInspector] private BakeResult lastBakeResult;
        [SerializeField, HideInInspector] private bool hasBakeResult;
        [SerializeField, HideInInspector] private string lastBuiltPrefabPath = string.Empty;
        [SerializeField, HideInInspector] private string lastAutoLinkedMaterialPath = string.Empty;
        [SerializeField, HideInInspector] private GameObject lastTargetPrefab;
        [SerializeField, HideInInspector] private bool outputPrefabPathManuallyEdited;
        [SerializeField, HideInInspector] private string lastAutoSuggestedOutputPath = DefaultOutputPrefabPath;
        [SerializeField, HideInInspector] private string contextStatusMessage = string.Empty;
        [SerializeField, HideInInspector] private bool contextStatusIsError;

        [SerializeField, HideInInspector] private ChunkMergeStats lastChunkStats;
        [SerializeField, HideInInspector] private bool hasChunkReport;
        private GameObject lastMergedRoot;

        [Serializable]
        private sealed class SpeciesRecord
        {
            public GameObject prefab;
            public SilhouetteTopology topology;
            public string lodPrefabPath = string.Empty;
            public bool bakeFailed;
        }

        private sealed class SpeciesView
        {
            public GameObject prefab;
            public Material material;
            public SilhouetteTopology topology;
            public bool legacy;
            public StudioSpeciesState state;
        }

        [SerializeField, HideInInspector] private List<SpeciesRecord> speciesRecords = new List<SpeciesRecord>();
        [SerializeField, HideInInspector] private float previewElevation = 10f;
        [SerializeField, HideInInspector] private float previewAzimuth = 25f;
        [SerializeField, HideInInspector] private bool previewWire;

        private readonly List<SpeciesView> species = new List<SpeciesView>();
        private List<GameObject> bakedSpecies = new List<GameObject>();
        private List<ImpostorChunkManifest> chunkManifests = new List<ImpostorChunkManifest>();
        private List<StudioMergedOutput> mergedOutputs = new List<StudioMergedOutput>();
        private StudioSpeciesState currentState;
        private string discoveredFolder;
        private bool assetsDirty = true;
        private bool rootsDirty = true;
        private bool stateDirty = true;
        private string previewTexturesKey;
        private ImpostorTopologyPreview topologyPreview;
        private string topologyPreviewKey;

        private bool _syncingPreset;
        private bool _syncingOutputPath;

        [MenuItem("Tools/Octahedral Impostor/8-Slice Impostor Studio")]
        public static void Open()
        {
            var window = GetWindow<ImpostorStudioWindow>();
            window.titleContent = new GUIContent("Impostor Studio");
            window.minSize = new Vector2(430f, 520f);
            window.Show();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            qualityPreset = DetectQualityPreset(bakeSettings);
            // Window state saved before species records existed still owns the target's choice and LOD path.
            if (HasValidTargetPrefab && FindRecord(targetPrefab) == null)
            {
                SpeciesRecord record = FindOrAddRecord(targetPrefab, null);
                record.topology = bakeSettings.topology;
                record.lodPrefabPath = NormalizedOutputPrefabPath;
            }

            EditorApplication.projectChanged += MarkAssetsDirty;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            Undo.undoRedoPerformed += MarkAssetsDirty;
            assetsDirty = rootsDirty = stateDirty = true;
        }

        protected override void OnDisable()
        {
            EditorApplication.projectChanged -= MarkAssetsDirty;
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            Undo.undoRedoPerformed -= MarkAssetsDirty;
            ClearPreviews();
            previewTexturesKey = null;
            topologyPreview = null;
            topologyPreviewKey = null;
            base.OnDisable();
        }

        protected override void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
                RefreshStudioState();
            lodSettings.labelTopology = BuiltTopology;
            base.OnGUI();
        }

        private void MarkAssetsDirty()
        {
            assetsDirty = true;
            MarkStateDirty();
        }

        private void MarkStateDirty()
        {
            stateDirty = true;
            Repaint();
        }

        // Play mode spawns and destroys objects every frame; merged roots only matter in edit mode.
        private void OnHierarchyChanged()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            rootsDirty = true;
            MarkStateDirty();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode)
                return;

            rootsDirty = true;
            MarkStateDirty();
        }

        // --- Tab & visibility state ---

        private bool IsBakeTab => activeTab == StudioWorkflowTab.Bake;

        private bool ShowNonPowerOfTwoTileInfo => IsBakeTab && !bakeSettings.IsTilePowerOfTwo;

        private bool ShowLowerHemisphereAngle => IsBakeTab && bakeSettings.enableLowerHemisphere;

        private bool IsLodTab => activeTab == StudioWorkflowTab.LodPrefab;

        private bool IsChunkTab => activeTab == StudioWorkflowTab.ChunkMerge;

        private bool HasContextInfo => !string.IsNullOrEmpty(contextStatusMessage) && !contextStatusIsError;

        private bool HasContextError => !string.IsNullOrEmpty(contextStatusMessage) && contextStatusIsError;

        private bool HasContextBanner => HasContextInfo || HasContextError;

        private string ContextInfoMessage => HasContextInfo ? contextStatusMessage : string.Empty;

        private string ContextErrorMessage => HasContextError ? contextStatusMessage : string.Empty;

        private bool HasValidTargetPrefab =>
            targetPrefab != null &&
            EditorUtility.IsPersistent(targetPrefab) &&
            AssetDatabase.Contains(targetPrefab);

        private bool HasValidImpostorMaterial =>
            ImpostorMaterialContract.IsValid(impostorBaseMaterial) &&
            EditorUtility.IsPersistent(impostorBaseMaterial) &&
            AssetDatabase.Contains(impostorBaseMaterial);

        private bool CannotBake =>
            !HasValidTargetPrefab ||
            !BakeSettings.IsValidOutputFolder(bakeSettings.outputFolder);

        private bool HasSuccessfulBake => hasBakeResult && lastBakeResult.success;

        private bool IsTargetFailed => FindRecord(targetPrefab)?.bakeFailed == true;

        private bool HasBakeOutput => HasValidImpostorMaterial && !IsTargetFailed;

        // Stats only exist for a bake made in this window; materials linked otherwise hide the bake-only rows.
        private bool HasSessionResult =>
            HasSuccessfulBake && HasBakeOutput &&
            string.Equals(lastBakeResult.materialPath, AssetDatabase.GetAssetPath(impostorBaseMaterial), StringComparison.Ordinal);

        private bool BakedRadial =>
            HasValidImpostorMaterial &&
            ImpostorMaterialContract.GetBakedTopology(impostorBaseMaterial) == SilhouetteTopology.Radial16Fan;

        private SilhouetteTopology BuiltTopology =>
            HasValidImpostorMaterial ? ImpostorMaterialContract.GetBakedTopology(impostorBaseMaterial) : bakeSettings.topology;

        private bool ShowBakeEmptyHint => IsBakeTab && !HasBakeOutput;

        private bool ShowBakeResults => IsBakeTab && HasBakeOutput;

        private bool ShowSessionResult => ShowBakeResults && HasSessionResult;

        private bool ShowStripStats => ShowSessionResult && !BakedRadial;

        private bool ShowMaskPreview => ShowBakeResults && maskPreview != null;

        private bool ShowLutPreview => ShowBakeResults && !BakedRadial;

        private bool ShowOutlinePreview => ShowBakeResults && BakedRadial && outlinePreview != null;

        private string OneClickLabel => currentState.bake == StudioBakeState.Stale ? "재베이크 + LOD 갱신" : "원클릭 베이크 + LOD 생성";

        private string AtlasOnlyLabel => currentState.bake == StudioBakeState.Stale ? "아틀라스만 재베이크" : "아틀라스만 베이크";

        private bool ShowLodMissingContext => IsLodTab && (!HasValidTargetPrefab || !HasValidImpostorMaterial);

        private string LodMissingContextMessage
        {
            get
            {
                if (!HasValidTargetPrefab && !HasValidImpostorMaterial)
                    return "상단 '대상 에셋'에서 원본 프리팹과 임포스터 머티리얼을 지정하세요.";

                if (!HasValidTargetPrefab)
                    return "상단 '대상 에셋'에서 원본 프리팹을 지정하세요.";

                if (!HasValidImpostorMaterial)
                    return "상단 '대상 에셋'에서 임포스터 머티리얼을 지정하거나 '1. 베이크' 탭에서 먼저 베이크하세요.";

                return string.Empty;
            }
        }

        private bool IsOutputPrefabPathValid => ValidateOutputPrefabPath().IsValid;

        private bool IsLodThresholdsValid =>
            LODBuildSettings.FindThresholdViolation(lodSettings, out _, out _) == LODBuildSettings.ThresholdViolation.None;

        private bool CannotBuildLod =>
            !HasValidTargetPrefab ||
            !HasValidImpostorMaterial ||
            !IsOutputPrefabPathValid ||
            !IsLodThresholdsValid;

        private bool HasBuiltPrefab => !string.IsNullOrEmpty(lastBuiltPrefabPath);

        private bool ShowBuiltPrefab => IsLodTab && HasBuiltPrefab;

        private string BuiltPrefabBannerText => "생성된 프리팹: " + lastBuiltPrefabPath;

        private bool IsParentSource => chunkSource == ChunkMergeSource.ParentTransform;

        private bool IsTerrainSource => chunkSource == ChunkMergeSource.TerrainPrototype;

        private bool ShowChunkParentSource => IsChunkTab && IsParentSource;

        private bool ShowChunkTerrainSource => IsChunkTab && IsTerrainSource;

        private bool ShowChunkMissingMaterial => IsChunkTab && !HasValidImpostorMaterial;

        private bool ShowChunkTerrainWarning => IsChunkTab && IsTerrainSource;

        private bool CannotMergeChunks
        {
            get
            {
                if (!HasValidImpostorMaterial ||
                    !chunkSettings.ValidateChunkSize().IsValid ||
                    !chunkSettings.ValidateOutputFolder().IsValid)
                {
                    return true;
                }

                if (IsParentSource)
                {
                    return parentTransform == null ||
                           EditorUtility.IsPersistent(parentTransform) ||
                           AssetDatabase.Contains(parentTransform) ||
                           !parentTransform.gameObject.scene.IsValid();
                }

                return terrain == null ||
                       EditorUtility.IsPersistent(terrain) ||
                       AssetDatabase.Contains(terrain) ||
                       !terrain.gameObject.scene.IsValid() ||
                       terrain.terrainData == null ||
                       prototypeIndex < 0 ||
                       prototypeIndex >= terrain.terrainData.treePrototypes.Length;
            }
        }

        private bool ShowChunkStats => IsChunkTab && hasChunkReport;

        private bool ShowMergedRoot => ShowChunkStats && lastMergedRoot != null;

        // --- Tab 1: Bake actions & stats ---

        [Button(ButtonSizes.Large, "$" + nameof(OneClickLabel))]
        [Group("bakeActions/row")]
        [PropertyOrder(110)]
        [ShowIf(nameof(IsBakeTab))]
        [DisableIf(nameof(CannotBake))]
        [GUIColor(0.55f, 0.9f, 0.65f)]
        [ImpostorMethodTooltip("베이크 후 LOD 프리팹까지 만듭니다. 씬 청크는 따로 다시 병합합니다.")]
        private void BakeOneClick()
        {
            if (CannotBake)
                return;

            if (!IsOutputPrefabPathValid || !IsLodThresholdsValid)
            {
                const string message = "LOD 출력 경로 또는 전환 임계값이 올바르지 않습니다. '2. LOD 프리팹' 탭 설정을 확인하세요.";
                SetContextStatus(message, isError: true);
                EditorUtility.DisplayDialog("One-Click Bake + LOD", message, "OK");
                return;
            }

            if (!RunBakeInternal())
                return;

            if (!HasValidImpostorMaterial)
            {
                const string message = "베이크된 머티리얼을 로드하지 못해 LOD 프리팹을 생성할 수 없습니다.";
                SetContextStatus(message, isError: true);
                EditorUtility.DisplayDialog("LOD Prefab Build Failed", message, "OK");
                return;
            }

            string normalizedPath = NormalizedOutputPrefabPath;
            GameObject built = ImpostorLODPrefabBuilder.BuildLODPrefab(
                targetPrefab, impostorBaseMaterial, normalizedPath, lodSettings);
            if (built == null)
            {
                const string message = "베이크는 완료되었으나 LOD 프리팹 빌드에 실패했습니다. 콘솔 로그를 확인하세요.";
                SetContextStatus(message, isError: true);
                return;
            }

            RecordBuiltPrefab(built);
            Selection.activeObject = built;
            EditorGUIUtility.PingObject(built);
            bool chunksNeedRemerge = StudioSpeciesState
                .FindMergedRoots(impostorBaseMaterial, StudioSpeciesState.FindMergedOutputs())
                .Any(root => ImpostorChunkMerger.NeedsChunkRemerge(root, impostorBaseMaterial));
            SetContextStatus(
                "원클릭 완료: " + lastBuiltPrefabPath +
                (chunksNeedRemerge ? " · 씬 청크는 '3. 청크 병합'에서 다시 병합하세요." : string.Empty),
                isError: false);
        }

        [Button(ButtonSizes.Large, "$" + nameof(AtlasOnlyLabel))]
        [Group("bakeActions/row")]
        [PropertyOrder(111)]
        [ShowIf(nameof(IsBakeTab))]
        [DisableIf(nameof(CannotBake))]
        [ImpostorMethodTooltip("원본 프리팹을 캡처해 아틀라스와 결과 머티리얼만 만듭니다.")]
        private void BakeAtlasOnly()
        {
            if (CannotBake)
                return;

            RunBakeInternal();
        }

        [Button("출력 폴더 찾아보기")]
        [Group("bakeDetails/tools")]
        [PropertyOrder(130)]
        [ShowIf(nameof(IsBakeTab))]
        [ImpostorMethodTooltip("베이크 결과물을 저장할 Assets 내부 폴더를 선택합니다.")]
        private void BrowseBakeOutputFolder()
        {
            if (TryBrowseAssetsFolder("Impostor Output Folder", bakeSettings.outputFolder, out string folder))
            {
                bakeSettings.outputFolder = folder;
                SyncSerializedState();
            }
        }

        [Button("베이스 메시 재생성")]
        [Group("bakeDetails/tools")]
        [PropertyOrder(131)]
        [ShowIf(nameof(IsBakeTab))]
        [ImpostorMethodTooltip("8/4/2/1-Slice 공용 빌보드 메시를 Assets/ImpostorSystem/Meshes에 생성 또는 갱신합니다.")]
        private void RegenerateBaseMeshes()
        {
            try
            {
                Mesh[] meshes = ImpostorMeshGenerator.GenerateAndSaveMeshes();
                string built = string.Join(", ", Array.ConvertAll(meshes, mesh => mesh != null ? mesh.name : "null"));
                Debug.Log("[ImpostorStudioWindow] Generated base meshes: " + built);
                Selection.objects = meshes;
                SetContextStatus("베이스 메시 생성 완료: " + built, isError: false);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetContextStatus("베이스 메시 생성 실패: " + exception.Message, isError: true);
                EditorUtility.DisplayDialog("Base Mesh Generation Failed", exception.Message, "OK");
            }
        }

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(150)]
        [ShowIf(nameof(ShowBakeResults))]
        [LabelText("시점 격자")]
        [PropertyTooltip("베이크에 사용된 옥타헤드럴 시점 격자(G x G)와 하부 캡처 각도입니다.")]
        private string ResultGridText =>
            HasValidImpostorMaterial
                ? StudioText.Grid(impostorBaseMaterial.GetFloat("_GridSize"), impostorBaseMaterial.GetFloat("_LowerHemisphereAngle"))
                : string.Empty;

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(151)]
        [ShowIf(nameof(ShowBakeResults))]
        [LabelText("아틀라스")]
        [PropertyTooltip("생성된 아틀라스 전체 해상도와 뷰당 타일 크기입니다.")]
        private string ResultAtlasText
        {
            get
            {
                if (!HasValidImpostorMaterial)
                    return string.Empty;

                int atlas = HasSessionResult ? lastBakeResult.atlasSize : impostorBaseMaterial.GetTexture("_AlbedoAlphaAtlas").width;
                int tile = HasSessionResult
                    ? lastBakeResult.tileSize
                    : atlas / Mathf.RoundToInt(impostorBaseMaterial.GetFloat("_GridSize"));
                return atlas + "px (뷰당 " + tile + "px)";
            }
        }

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(152)]
        [ShowIf(nameof(ShowBakeResults))]
        [LabelText("토폴로지")]
        [PropertyTooltip("이 결과가 구워진 실루엣 방식과 바운즈 데이터입니다.")]
        private string ResultTopologyText =>
            StudioText.Name(BuiltTopology) + " · " + StudioText.BoundsData(BuiltTopology);

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(153)]
        [ShowIf(nameof(ShowBakeResults))]
        [LabelText("바운딩 스피어")]
        [PropertyTooltip("캡처에 사용된 바운딩 스피어 중심과 반경입니다.")]
        private string ResultBoundsText =>
            HasValidImpostorMaterial
                ? "중심 " + (Vector3)impostorBaseMaterial.GetVector("_BoundsCenter") + ", 반경 " +
                  impostorBaseMaterial.GetFloat("_ImpostorRadius").ToString("F3")
                : string.Empty;

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(154)]
        [ShowIf(nameof(ShowStripStats))]
        [LabelText("픽셀 배율")]
        [PropertyTooltip("불투명 실루엣 대비 셰이딩되는 픽셀 배율입니다(낮을수록 오버드로가 적습니다).")]
        private string ResultFragmentMultiplierText
        {
            get
            {
                BakeStats stats = lastBakeResult.stats;
                if (!(stats.opaquePixels > 0f))
                    return "-";

                return "전체 ×" + stats.fullQuadMultiplier.ToString("F2") +
                       " → 1-Slice ×" + stats.tightSliceMultiplier.ToString("F2") +
                       " → 8-Slice ×" + stats.eightSliceMultiplier.ToString("F2");
            }
        }

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(155)]
        [ShowIf(nameof(ShowStripStats))]
        [LabelText("8-Slice 절감")]
        [PropertyTooltip("전체 쿼드 및 타이트 1-Slice 대비 8-Slice 빈 공간 절감률과 권장 슬라이스 메시입니다.")]
        private string ResultEightSliceText
        {
            get
            {
                BakeStats stats = lastBakeResult.stats;
                string advice = stats.recommendedSliceCount >= OctahedralImpostorBaker.EightSliceCount
                    ? "8-Slice 권장"
                    : "1-Slice 권장";
                string overTightSign = stats.eightOverTightSavings >= 0f ? "+" : string.Empty;
                return "전체 대비 " + stats.eightSliceSavings.ToString("P1") +
                       " · 1-Slice 대비 " + overTightSign + stats.eightOverTightSavings.ToString("P1") +
                       " (" + advice + ")";
            }
        }

        [ShowInInspector, ReadOnly]
        [Group("bakeResults")]
        [PropertyOrder(156)]
        [ShowIf(nameof(ShowSessionResult))]
        [LabelText("소요 시간")]
        [PropertyTooltip("아틀라스 베이크에 걸린 실측 시간입니다.")]
        private string ResultDurationText => lastBakeResult.durationSeconds.ToString("F1") + "초";

        [Button("결과 머티리얼 선택")]
        [Group("bakeResults")]
        [PropertyOrder(165)]
        [ShowIf(nameof(ShowBakeResults))]
        [ImpostorMethodTooltip("베이크된 임포스터 머티리얼을 프로젝트 창에서 선택합니다.")]
        private void SelectResultMaterial()
        {
            if (impostorBaseMaterial == null)
                return;

            EditorGUIUtility.PingObject(impostorBaseMaterial);
            Selection.activeObject = impostorBaseMaterial;
        }

        // --- Tab 2: LOD Prefab actions ---

        [Button("경로 선택")]
        [Group("lodOutput/path")]
        [PropertyOrder(201)]
        [ShowIf(nameof(IsLodTab))]
        [ImpostorMethodTooltip("결과 LOD 프리팹을 저장할 .prefab 경로를 파일 대화상자에서 선택합니다.")]
        private void PickOutputPrefabPath()
        {
            string current = (outputPrefabPath ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            string directory = Path.GetDirectoryName(current);
            directory = string.IsNullOrEmpty(directory) || !AssetDatabase.IsValidFolder(directory)
                ? (AssetDatabase.IsValidFolder(DefaultPrefabFolder) ? DefaultPrefabFolder : "Assets")
                : directory.Replace('\\', '/');

            string fileName = Path.GetFileName(current);
            if (string.IsNullOrEmpty(fileName))
                fileName = (targetPrefab != null ? targetPrefab.name : "Tree") + "_Impostor.prefab";

            string picked = EditorUtility.SaveFilePanelInProject(
                "출력 프리팹 선택", fileName, "prefab",
                "결과 프리팹을 저장할 Assets 내부 경로를 선택하세요.", directory);

            if (string.IsNullOrEmpty(picked))
                return;

            outputPrefabPath = picked;
            outputPrefabPathManuallyEdited = true;
            SyncSerializedState();
        }

        [Button(ButtonSizes.Large, "기본값 복원")]
        [Group("lodActions/row")]
        [PropertyOrder(220)]
        [ShowIf(nameof(IsLodTab))]
        [ImpostorMethodTooltip("LOD 전환 높이와 옵션을 기본값으로 되돌립니다.")]
        private void ResetLodDefaults()
        {
            lodSettings = LODBuildSettings.Default;
            SyncSerializedState();
        }

        [Button(ButtonSizes.Large, "LOD 프리팹 빌드")]
        [Group("lodActions/row")]
        [PropertyOrder(221)]
        [ShowIf(nameof(IsLodTab))]
        [DisableIf(nameof(CannotBuildLod))]
        [GUIColor(0.55f, 0.9f, 0.65f)]
        [ImpostorMethodTooltip("원본 프리팹에 임포스터 LOD 4단계와 CrossFade LODGroup을 붙여 저장합니다.")]
        private void BuildLodPrefab()
        {
            if (CannotBuildLod)
                return;

            string normalizedPath = NormalizedOutputPrefabPath;
            GameObject built = ImpostorLODPrefabBuilder.BuildLODPrefab(
                targetPrefab, impostorBaseMaterial, normalizedPath, lodSettings);
            if (built == null)
            {
                SetContextStatus("LOD 프리팹 빌드에 실패했습니다. 콘솔 로그를 확인하세요.", isError: true);
                return;
            }

            RecordBuiltPrefab(built);
            Selection.activeObject = built;
            EditorGUIUtility.PingObject(built);
            SetContextStatus("LOD 프리팹 생성 완료: " + lastBuiltPrefabPath, isError: false);
        }

        [Button("생성된 프리팹 선택")]
        [Group("lodResult")]
        [PropertyOrder(230)]
        [ShowIf(nameof(ShowBuiltPrefab))]
        [InfoBox("$" + nameof(BuiltPrefabBannerText), TriMessageType.Info, nameof(ShowBuiltPrefab))]
        [ImpostorMethodTooltip("마지막으로 생성한 LOD 프리팹을 프로젝트 창에서 선택합니다.")]
        private void SelectBuiltPrefab()
        {
            var built = AssetDatabase.LoadAssetAtPath<GameObject>(lastBuiltPrefabPath);
            if (built == null)
                return;

            Selection.activeObject = built;
            EditorGUIUtility.PingObject(built);
        }

        // --- Tab 3: Chunk Merge actions & stats ---

        [Button("출력 폴더 찾아보기")]
        [Group("chunkSettings")]
        [PropertyOrder(315)]
        [ShowIf(nameof(IsChunkTab))]
        [ImpostorMethodTooltip("병합된 청크 메시와 머티리얼을 저장할 Assets 내부 폴더를 선택합니다.")]
        private void BrowseChunkOutputFolder()
        {
            if (TryBrowseAssetsFolder("Chunk Output Folder", chunkSettings.outputFolder, out string folder))
            {
                chunkSettings.outputFolder = folder;
                SyncSerializedState();
            }
        }

        [Button(ButtonSizes.Large, "기본값 복원")]
        [Group("chunkActions/row")]
        [PropertyOrder(320)]
        [ShowIf(nameof(IsChunkTab))]
        [ImpostorMethodTooltip("청크 크기, 출력 폴더, 시드 등 청크 병합 설정을 기본값으로 되돌립니다.")]
        private void ResetChunkDefaults()
        {
            chunkSettings = ChunkMergeSettings.Default;
            SyncSerializedState();
        }

        [Button(ButtonSizes.Large, "청크 메시 병합")]
        [Group("chunkActions/row")]
        [PropertyOrder(321)]
        [ShowIf(nameof(IsChunkTab))]
        [DisableIf(nameof(CannotMergeChunks))]
        [GUIColor(0.55f, 0.9f, 0.65f)]
        [ImpostorMethodTooltip("선택한 나무 임포스터들을 공간 청크별 단일 메시로 병합해 씬에 배치합니다.")]
        private void MergeChunks()
        {
            if (CannotMergeChunks)
                return;

            GameObject merged;
            ChunkMergeStats stats = IsParentSource
                ? ImpostorChunkMerger.MergeFromParent(parentTransform, impostorBaseMaterial, chunkSettings, out merged)
                : ImpostorChunkMerger.MergeFromTerrain(terrain, prototypeIndex, impostorBaseMaterial, chunkSettings, out merged);

            if (merged == null)
            {
                hasChunkReport = false;
                lastMergedRoot = null;
                SetContextStatus("청크 병합에 실패했습니다. 콘솔 로그를 확인하세요.", isError: true);
                return;
            }

            lastChunkStats = stats;
            lastMergedRoot = merged;
            hasChunkReport = true;
            MarkAssetsDirty();
            Selection.activeGameObject = merged;
            EditorGUIUtility.PingObject(merged);
            SceneView.RepaintAll();
            SetContextStatus(
                "청크 병합 완료: 트리 " + stats.trees + "개 → 청크 " + stats.chunks + "개",
                isError: false);
        }

        [ShowInInspector, ReadOnly]
        [Group("chunkStats")]
        [PropertyOrder(330)]
        [ShowIf(nameof(ShowChunkStats))]
        [LabelText("병합된 트리 수")]
        [PropertyTooltip("청크 임포스터로 병합된 총 나무 인스턴스 수입니다.")]
        private int MergedTreeCount => lastChunkStats.trees;

        [ShowInInspector, ReadOnly]
        [Group("chunkStats")]
        [PropertyOrder(331)]
        [ShowIf(nameof(ShowChunkStats))]
        [LabelText("청크(드로우콜) 수")]
        [PropertyTooltip("생성된 청크 오브젝트 수이며 임포스터 드로우콜 수와 같습니다.")]
        private int ChunkCount => lastChunkStats.chunks;

        [ShowInInspector, ReadOnly]
        [Group("chunkStats")]
        [PropertyOrder(332)]
        [ShowIf(nameof(ShowChunkStats))]
        [LabelText("총 삼각형")]
        [PropertyTooltip("병합된 모든 청크의 총 삼각형 수입니다.")]
        private int TotalTriangles => lastChunkStats.triangles;

        [ShowInInspector, ReadOnly]
        [Group("chunkStats")]
        [PropertyOrder(333)]
        [ShowIf(nameof(ShowChunkStats))]
        [LabelText("총 정점")]
        [PropertyTooltip("병합된 모든 청크의 총 정점 수입니다.")]
        private int TotalVertices => lastChunkStats.vertices;

        [ShowInInspector, ReadOnly]
        [Group("chunkStats")]
        [PropertyOrder(334)]
        [ShowIf(nameof(ShowChunkStats))]
        [LabelText("추정 VRAM")]
        [PropertyTooltip("병합된 청크 메시의 대략적인 정점·인덱스 메모리 사용량입니다.")]
        private string EstimatedVram => ChunkMergeStats.FormatBytes(lastChunkStats.meshBytes);

        [Button("생성 루트 오브젝트 선택")]
        [Group("chunkStats")]
        [PropertyOrder(340)]
        [ShowIf(nameof(ShowMergedRoot))]
        [ImpostorMethodTooltip("마지막으로 생성된 병합 청크 루트 오브젝트를 하이어라키에서 선택합니다.")]
        private void SelectMergedRoot()
        {
            if (lastMergedRoot == null)
                return;

            Selection.activeGameObject = lastMergedRoot;
            EditorGUIUtility.PingObject(lastMergedRoot);
        }

        // --- Callbacks & validators ---

        private string NormalizedOutputPrefabPath =>
            (outputPrefabPath ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');

        private void OnTargetPrefabChanged()
        {
            bool prefabChanged = targetPrefab != lastTargetPrefab;
            SpeciesRecord previousRecord = prefabChanged ? FindRecord(lastTargetPrefab) : null;
            if (previousRecord != null && !string.IsNullOrEmpty(NormalizedOutputPrefabPath))
                previousRecord.lodPrefabPath = NormalizedOutputPrefabPath;
            lastTargetPrefab = targetPrefab;
            string targetGuid = targetPrefab == null ? string.Empty : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(targetPrefab));

            bool stateMutated = false;

            if (prefabChanged)
            {
                if (impostorBaseMaterial != null &&
                    !string.IsNullOrEmpty(lastAutoLinkedMaterialPath) &&
                    string.Equals(
                        AssetDatabase.GetAssetPath(impostorBaseMaterial),
                        lastAutoLinkedMaterialPath,
                        StringComparison.Ordinal))
                {
                    impostorBaseMaterial = null;
                    lastAutoLinkedMaterialPath = string.Empty;
                    stateMutated = true;
                }

                if (hasBakeResult &&
                    (targetPrefab == null ||
                     !string.Equals(lastBakeResult.sourceGuid, targetGuid, StringComparison.Ordinal)))
                {
                    hasBakeResult = false;
                    lastBakeResult = default;
                    contextStatusMessage = string.Empty;
                    contextStatusIsError = false;
                    stateMutated = true;
                }

                if (targetPrefab != null)
                {
                    Material baked = SpeciesMaterial(targetPrefab);
                    if (impostorBaseMaterial == null && baked != null)
                    {
                        impostorBaseMaterial = baked;
                        lastAutoLinkedMaterialPath = AssetDatabase.GetAssetPath(baked);
                    }

                    bakeSettings.topology = FindOrAddRecord(targetPrefab, baked).topology;
                    stateMutated = true;
                }
            }

            bool recordedPath = prefabChanged && !string.IsNullOrEmpty(FindRecord(targetPrefab)?.lodPrefabPath);
            if (targetPrefab != null &&
                (recordedPath || !outputPrefabPathManuallyEdited || string.IsNullOrWhiteSpace(outputPrefabPath)))
            {
                string suggested = LodPrefabPath(targetPrefab);
                _syncingOutputPath = true;
                try
                {
                    outputPrefabPath = suggested;
                    lastAutoSuggestedOutputPath = suggested;
                    outputPrefabPathManuallyEdited = false;
                }
                finally
                {
                    _syncingOutputPath = false;
                }

                stateMutated = true;
            }

            if (stateMutated)
                SyncSerializedState();
            else
                RequestTriValidation();
        }

        private void OnOutputPrefabPathChanged()
        {
            if (_syncingOutputPath)
                return;

            if (!string.Equals(outputPrefabPath, lastAutoSuggestedOutputPath, StringComparison.Ordinal))
                outputPrefabPathManuallyEdited = true;

            MarkStateDirty();
            RequestTriValidation();
        }

        private void OnActiveTabChanged()
        {
            RequestTriValidation();
        }

        private void OnQualityPresetChanged()
        {
            if (_syncingPreset || qualityPreset == BakeQualityPreset.Custom)
                return;

            _syncingPreset = true;
            try
            {
                switch (qualityPreset)
                {
                    case BakeQualityPreset.DistantForest:
                        bakeSettings.gridSize = 8;
                        bakeSettings.atlasResolution = 1024;
                        bakeSettings.questAtlasResolution = 512;
                        break;
                    case BakeQualityPreset.StandardTree:
                        bakeSettings.gridSize = 12;
                        bakeSettings.atlasResolution = 2048;
                        bakeSettings.questAtlasResolution = 1024;
                        break;
                    case BakeQualityPreset.CloseHighQuality:
                        bakeSettings.gridSize = 16;
                        bakeSettings.atlasResolution = 4096;
                        bakeSettings.questAtlasResolution = 2048;
                        break;
                }

                SyncSerializedState();
            }
            finally
            {
                _syncingPreset = false;
            }
        }

        private void OnBakeSettingsChanged()
        {
            SpeciesRecord record = FindRecord(targetPrefab);
            if (record != null)
                record.topology = bakeSettings.topology;
            MarkStateDirty();

            if (_syncingPreset)
                return;

            BakeQualityPreset detected = DetectQualityPreset(bakeSettings);
            if (qualityPreset == detected)
                return;

            _syncingPreset = true;
            try
            {
                qualityPreset = detected;
                SyncSerializedState();
            }
            finally
            {
                _syncingPreset = false;
            }
        }

        private void OnChunkSourceChanged()
        {
            RequestTriValidation();
        }

        private void OnTerrainChanged()
        {
            int count = terrain != null && terrain.terrainData != null
                ? terrain.terrainData.treePrototypes.Length
                : 0;
            if (prototypeIndex < 0 || prototypeIndex >= count)
            {
                prototypeIndex = 0;
                SyncSerializedState();
                return;
            }

            RequestTriValidation();
        }

        private TriValidationResult ValidateOutputPrefabPath()
        {
            string path = NormalizedOutputPrefabPath;
            if (string.IsNullOrEmpty(path))
                return TriValidationResult.Error("출력 프리팹 경로가 필요합니다. 예: " + DefaultOutputPrefabPath);

            if (!path.StartsWith("Assets/", StringComparison.Ordinal))
                return TriValidationResult.Error("출력 경로는 Assets/ 폴더 안이어야 합니다.");

            string[] segments = path.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "..")
                    return TriValidationResult.Error("출력 경로에 상위 경로(..)는 허용되지 않습니다.");
            }

            if (!path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(Path.GetFileNameWithoutExtension(path)))
                return TriValidationResult.Error("출력 경로는 유효한 .prefab 파일명이어야 합니다.");

            if (targetPrefab != null && AssetDatabase.LoadMainAssetAtPath(path) == targetPrefab)
                return TriValidationResult.Error("원본 프리팹과 다른 출력 경로를 지정하세요.");

            return TriValidationResult.Valid;
        }

        private TriDropdownList<int> GetTerrainPrototypes()
        {
            TreePrototype[] prototypes = terrain != null && terrain.terrainData != null
                ? terrain.terrainData.treePrototypes
                : Array.Empty<TreePrototype>();

            var items = new TriDropdownList<int>();
            if (prototypes.Length == 0)
            {
                items.Add("Terrain을 지정하면 프로토타입 목록이 표시됩니다", 0);
                return items;
            }

            for (int index = 0; index < prototypes.Length; index++)
            {
                TreePrototype prototype = prototypes[index];
                string name = prototype.prefab != null ? prototype.prefab.name : "Prototype " + index;
                items.Add(index + ": " + name, index);
            }

            return items;
        }

        // --- Internal helpers ---

        private bool RunBakeInternal()
        {
            try
            {
                lastBakeResult = OctahedralImpostorBaker.Bake(targetPrefab, bakeSettings);
                hasBakeResult = true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                lastBakeResult = BakeResult.Failure(exception.Message);
                hasBakeResult = true;
            }

            SpeciesRecord record = FindOrAddRecord(targetPrefab, null);
            record.topology = bakeSettings.topology;
            record.bakeFailed = !lastBakeResult.success;
            if (lastBakeResult.success)
            {
                var bakedMaterial = AssetDatabase.LoadAssetAtPath<Material>(lastBakeResult.materialPath);
                if (bakedMaterial != null)
                {
                    impostorBaseMaterial = bakedMaterial;
                    lastAutoLinkedMaterialPath = lastBakeResult.materialPath;
                }
                lastTargetPrefab = targetPrefab;

                if (StudioText.IsRadial(bakeSettings.topology))
                {
                    SetContextStatus(
                        "베이크 완료: " + lastBakeResult.prefabName + " · " + StudioText.Name(bakeSettings.topology),
                        isError: false);
                }
                else
                {
                    BakeStats stats = lastBakeResult.stats;
                    string advice = stats.recommendedSliceCount >= OctahedralImpostorBaker.EightSliceCount
                        ? "8-Slice 권장"
                        : "1-Slice 권장";
                    SetContextStatus(
                        "베이크 완료: " + lastBakeResult.prefabName + " · 빈 공간 절감 " +
                        stats.eightSliceSavings.ToString("P1") + " (" + advice + ")",
                        isError: false);
                }
            }
            else
            {
                SetContextStatus("베이크 실패: " + lastBakeResult.message, isError: true);
                EditorUtility.DisplayDialog("Impostor Bake Failed", lastBakeResult.message, "OK");
            }

            MarkAssetsDirty();
            SyncSerializedState();
            return lastBakeResult.success;
        }

        private void RefreshPreviews()
        {
            ClearPreviews();
            if (!HasValidImpostorMaterial)
                return;

            albedoPreview = impostorBaseMaterial.GetTexture("_AlbedoAlphaAtlas") as Texture2D;
            normalPreview = impostorBaseMaterial.GetTexture("_NormalDepthAOAtlas") as Texture2D;
            maskPreview = impostorBaseMaterial.GetTexture("_MaskAtlas") as Texture2D;
            lutPreview = impostorBaseMaterial.GetTexture("_SliceBoundsLUT") as Texture2D;
            outlinePreview = impostorBaseMaterial.GetTexture("_RadialOutline") as Texture2D;
        }

        private void ClearPreviews()
        {
            albedoPreview = null;
            normalPreview = null;
            maskPreview = null;
            lutPreview = null;
            outlinePreview = null;
        }

        // --- Species state ---

        private SpeciesRecord FindRecord(GameObject prefab)
        {
            return prefab == null ? null : speciesRecords.Find(record => record != null && record.prefab == prefab);
        }

        private SpeciesRecord FindOrAddRecord(GameObject prefab, Material bakedMaterial)
        {
            SpeciesRecord record = FindRecord(prefab);
            if (record != null)
                return record;

            record = new SpeciesRecord
            {
                prefab = prefab,
                topology = ImpostorMaterialContract.IsValid(bakedMaterial)
                    ? ImpostorMaterialContract.GetBakedTopology(bakedMaterial)
                    : SilhouetteTopology.Horizontal8Slice,
            };
            speciesRecords.Add(record);
            return record;
        }

        private void RecordBuiltPrefab(GameObject built)
        {
            lastBuiltPrefabPath = AssetDatabase.GetAssetPath(built);
            SpeciesRecord record = FindRecord(targetPrefab);
            if (record != null)
                record.lodPrefabPath = lastBuiltPrefabPath;
            MarkAssetsDirty();
        }

        private static string PrefabGuid(GameObject prefab) =>
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(prefab));

        // Bakes land in <output folder>/<source GUID>/Impostor.mat (see BakeSettings.outputFolder).
        private Material SpeciesMaterial(GameObject prefab)
        {
            string folder = BakeSettings.NormalizeOutputFolder(bakeSettings.outputFolder);
            return AssetDatabase.LoadAssetAtPath<Material>(folder + "/" + PrefabGuid(prefab) + "/Impostor.mat");
        }

        private string LodPrefabPath(GameObject prefab)
        {
            SpeciesRecord record = FindRecord(prefab);
            return record != null && !string.IsNullOrEmpty(record.lodPrefabPath)
                ? record.lodPrefabPath
                : DefaultPrefabFolder + "/" + PrefabGuid(prefab) + "/" + prefab.name + "_Impostor.prefab";
        }

        private void OnFocus()
        {
            MarkAssetsDirty();
        }

        private void RefreshStudioState()
        {
            if (!assetsDirty && !rootsDirty && !stateDirty)
                return;

            string folder = BakeSettings.NormalizeOutputFolder(bakeSettings.outputFolder);
            if (assetsDirty || folder != discoveredFolder)
            {
                bakedSpecies = DiscoverBakedSpecies(folder);
                discoveredFolder = folder;
            }

            if (assetsDirty)
                chunkManifests = StudioSpeciesState.FindChunkManifests();
            if (assetsDirty || rootsDirty)
                mergedOutputs = StudioSpeciesState.FindMergedOutputs(chunkManifests);
            assetsDirty = rootsDirty = stateDirty = false;

            currentState = StudioSpeciesState.Evaluate(
                impostorBaseMaterial, bakeSettings, IsTargetFailed,
                AssetDatabase.LoadAssetAtPath<GameObject>(NormalizedOutputPrefabPath),
                StudioSpeciesState.FindMergedRoots(impostorBaseMaterial, mergedOutputs));

            speciesRecords.RemoveAll(record => record == null || record.prefab == null);
            var prefabs = speciesRecords.Select(record => record.prefab).ToList();
            prefabs.AddRange(bakedSpecies.Where(prefab => prefab != null && !prefabs.Contains(prefab)));
            if (HasValidTargetPrefab && !prefabs.Contains(targetPrefab))
                prefabs.Add(targetPrefab);

            species.Clear();
            foreach (GameObject prefab in prefabs)
                species.Add(CreateSpeciesView(prefab));

            string texturesKey = HasValidImpostorMaterial
                ? impostorBaseMaterial.GetInstanceID() + "|" + impostorBaseMaterial.GetTag(ImpostorMaterialContract.RevisionTag, false)
                : string.Empty;
            if (texturesKey != previewTexturesKey)
            {
                previewTexturesKey = texturesKey;
                RefreshPreviews();
            }

            string previewKey = ImpostorTopologyPreview.KeyOf(impostorBaseMaterial);
            if (previewKey != topologyPreviewKey)
            {
                // The key is stored only after a successful load so a failed read is retried on the next refresh.
                topologyPreview = null;
                topologyPreviewKey = null;
                if (previewKey.Length > 0)
                    topologyPreview = ImpostorTopologyPreview.Load(impostorBaseMaterial);
                topologyPreviewKey = previewKey;
            }
        }

        private static List<GameObject> DiscoverBakedSpecies(string folder)
        {
            var prefabs = new List<GameObject>();
            if (BakeSettings.IsValidOutputFolder(folder) && AssetDatabase.IsValidFolder(folder))
            {
                foreach (string subfolder in AssetDatabase.GetSubFolders(folder))
                {
                    string sourcePath = AssetDatabase.GUIDToAssetPath(Path.GetFileName(subfolder));
                    var prefab = string.IsNullOrEmpty(sourcePath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
                    if (prefab != null && !prefabs.Contains(prefab) &&
                        AssetDatabase.LoadAssetAtPath<Material>(subfolder + "/Impostor.mat") != null)
                    {
                        prefabs.Add(prefab);
                    }
                }
            }

            return prefabs;
        }

        private SpeciesView CreateSpeciesView(GameObject prefab)
        {
            if (prefab == targetPrefab)
            {
                return new SpeciesView
                {
                    prefab = prefab,
                    material = impostorBaseMaterial,
                    topology = bakeSettings.topology,
                    legacy = IsLegacy(impostorBaseMaterial),
                    state = currentState,
                };
            }

            Material material = SpeciesMaterial(prefab);
            bool baked = ImpostorMaterialContract.IsValid(material);
            SpeciesRecord record = FindRecord(prefab);
            SilhouetteTopology topology = record != null
                ? record.topology
                : baked ? ImpostorMaterialContract.GetBakedTopology(material) : SilhouetteTopology.Horizontal8Slice;

            // Unselected species are only compared on topology; grid and lower views follow their own last bake.
            BakeSettings settings = bakeSettings;
            settings.topology = topology;
            if (baked)
            {
                float lower = material.GetFloat("_LowerHemisphereAngle");
                settings.gridSize = Mathf.RoundToInt(material.GetFloat("_GridSize"));
                settings.enableLowerHemisphere = lower > 1e-4f;
                settings.lowerHemisphereAngle = lower;
            }

            return new SpeciesView
            {
                prefab = prefab,
                material = material,
                topology = topology,
                legacy = IsLegacy(material),
                state = StudioSpeciesState.Evaluate(
                    material, settings, record != null && record.bakeFailed,
                    AssetDatabase.LoadAssetAtPath<GameObject>(LodPrefabPath(prefab)),
                    StudioSpeciesState.FindMergedRoots(material, mergedOutputs)),
            };
        }

        private static bool IsLegacy(Material material) =>
            ImpostorMaterialContract.IsValid(material) &&
            material.GetTag(ImpostorMaterialContract.RevisionTag, false).Length == 0;

        private SpeciesView SelectedSpecies => species.Find(view => view.prefab == targetPrefab && targetPrefab != null);

        private void SelectSpecies(GameObject prefab)
        {
            if (prefab == targetPrefab)
                return;

            Undo.RecordObject(this, "Select Impostor Species");
            targetPrefab = prefab;
            OnTargetPrefabChanged();
            SyncSerializedState();
        }

        private void SetTopology(SilhouetteTopology topology)
        {
            if (bakeSettings.topology == topology)
                return;

            Undo.RecordObject(this, "Change Silhouette Topology");
            bakeSettings.topology = topology;
            SpeciesRecord record = FindRecord(targetPrefab);
            if (record != null)
                record.topology = topology;
            SyncSerializedState();
        }

        private void RemoveSpecies(GameObject prefab)
        {
            Undo.RecordObject(this, "Remove Impostor Species");
            speciesRecords.RemoveAll(record => record.prefab == prefab);
            SyncSerializedState();
        }

        private void ShowTab(StudioWorkflowTab tab)
        {
            activeTab = tab;
            SyncSerializedState();
        }

        private void SetContextStatus(string message, bool isError)
        {
            contextStatusMessage = message ?? string.Empty;
            contextStatusIsError = isError;
            SyncSerializedState();
        }

        private void SyncSerializedState()
        {
            stateDirty = true;
            _serializedObject?.Update();
            RequestTriValidation();
        }

        private static BakeQualityPreset DetectQualityPreset(BakeSettings settings)
        {
            if (settings.gridSize == 8 && settings.atlasResolution == 1024 && settings.questAtlasResolution == 512)
                return BakeQualityPreset.DistantForest;

            if (settings.gridSize == 12 && settings.atlasResolution == 2048 && settings.questAtlasResolution == 1024)
                return BakeQualityPreset.StandardTree;

            if (settings.gridSize == 16 && settings.atlasResolution == 4096 && settings.questAtlasResolution == 2048)
                return BakeQualityPreset.CloseHighQuality;

            return BakeQualityPreset.Custom;
        }

        private static bool TryBrowseAssetsFolder(string panelTitle, string currentFolder, out string resultFolder)
        {
            resultFolder = string.Empty;
            string normalizedCurrent = BakeSettings.NormalizeOutputFolder(currentFolder);
            string startFolder = AssetDatabase.IsValidFolder(normalizedCurrent) ? normalizedCurrent : "Assets";

            string selected = EditorUtility.OpenFolderPanel(panelTitle, startFolder, string.Empty);
            if (string.IsNullOrEmpty(selected))
                return false;

            string assetsRoot = Path.GetFullPath("Assets").Replace('\\', '/').TrimEnd('/');
            string normalized = selected.Replace('\\', '/').TrimEnd('/');
            if (string.Equals(normalized, assetsRoot, StringComparison.OrdinalIgnoreCase))
            {
                resultFolder = "Assets";
                return true;
            }

            if (normalized.StartsWith(assetsRoot + "/", StringComparison.OrdinalIgnoreCase))
            {
                resultFolder = "Assets" + normalized.Substring(assetsRoot.Length);
                return true;
            }

            EditorUtility.DisplayDialog("Invalid Folder", "Assets 폴더 내부의 경로를 선택하세요.", "OK");
            return false;
        }
    }
}
