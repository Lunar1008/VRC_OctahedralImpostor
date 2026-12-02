using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class ImpostorQualityController : UdonSharpBehaviour
{
    public const int QualityHigh = 0;
    public const int QualityMedium = 1;
    public const int QualityLow = 2;
    public const int QualitySingleQuad = 3;

    private const float NeutralScale = 1f;
    private const float MaxScale = 2f;
    private const float MinSlicePxLowerBound = 1f;
    private const float MinSlicePxUpperBound = 999f;

    [Header("프리셋 High (PC 기본)")]
    [Tooltip("High 프리셋의 슬라이스(시점별 레이어) 수 상한입니다. 셰이더 전역 _UdonImpostorMaxSlices로 전달되며 1/2/4/8 중 이 값 이하의 단계로 스냅됩니다. 값이 클수록 시점 전환이 부드럽지만 드로우가 늘어나며, PC 월드 입장 시 이 프리셋이 기본 적용됩니다.")]
    [SerializeField] private float highMaxSlices = 8f;
    [Tooltip("High 프리셋의 최소 슬라이스 화면 높이(px)로, 셰이더 전역 _UdonImpostorMinSlicePx가 됩니다. 화면 크기 기반 모드에서 슬라이스가 이보다 얇아지면 슬라이스 수를 낮춥니다. GPU는 2x2 픽셀 쿼드 단위로 셰이딩하므로 얇은 슬라이스는 헬퍼 픽셀까지 계산하는 Quad Overshading 낭비가 커지는데, 8px는 PC에서 그 낭비를 피하며 디테일을 지키는 기준값입니다.")]
    [SerializeField] private float highMinSlicePx = 8f;
    [Tooltip("High 프리셋의 그림자 오프셋(_UdonImpostorShadowOffset)입니다. 그림자 패스에서 빌보드를 시점 쪽으로 '이 값 x 임포스터 반지름'만큼 당겨 그림자가 드리우는 위치를 보정합니다. 0이면 오프셋 없어 그림자가 빌보드 평면에 붙고, 클수록 그림자가 카메라 쪽으로 이동합니다(셰이더에서 0 이상으로 제한).")]
    [SerializeField] private float highShadowOffset = 0.6f;
    [Tooltip("High 프리셋의 SSS(피부 산란) 배율(_UdonImpostorSssScale)입니다. 머티리얼의 _Translucency에 곱해지며 1이 원본 값, 0이면 산란 꺼짐, 2가 최대입니다.")]
    [SerializeField] private float highSssScale = 1f;
    [Tooltip("High 프리셋의 PDO(픽셀 깊이 오프셋) 배율(_UdonImpostorPdoScale)입니다. 머티리얼에서 Pixel Depth Offset(_ENABLE_PDO)이 켜져 있을 때 _PdoStrength에 곱해져 시점에 따른 요철감을 만듭니다. 0이면 PDO 꺼짐, 1이 원본 값, 2가 최대입니다.")]
    [SerializeField] private float highPdoScale = 1f;

    [Header("프리셋 Medium")]
    [Tooltip("Medium 프리셋의 슬라이스 수 상한(_UdonImpostorMaxSlices)입니다. 4단계라 High(8)보다 슬라이스 드로우가 절반으로 줄어듭니다.")]
    [SerializeField] private float mediumMaxSlices = 4f;
    [Tooltip("Medium 프리셋의 최소 슬라이스 화면 높이(px, _UdonImpostorMinSlicePx)입니다. PC 기준 8px보다 큰 10px이라 물체가 작아질 때 더 일찍 슬라이스 단계가 낮아져 Quad Overshading 부담이 줄어듭니다.")]
    [SerializeField] private float mediumMinSlicePx = 10f;
    [Tooltip("Medium 프리셋의 그림자 오프셋(_UdonImpostorShadowOffset)입니다. High(0.6)보다 작아 그림자가 카메라 쪽으로 덜 당겨져 표현이 약해집니다(셰이더에서 0 이상으로 제한).")]
    [SerializeField] private float mediumShadowOffset = 0.5f;
    [Tooltip("Medium 프리셋의 SSS(피부 산란) 배율(_UdonImpostorSssScale)입니다. 0.8은 원본의 80%로 산란을 살짝 줄인 값이며, 0이면 SSS가 꺼집니다.")]
    [SerializeField] private float mediumSssScale = 0.8f;
    [Tooltip("Medium 프리셋의 PDO(픽셀 깊이 오프셋) 배율(_UdonImpostorPdoScale)입니다. 0이면 PDO를 완전히 꺼서 픽셀 깊이 오프셋 비용을 없앱니다.")]
    [SerializeField] private float mediumPdoScale = 0f;

    [Header("프리셋 Low / Quest")]
    [Tooltip("Low(Quest) 프리셋의 슬라이스 수 상한(_UdonImpostorMaxSlices)입니다. 2단계만 사용해 모바일 GPU에서도 가볍게 동작하며, 안드로이드/iOS 빌드 입장 시 이 프리셋이 기본 적용됩니다.")]
    [SerializeField] private float lowMaxSlices = 2f;
    [Tooltip("Low(Quest) 프리셋의 최소 슬라이스 화면 높이(px, _UdonImpostorMinSlicePx)입니다. PC 기준 8px 대신 14px을 써서 물체가 조금만 작아져도 슬라이스 단계가 1~2로 떨어지므로, 2x2 픽셀 쿼드 단위 셰이딩에서 헬퍼 픽셀까지 계산하는 Quad Overshading 낭비가 줄어 퀘스트 GPU 부담이 크게 낮아집니다.")]
    [SerializeField] private float lowMinSlicePx = 14f;
    [Tooltip("Low(Quest) 프리셋의 그림자 오프셋(_UdonImpostorShadowOffset)입니다. 0.3으로 그림자 보정을 최소화해 모바일 그림자 패스 비용과 어긋남을 줄입니다(셰이더에서 0 이상으로 제한).")]
    [SerializeField] private float lowShadowOffset = 0.3f;
    [Tooltip("Low(Quest) 프리셋의 SSS(피부 산란) 배율(_UdonImpostorSssScale)입니다. 0.4로 산란을 크게 줄여 모바일 GPU 비용을 낮춥니다.")]
    [SerializeField] private float lowSssScale = 0.4f;
    [Tooltip("Low(Quest) 프리셋의 PDO(픽셀 깊이 오프셋) 배율(_UdonImpostorPdoScale)입니다. 0이면 PDO를 완전히 꺼서 퀘스트에서 가장 저렴하게 동작합니다.")]
    [SerializeField] private float lowPdoScale = 0f;

    [Header("프리셋 Single Quad")]
    [Tooltip("Single Quad 프리셋의 슬라이스 수 상한(_UdonImpostorMaxSlices)입니다. 1이면 단일 쿼드 빌보드만 그려 가장 저렴하며, 회전이 거의 없는 원거리 임포스터에 적합합니다.")]
    [SerializeField] private float singleQuadMaxSlices = 1f;
    [Tooltip("Single Quad 프리셋의 최소 슬라이스 화면 높이(px, _UdonImpostorMinSlicePx)입니다. 999는 이 스냅이 사실상 걸리지 않게 하는 상한값이며, 이 프리셋은 슬라이스 상한이 1이라 실제로는 항상 단일 쿼드로만 그려집니다.")]
    [SerializeField] private float singleQuadMinSlicePx = 999f;

    [Header("UI 슬라이더 (선택)")]
    [Tooltip("최소 슬라이스 화면 높이를 조절하는 선택적 UI 슬라이더입니다. OnValueChanged에 OnMinSlicePxSliderChanged를 연결하면 사용자가 움직일 때마다 _UdonImpostorMinSlicePx가 즉시 갱신되고, 프리셋을 적용하면 슬라이더 값이 자동으로 맞춰집니다(동기화 중 이벤트는 무시). 매 프레임 Update() 없이 이벤트가 있을 때만 반영되며, 비워 두어도 동작합니다.")]
    [SerializeField] private Slider minSlicePxSlider;
    [Tooltip("SSS(피부 산란) 배율을 조절하는 선택적 UI 슬라이더입니다. OnValueChanged에 OnSssSliderChanged를 연결하면 0~2로 제한된 값이 _UdonImpostorSssScale에 즉시 반영되고 0이면 SSS가 꺼지며, 프리셋을 적용하면 슬라이더 값이 자동으로 맞춰집니다. Update() 없이 이벤트 기반으로만 동작하고, 비워 두어도 동작합니다.")]
    [SerializeField] private Slider sssSlider;

    private int overrideEnabledId;
    private int maxSlicesId;
    private int minSlicePxId;
    private int shadowOffsetId;
    private int sssScaleId;
    private int pdoScaleId;

    private bool idsCached;
    private bool isSyncingUi;

    private int currentQuality = QualityHigh;
    private float currentMaxSlices = 8f;
    private float currentMinSlicePx = 8f;
    private float currentShadowOffset = 0.6f;
    private float presetSssScale = 1f;
    private float presetPdoScale = 1f;
    private bool sssEnabled = true;
    private bool pdoEnabled = true;

    private void Start()
    {
        EnsureIdsCached();

#if UNITY_ANDROID || UNITY_IOS
        ApplyPreset(QualityLow);
#else
        ApplyPreset(QualityHigh);
#endif
    }

    public void SetQualityHigh()
    {
        EnsureIdsCached();
        ApplyPreset(QualityHigh);
    }

    public void SetQualityMedium()
    {
        EnsureIdsCached();
        ApplyPreset(QualityMedium);
    }

    public void SetQualityLow()
    {
        EnsureIdsCached();
        ApplyPreset(QualityLow);
    }

    public void SetQualitySingleQuad()
    {
        EnsureIdsCached();
        ApplyPreset(QualitySingleQuad);
    }

    public void ToggleSss()
    {
        EnsureIdsCached();
        sssEnabled = !sssEnabled;
        ApplyCurrentSettings();
        SyncSliders();
    }

    public void TogglePdo()
    {
        EnsureIdsCached();
        pdoEnabled = !pdoEnabled;
        ApplyCurrentSettings();
    }

    public void ResetToMaterialDefaults()
    {
        EnsureIdsCached();
        sssEnabled = presetSssScale > 0f;
        pdoEnabled = presetPdoScale > 0f;
        SyncSliders();
        VRCShader.SetGlobalFloat(overrideEnabledId, 0f);
    }

    public void OnMinSlicePxSliderChanged()
    {
        EnsureIdsCached();
        if (isSyncingUi) return;
        if (minSlicePxSlider == null) return;

        currentMinSlicePx = Mathf.Clamp(minSlicePxSlider.value, MinSlicePxLowerBound, MinSlicePxUpperBound);
        ApplyCurrentSettings();
    }

    public void OnSssSliderChanged()
    {
        EnsureIdsCached();
        if (isSyncingUi) return;
        if (sssSlider == null) return;

        presetSssScale = Mathf.Clamp(sssSlider.value, 0f, MaxScale);
        sssEnabled = presetSssScale > 0f;
        ApplyCurrentSettings();
    }

    public void ApplyCurrentSettings()
    {
        EnsureIdsCached();

        float sssScale = GetEnabledScale(presetSssScale, sssEnabled);
        float pdoScale = GetEnabledScale(presetPdoScale, pdoEnabled);

        VRCShader.SetGlobalFloat(overrideEnabledId, 1f);
        VRCShader.SetGlobalFloat(maxSlicesId, currentMaxSlices);
        VRCShader.SetGlobalFloat(minSlicePxId, currentMinSlicePx);
        VRCShader.SetGlobalFloat(shadowOffsetId, Mathf.Clamp(currentShadowOffset, 0f, MaxScale));
        VRCShader.SetGlobalFloat(sssScaleId, Mathf.Clamp(sssScale, 0f, MaxScale));
        VRCShader.SetGlobalFloat(pdoScaleId, Mathf.Clamp(pdoScale, 0f, MaxScale));
    }

    private void ApplyPreset(int quality)
    {
        currentQuality = ClampQuality(quality);

        if (currentQuality == QualityMedium)
        {
            currentMaxSlices = mediumMaxSlices;
            currentMinSlicePx = mediumMinSlicePx;
            currentShadowOffset = mediumShadowOffset;
            presetSssScale = mediumSssScale;
            presetPdoScale = mediumPdoScale;
        }
        else if (currentQuality == QualityLow)
        {
            currentMaxSlices = lowMaxSlices;
            currentMinSlicePx = lowMinSlicePx;
            currentShadowOffset = lowShadowOffset;
            presetSssScale = lowSssScale;
            presetPdoScale = lowPdoScale;
        }
        else if (currentQuality == QualitySingleQuad)
        {
            currentMaxSlices = singleQuadMaxSlices;
            currentMinSlicePx = singleQuadMinSlicePx;
            currentShadowOffset = lowShadowOffset;
            presetSssScale = lowSssScale;
            presetPdoScale = lowPdoScale;
        }
        else
        {
            currentMaxSlices = highMaxSlices;
            currentMinSlicePx = highMinSlicePx;
            currentShadowOffset = highShadowOffset;
            presetSssScale = highSssScale;
            presetPdoScale = highPdoScale;
        }

        currentMinSlicePx = Mathf.Clamp(currentMinSlicePx, MinSlicePxLowerBound, MinSlicePxUpperBound);
        presetSssScale = Mathf.Clamp(presetSssScale, 0f, MaxScale);
        presetPdoScale = Mathf.Clamp(presetPdoScale, 0f, MaxScale);
        sssEnabled = presetSssScale > 0f;
        pdoEnabled = presetPdoScale > 0f;

        SyncSliders();
        ApplyCurrentSettings();
    }

    private int ClampQuality(int quality)
    {
        if (quality == QualityMedium) return QualityMedium;
        if (quality == QualityLow) return QualityLow;
        if (quality == QualitySingleQuad) return QualitySingleQuad;

        return QualityHigh;
    }

    // A preset that disables the effect stores 0, so re-enabling it falls back to the neutral multiplier.
    private float GetEnabledScale(float presetScale, bool enabled)
    {
        if (!enabled) return 0f;
        if (presetScale > 0f) return presetScale;

        return NeutralScale;
    }

    private void SyncSliders()
    {
        isSyncingUi = true;

        if (minSlicePxSlider != null)
        {
            minSlicePxSlider.value = Mathf.Clamp(currentMinSlicePx, minSlicePxSlider.minValue, minSlicePxSlider.maxValue);
        }

        if (sssSlider != null)
        {
            sssSlider.value = Mathf.Clamp(GetEnabledScale(presetSssScale, sssEnabled), sssSlider.minValue, sssSlider.maxValue);
        }

        isSyncingUi = false;
    }

    private void EnsureIdsCached()
    {
        if (idsCached) return;

        overrideEnabledId = VRCShader.PropertyToID("_UdonImpostorOverrideEnabled");
        maxSlicesId = VRCShader.PropertyToID("_UdonImpostorMaxSlices");
        minSlicePxId = VRCShader.PropertyToID("_UdonImpostorMinSlicePx");
        shadowOffsetId = VRCShader.PropertyToID("_UdonImpostorShadowOffset");
        sssScaleId = VRCShader.PropertyToID("_UdonImpostorSssScale");
        pdoScaleId = VRCShader.PropertyToID("_UdonImpostorPdoScale");

        idsCached = true;
    }
}
