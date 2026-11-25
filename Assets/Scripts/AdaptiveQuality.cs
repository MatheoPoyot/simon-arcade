using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Version 3D, pour la borne sans carte graphique : si le jeu passe sous le seuil, allège les effets
/// les moins visibles, un par un. La définition de l'image ne change jamais.
/// </summary>
public class AdaptiveQuality : MonoBehaviour
{
    [SerializeField] private float minFps = 50f;
    [SerializeField] private float warmup = 4f;
    [SerializeField] private float window = 2f;

    private const int LastStep = 3;

    private int step;
    private bool reported;
    private float settleUntil;
    private float elapsed;
    private int frames;

    private void Start()
    {
        settleUntil = Time.realtimeSinceStartup + warmup;
        Debug.Log($"AdaptiveQuality : {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName}");
    }

    private void Update()
    {
        // Dans l'éditeur, la cadence dépend de la fenêtre active
        if (Application.isEditor || reported || Time.realtimeSinceStartup < settleUntil) return;

        float dt = Time.unscaledDeltaTime;
        if (dt > 0.9f) // onglet en arrière-plan (1 image/s) ou chargement
        {
            elapsed = frames = 0;
            return;
        }

        elapsed += dt;
        frames++;
        if (elapsed < window) return;

        float fps = frames / elapsed;
        elapsed = frames = 0;
        if (fps >= minFps) return;
        if (step == LastStep)
        {
            Debug.Log($"AdaptiveQuality : {fps:0} images/s au plus léger");
            reported = true;
            return;
        }

        step++;
        Apply();
        Debug.Log($"AdaptiveQuality : {fps:0} images/s, allègement {step}");
        settleUntil = Time.realtimeSinceStartup + 1f;
    }

    private void Apply()
    {
        UniversalAdditionalCameraData data = Camera.main.GetUniversalAdditionalCameraData();
        switch (step)
        {
            case 1: if (NeonPostFX.Instance != null) NeonPostFX.Instance.UseLightBloom(); break;
            case 2: data.antialiasingQuality = AntialiasingQuality.Low; break;
            case 3: data.antialiasing = AntialiasingMode.None; break;
        }
    }
}
