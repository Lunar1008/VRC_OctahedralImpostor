using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class ImpostorEnvironmentSync : UdonSharpBehaviour
{
    private const float MaxSssScale = 2f;
    private const float MaxBlendWeight = 1f;

    [Header("태양 Light (선택)")]
    [Tooltip("태양(방향광) Light를 연결하면 Start()에서 그 방향을 한 번 읽어 낮/노을/밤 프리셋을 자동 선택합니다. 비워 두면 입장 시 낮 프리셋을 적용하고, 이후에는 버튼 등에서 메서드를 호출할 때만 바뀝니다.")]
    [SerializeField] private Light sunLight;
    [Tooltip("켜면 Start()에서 한 번 태양 방향을 읽어 초기 색조와 SSS를 적용합니다. 끄면 자동 적용 없이 대기하다가 프리셋 메서드를 호출할 때만 반영됩니다. 이 컴포넌트는 Update()를 쓰지 않고 이벤트/Start 시점에만 전역 셰이더 값을 갱신합니다.")]
    [SerializeField] private bool applyOnStart = true;

    [Header("태양 색조")]
    [Tooltip("낮 시간대에 적용되는 태양 색조입니다. 셰이더에서 흰색과 lerp되어 _UdonImpostorSunTint.rgb로 전달되므로, 흰색이면 원본 색을 그대로 유지합니다.")]
    [SerializeField] private Color daySunTint = new Color(1f, 1f, 1f, 1f);
    [Tooltip("노을 시간대에 적용되는 태양 색조입니다. 기본값은 주황빛으로 노을 분위기를 내며, 낮/밤 사이 구간에서는 이 값이 보간 기준이 됩니다.")]
    [SerializeField] private Color sunsetSunTint = new Color(1f, 0.55f, 0.25f, 1f);
    [Tooltip("밤 시간대에 적용되는 태양 색조입니다. 기본값은 푸른빛으로 달빛/야간 분위기를 냅니다.")]
    [SerializeField] private Color nightSunTint = new Color(0.35f, 0.5f, 0.9f, 1f);
    [Tooltip("태양 색조가 임포스터에 섞이는 강도(0~1)입니다. _UdonImpostorSunTint의 알파로 전달되어 셰이더에서 흰색과 lerp되므로, 0이면 원래 색 그대로이고 1이면 색조가 완전히 적용됩니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float tintBlendWeight = 1f;

    [Header("SSS 배율 (환경 독립)")]
    [Tooltip("낮 시간대의 독립 SSS(피부 산란) 배율(_UdonImpostorEnvSssScale)입니다. ImpostorQualityController의 _UdonImpostorSssScale과 독립적으로 곱해지므로, 퀄리티 프리셋을 건드리지 않고 시간대만으로 산란을 조절할 수 있습니다. 1이 원본 값입니다.")]
    [SerializeField] private float daySssScale = 1f;
    [Tooltip("노을 시간대의 독립 SSS 배율(_UdonImpostorEnvSssScale)입니다. 1.4는 낮보다 산란을 강하게 해 노을빛이 스며드는 느낌을 주며, 셰이더에서 0~2로 제한됩니다.")]
    [SerializeField] private float sunsetSssScale = 1.4f;
    [Tooltip("밤 시간대의 독립 SSS 배율(_UdonImpostorEnvSssScale)입니다. 0.5는 산란을 약하게 해 야간에 어두운 실루엣이 나오게 하며, 셰이더에서 0~2로 제한됩니다.")]
    [SerializeField] private float nightSssScale = 0.5f;

    [Header("태양 고도 임계값")]
    [Tooltip("태양 고도(-sunLight.transform.forward.y)가 이 값 이상이면 낮 프리셋을 적용합니다. 0.6은 태양이 꽤 높이 떠 있는 상태를 뜻합니다.")]
    [SerializeField] private float dayElevation = 0.6f;
    [Tooltip("태양 고도가 이 값 이하이면 밤 프리셋을 적용합니다. -0.1은 태양이 지평선 아래로 살짝 내려간 상태이며, 이 두 임계값 사이 구간은 노을 색조로 부드럽게 보간됩니다.")]
    [SerializeField] private float nightElevation = -0.1f;

    private int sunTintId;
    private int envOverrideEnabledId;
    private int envSssScaleId;

    private bool idsCached;

    private void Start()
    {
        EnsureIdsCached();

        if (!applyOnStart) return;

        if (sunLight != null)
        {
            SyncFromSunLight();
            return;
        }

        ApplyDayPreset();
    }

    public void ApplyDayPreset()
    {
        EnsureIdsCached();
        ApplyTint(daySunTint, daySssScale);
    }

    public void ApplySunsetPreset()
    {
        EnsureIdsCached();
        ApplyTint(sunsetSunTint, sunsetSssScale);
    }

    public void ApplyNightPreset()
    {
        EnsureIdsCached();
        ApplyTint(nightSunTint, nightSssScale);
    }

    public void SyncFromSunLight()
    {
        EnsureIdsCached();

        if (sunLight == null) return;

        float elevation = -sunLight.transform.forward.y;

        if (elevation >= dayElevation)
        {
            ApplyDayPreset();
            return;
        }

        if (elevation <= nightElevation)
        {
            ApplyNightPreset();
            return;
        }

        if (elevation >= 0f)
        {
            float dawnBlend = Mathf.InverseLerp(0f, dayElevation, elevation);
            ApplyTint(Color.Lerp(sunsetSunTint, daySunTint, dawnBlend), Mathf.Lerp(sunsetSssScale, daySssScale, dawnBlend));
            return;
        }

        float duskBlend = Mathf.InverseLerp(nightElevation, 0f, elevation);
        ApplyTint(Color.Lerp(nightSunTint, sunsetSunTint, duskBlend), Mathf.Lerp(nightSssScale, sunsetSssScale, duskBlend));
    }

    public void ResetSunTint()
    {
        EnsureIdsCached();

        VRCShader.SetGlobalColor(sunTintId, new Color(1f, 1f, 1f, 0f));
        VRCShader.SetGlobalFloat(envOverrideEnabledId, 0f);
    }

    private void ApplyTint(Color tint, float sssScale)
    {
        float weight = Mathf.Clamp(tintBlendWeight, 0f, MaxBlendWeight);

        VRCShader.SetGlobalColor(sunTintId, new Color(tint.r, tint.g, tint.b, weight));
        VRCShader.SetGlobalFloat(envSssScaleId, Mathf.Clamp(sssScale, 0f, MaxSssScale));
        VRCShader.SetGlobalFloat(envOverrideEnabledId, 1f);
    }

    private void EnsureIdsCached()
    {
        if (idsCached) return;

        sunTintId = VRCShader.PropertyToID("_UdonImpostorSunTint");
        envOverrideEnabledId = VRCShader.PropertyToID("_UdonImpostorEnvOverrideEnabled");
        envSssScaleId = VRCShader.PropertyToID("_UdonImpostorEnvSssScale");

        idsCached = true;
    }
}
