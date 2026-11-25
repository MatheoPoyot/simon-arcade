using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Post-processing néon créé par code :
/// - Active le post-processing et le HDR sur la caméra principale
/// - Volume global : Bloom (lueur des néons), Vignette, Tonemapping neutre
/// - Effets ponctuels : aberration chromatique + distorsion (erreur, sabotage), impulsion de bloom (réussite)
/// Réglages pensés pour rester fluides en WebGL (pas de filtrage haute qualité).
/// Actif aussi hors mode Play : le profil est recréé à l'activation, sans être enregistré.
/// </summary>
[ExecuteAlways]
public class NeonPostFX : MonoBehaviour
{
    public static NeonPostFX Instance { get; private set; }

    [Header("Bloom")]
    [SerializeField] private float bloomThreshold = 0.9f;
    [SerializeField] private float bloomIntensity = 1.6f;
    [SerializeField] private float bloomScatter = 0.72f;


    [Header("Vignette")]
    [SerializeField] private float vignetteIntensity = 0.38f;

    private VolumeProfile profile;
    private Bloom bloom;
    private ChromaticAberration chromatic;
    private LensDistortion lens;
    private Coroutine kickCoroutine;
    private Coroutine bloomCoroutine;

    private void Awake()
    {
        if (!Application.isPlaying) return;

        if (Instance == null) Instance = this;
        else if (Instance != this) Destroy(gameObject);
    }

    private void OnEnable()
    {
        if (profile != null) return;
        SetupCamera();
        SetupVolume();
    }

    private void OnDisable()
    {
        // Hors mode Play : libère le profil, il sera recréé à la prochaine activation
        if (Application.isPlaying || profile == null) return;
        foreach (VolumeComponent component in profile.components)
            DestroyImmediate(component);
        DestroyImmediate(profile);
    }

    private void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        cam.allowHDR = true;
        UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;
    }

    private void SetupVolume()
    {
        if (!TryGetComponent(out Volume volume)) volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50;

        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "NeonPostFX (runtime)";
        profile.hideFlags = HideFlags.HideAndDontSave;
        volume.sharedProfile = profile;

        bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(bloomThreshold);
        bloom.intensity.Override(bloomIntensity);
        bloom.scatter.Override(bloomScatter);
        bloom.highQualityFiltering.Override(false);

        Vignette vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(vignetteIntensity);
        vignette.smoothness.Override(0.45f);
        vignette.color.Override(Color.black);

        Tonemapping tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.mode.Override(TonemappingMode.Neutral);

        chromatic = profile.Add<ChromaticAberration>(true);
        chromatic.intensity.Override(0f);

        lens = profile.Add<LensDistortion>(true);
        lens.intensity.Override(0f);
        lens.scale.Override(1f);
    }

    /// <summary>
    /// Choc visuel : aberration chromatique et distorsion qui retombent progressivement
    /// </summary>
    public void Kick(float chromaticAmount, float distortionAmount, float duration)
    {
        if (chromatic == null) return;
        if (kickCoroutine != null) StopCoroutine(kickCoroutine);
        kickCoroutine = StartCoroutine(KickRoutine(chromaticAmount, distortionAmount, duration));
    }

    private IEnumerator KickRoutine(float chromaticAmount, float distortionAmount, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = 1f - t / duration;
            k *= k;
            chromatic.intensity.value = chromaticAmount * k;
            lens.intensity.value = distortionAmount * k;
            yield return null;
        }

        chromatic.intensity.value = 0f;
        lens.intensity.value = 0f;
        kickCoroutine = null;
    }

    /// <summary>
    /// Halo calculé en quart de résolution : moins coûteux, à peine plus diffus
    /// </summary>
    public void UseLightBloom()
    {
        if (bloom == null) return;
        bloom.downscale.Override(BloomDownscaleMode.Quarter);
        bloom.maxIterations.Override(4);
    }

    /// <summary>
    /// Impulsion de bloom (manche réussie, combo)
    /// </summary>
    public void PulseBloom(float extraIntensity, float duration)
    {
        if (bloom == null) return;
        if (bloomCoroutine != null) StopCoroutine(bloomCoroutine);
        bloomCoroutine = StartCoroutine(BloomRoutine(extraIntensity, duration));
    }

    private IEnumerator BloomRoutine(float extraIntensity, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            bloom.intensity.value = bloomIntensity + extraIntensity * (1f - t / duration);
            yield return null;
        }

        bloom.intensity.value = bloomIntensity;
        bloomCoroutine = null;
    }

    private void OnDestroy()
    {
        if (profile != null) Destroy(profile);
    }
}
